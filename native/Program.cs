using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;

internal static class Program {
    const long IdleLimitMs=120000;
    static JavaScriptSerializer Json {get{return new JavaScriptSerializer{MaxJsonLength=32000000};}}
    static string data;
    static Selection options;
    static string stamp;
    static void Save(string file,object dataObj){
        var text=Json.Serialize(dataObj);
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        File.WriteAllText(tmp,text,new UTF8Encoding(false));
        File.Move(tmp,file);
    }
    [ThreadStatic] static string channel;
    static string TraceFor(string id){
        return Path.Combine(data,"progress-"+options.Request+(options.Parallel==null?"":"-"+id)+".jsonl");
    }
    static string TraceFile {get{return TraceFor(channel);}}
    static void Progress(Pages p,DateTime now,int pages,int steps,Target t,Stopwatch timer){
        if(options.Request==null)return;
        var mark=p.Rows.Select(r=>r.Time(now)).FirstOrDefault(x=>x.HasValue);
        var info=new {page=pages,steps=steps,total=p.Rows.Count,older=p.Growth,overlap=p.Overlap,
            earliest=mark.HasValue?mark.Value.ToString("s"):null,rowsRead=t.readRows,readMs=t.readMs,stepMs=t.stepMs,elapsedMs=timer.ElapsedMilliseconds};
        File.AppendAllText(TraceFile,Json.Serialize(info)+"\n",new UTF8Encoding(false));
    }
    static string CurrentBinding(string id){
        var sources=Json.Deserialize<Config>(File.ReadAllText(Path.Combine(data,"sources.json"))).sources;
        var s=sources.SingleOrDefault(x=>x.id==id);
        return s==null?null:Selection.Hash(s);
    }
    static void State(string state,long pausedMs){
        if(options.Request!=null)File.AppendAllText(TraceFile,Json.Serialize(new {state=state,pausedMs=pausedMs})+"\n",new UTF8Encoding(false));
    }
    static object Run(Source s,ParallelBatch batch=null){
        channel=s.id;
        bool deep=options.Check||options.Collect||options.Trial;
        bool watchHistory=(options.Check||options.Collect)&&s.platform=="wechat";
        string status="unavailable",restore="untouched";
        long selectedMs=0,initialMs=0,restoreMs=0,verifyMs=0;
        string consistency="full";
        string comparison=null,scanStatus=null;
        object difference=null;
        int resolvedClocks=0;
        Pages checkpoint=null;
        bool checkpointTried=false,usedCheckpoint=false;
        int pages=0,steps=0,first=0,undated=0,media=0;
        bool ordered=true;var p=new Pages();Target t=null;
        DateTime now=batch==null?DateTime.UtcNow.AddHours(8):batch.Through;
        long? beginStep=null,endStep=null;
        double? shifted=null,returned=null;
        bool matched=false,returnedMatch=false;
        TailCheck movedCheck=null,returnCheck=null;
        var audit=batch!=null&&options.Check?new CheckAudit():null;
        bool joined=false;
        int bindRetries=0;
        string phase="select",errorCode=null;
        var timer=Stopwatch.StartNew();
        var items=new List<object>();bool written=false;
        Target.CanPause=deep&&options.Request!=null&&s.platform=="wechat";
        var scanTime=new Stopwatch();
        long lastAdvanceMs=0;
        bool recoveryTried=false;
        long pausedMs=0;int pauses=0,k=0;
        string journal=null;
        IntPtr handle=IntPtr.Zero;uint pid=0;
        try{
          if(Target.CanPause&&options.Collect){
              journal=Journal.PathFor(data,s);
              if(options.Continue)p=Journal.Load(journal,s,out now);
          }
          while(true){
           try{
            if(Target.Stopping){status="stopped";break;}
            if(Target.CanPause&&ParallelBatch.Busy())throw new ChatBusy();
            if((pauses>0||batch!=null)&&Selection.Hash(s)!=CurrentBinding(s.id))throw new InvalidOperationException("window_changed");
            phase="select";
            t=batch==null?Target.Select(s,out status):batch.Select(s,out status,ref bindRetries);
            selectedMs=timer.ElapsedMilliseconds;
            if(t!=null){
                if(handle!=IntPtr.Zero&&(handle!=t.handle||pid!=t.pid)){
                    t.lost=true;throw new InvalidOperationException("window_changed");
                }
                handle=t.handle;pid=t.pid;
                if(batch!=null)batch.Claim(s.id,handle);
                if(options.Trial){
                    phase="sample";
                    var sample=batch.Sample(t);
                    first=sample.Count;
                    phase="rendezvous";
                    State("waiting_for_peers",pausedMs);
                    batch.Rendezvous(s.id,sample);
                    if(pauses>0)State("resumed",pausedMs);
                    initialMs=timer.ElapsedMilliseconds-selectedMs;
                    State("stepping",pausedMs);
                    phase="step";
                    if(!beginStep.HasValue)beginStep=batch.Millis;
                    while(steps<3){
                        t.Step(true);steps++;
                        endStep=batch.Millis;
                    }
                    phase="compare";
                    movedCheck=batch.Compare(s.id,t);
                    matched=movedCheck.reason=="matched";
                    if(matched)shifted=movedCheck.shiftPx;
                    else t.lost=true;
                    status=matched?"trial_matched":"anchor_mismatch";
                    break;
                }
                if(p.Rows.Count==0&&!t.AtEnd())throw new InvalidOperationException("not_at_bottom");
                if(audit!=null&&!joined){
                    phase="sample";State("sampling",pausedMs);
                    var anchor=batch.Sample(t);
                    phase="rendezvous";State("waiting_for_peers",pausedMs);
                    batch.Rendezvous(s.id,anchor);
                    joined=true;
                }
                if(audit!=null){
                    phase="full_read";State("reading_list",pausedMs);
                    if(!audit.startMs.HasValue)audit.startMs=batch.Millis;
                }
                var firstPage=t.Read();
                initialMs=timer.ElapsedMilliseconds-selectedMs;
                if(firstPage.Count==0)throw new InvalidOperationException("empty");
                if(audit!=null)batch.Inspect(s.id,t,audit,firstPage,true);
                if(first==0)first=firstPage.Count;
                if(p.Rows.Count>0){
                    int previousMessages=p.MessageCount;
                    if(!Resume.Align(firstPage,p,now)){
                        status="resume_mismatch";consistency="mismatch";break;
                    }
                    // A pause preserves the remaining time. Alignment drops the
                    // live tail, so only additional history can renew it.
                    if(watchHistory&&p.MessageCount>previousMessages){
                        lastAdvanceMs=scanTime.ElapsedMilliseconds;
                        recoveryTried=false;
                    }
                    consistency="verified";
                    State("resumed",pausedMs);
                }else{
                    p.Add(firstPage);
                    if(pauses>0)State("resumed",pausedMs);
                }
                pages++;
                if(options.Collect&&t.kind=="chat"){
                    checkpoint=new Pages();checkpoint.Add(new List<Row>(p.Rows));
                    if(journal!=null&&!options.Continue&&pages==1&&File.Exists(journal))File.Delete(journal);
                    Journal.Write(journal,s,checkpoint,now);
                    // A resumed window can already hold hundreds of rows. The initial
                    // full read is a checkpoint, no second full scan is needed here.
                    checkpointTried=first>=110;
                }
                Progress(p,now,pages,steps,t,timer);
                bool foundDuringVerification;
                do{
                    foundDuringVerification=false;
                    phase="scan";
                    status="step_limit";int stable=0;
                    scanTime.Start();
                    for(;watchHistory||k<(deep?850:32);k++){
                        if(p.Reached(now)){status="crossed_start";break;}
                        if(watchHistory){
                            if(scanTime.ElapsedMilliseconds-lastAdvanceMs>=IdleLimitMs){status="idle_timeout";break;}
                        }else if(scanTime.Elapsed.TotalSeconds>(deep?360:60)){status="time_limit";break;}
                        if(!Target.CanPause&&Resume.Beijing.Date!=now.Date){status="midnight";break;}
                        bool longChat=deep&&t.kind=="chat"&&t.pattern==null&&p.Rows.Count>=110;
                        t.TryLargeWheel=t.kind=="chat"&&(stable>=4||(deep&&pages>=2)||longChat);
                        int stride=longChat?4:(deep&&pages>=2&&t.kind=="chat"&&t.pattern==null)?2:1;
                        for(int j=0;j<stride;j++){t.Step(true);steps++;}
                        int previousCount=p.Rows.Count;
                        var page=t.Read(p.Rows);
                        if(audit!=null)batch.Inspect(s.id,t,audit,page,t.lastComplete!=null);
                        string r=p.Add(page);
                        if(r=="gap"&&t.kind=="chat"&&t.lastComplete!=null&&
                           Increment.ResolvedClock(page,p.Rows,now)&&t.ConfirmHead(page)){
                            p.Rows=new List<Row>(page);
                            resolvedClocks++;r="stable";
                        }
                        if(r=="stable"){
                            stable++;
                            if(stable==5&&t.pattern!=null&&!t.useWheel){t.useWheel=true;stable=0;}
                            if(watchHistory&&scanTime.ElapsedMilliseconds-lastAdvanceMs>=IdleLimitMs)continue;
                            if(watchHistory&&recoveryTried){
                                // A static viewport may still be loading history.
                                // Back off and avoid repeatedly invoking the button.
                                Thread.Sleep(1000);
                                continue;
                            }
                            if(stable>=(t.viewportMoved?21:10)){
                                recoveryTried=true;
                                Thread.Sleep(440);page=t.Read();
                                if(audit!=null)batch.Inspect(s.id,t,audit,page,true);
                                r=p.Add(page);
                                if(r=="stable"&&(!watchHistory||scanTime.ElapsedMilliseconds-lastAdvanceMs<IdleLimitMs)&&t.RequestMore()){
                                    page=t.Read();
                                    if(audit!=null)batch.Inspect(s.id,t,audit,page,true);
                                    r=p.Add(page);
                                }
                                if(r=="stable"){
                                    if(watchHistory)continue;
                                    status=t.viewportMoved?"moved_same_list":"unchanged";break;
                                }
                            }
                            else continue;
                        }
                        if(r!="older"){status=r;break;}
                        if(watchHistory){
                            // The new prefix is anchored to the previous page. Same-
                            // minute messages count, separator-only changes do not.
                            scanTime.Stop();
                            if(p.Rows.Take(p.Rows.Count-previousCount).Any(row=>!Row.IsTime(row.Text))){
                                lastAdvanceMs=scanTime.ElapsedMilliseconds;
                                recoveryTried=false;
                            }
                        }
                        pages++;stable=0;
                        Progress(p,now,pages,steps,t,timer);
                        // Keep an independently verified snapshot in memory. A later
                        // mismatch may not contaminate this shorter, separate batch.
                        if(options.Collect&&t.kind=="chat"&&!p.Reached(now)){
                            var snapshot=t.lastComplete;
                            if(snapshot==null&&!checkpointTried&&p.Rows.Count>=110){
                                checkpointTried=true;snapshot=t.Read();
                            }
                            if(snapshot!=null&&Increment.Verified(snapshot,p.Rows)){
                                checkpoint=new Pages();checkpoint.Add(new List<Row>(p.Rows));
                                Journal.Write(journal,s,checkpoint,now);
                            }
                        }
                        if(!deep){status="older_confirmed";break;}
                        if(watchHistory)scanTime.Start();
                    }
                    scanTime.Stop();
                    scanStatus=status;
                    if(t.needsVerification){
                        phase="verify";
                        if(audit!=null)State("verifying",pausedMs);
                        consistency="pending";
                        // A full fallback just sampled the same list. Avoid a second,
                        // expensive UIA enumeration and a race with incoming messages.
                        long verifyStart=timer.ElapsedMilliseconds;
                        bool recheck=t.lastComplete==null;
                        var current=t.lastComplete??t.Read();
                        if(audit!=null&&recheck)batch.Inspect(s.id,t,audit,current,true);
                        verifyMs+=timer.ElapsedMilliseconds-verifyStart;
                        int previous=p.Rows.Count;
                        int previousMessages=p.MessageCount;
                        difference=Increment.Difference(current,p.Rows);
                        comparison=Increment.Reconcile(current,p,now);
                        if(comparison=="exact"||comparison=="aligned"){
                            consistency="verified";
                            if(previous!=p.Rows.Count){pages++;Progress(p,now,pages,steps,t,timer);}
                            // A slow provider can finish loading just as we time out.
                            // Keep the verified prefix and continue on the same target.
                            if(status=="idle_timeout"&&p.MessageCount>previousMessages){
                                lastAdvanceMs=scanTime.ElapsedMilliseconds;
                                recoveryTried=false;
                                foundDuringVerification=true;
                                if(journal!=null){
                                    checkpoint=new Pages();checkpoint.Add(new List<Row>(p.Rows));
                                    Journal.Write(journal,s,checkpoint,now);
                                }
                            }
                        }else{
                            consistency="mismatch";
                            status="verification_failed";
                        }
                    }
                }while(foundDuringVerification);
                if(!Target.CanPause&&Resume.Beijing.Date!=now.Date)status="midnight";
                if(consistency!="mismatch"&&status!="midnight"){
                    items=p.Export(now,out undated,out media,out ordered);
                    if(!ordered)status="time_conflict";
                    else if(deep&&p.Reached(now)&&(status=="idle_timeout"||status=="time_limit"||status=="step_limit"||status=="unchanged"||status=="moved_same_list"))status="crossed_start";
                }
            }
            break;
           }catch(ChatBusy){
              // Discard all stale UIA handles and pending reverse scrolls. The user
              // may have moved the viewport. Reacquire and reconcile before any input.
              scanTime.Stop();t=null;pauses++;
              var wait=Stopwatch.StartNew();
              State("paused",pausedMs);
              bool ready=Resume.Wait(ParallelBatch.Waiting,()=>Target.Stopping||Target.FocusChanged,()=>wait.ElapsedMilliseconds,()=>Thread.Sleep(250));
              pausedMs+=wait.ElapsedMilliseconds;
              if(!ready){status="stopped";break;}
              State("checking",pausedMs);
           }
          }
        }catch(Exception ex){
            errorCode=ex.HResult.ToString("X8");
            string[] allowed={"window_collision","weak_anchor","anchor_mismatch","trial_cancelled","stopped","invalid_checkpoint","no_checkpoint","window_changed","time_conflict","not_at_bottom","in_use","window_timeout","no_bounds","focus_changed","unavailable","empty","ocr_empty","title_not_verified","capture_failed","ocr_not_installed","ocr_size","ocr_timeout"};
            status=allowed.Contains(ex.Message)||ex.Message=="foreign_anchor"?ex.Message:"error_"+ex.GetType().Name;
            if(t!=null&&t.needsVerification)consistency="unverified";
        }finally{
            scanTime.Stop();
            if(audit!=null)audit.endMs=batch.Millis;
            if(t!=null){long start=timer.ElapsedMilliseconds;restore=t.Restore(options.Trial);restoreMs=timer.ElapsedMilliseconds-start;}
        }
        if(audit!=null){
            batch.Register(s.id,p.Rows);
            if(joined&&t!=null&&!t.lost&&!Target.Stopping&&!Target.FocusChanged&&restore!="user_active"&&restore!="interrupted"){
                try{
                    State("checking_tail",pausedMs);
                    audit.finalTail=batch.Compare(s.id,t);
                    if(audit.finalTail.reason=="foreign_anchor"){
                        status="foreign_anchor";consistency="mismatch";
                    }
                }catch(ChatBusy){audit.finalTailError="user_active";}
                catch(Exception ex){audit.finalTailError=ex.GetType().Name;}
            }
            State("finished",pausedMs);
        }
        if(options.Trial){
            if(matched&&pauses==0&&(restore=="reversed_steps"||restore=="at_bottom")){
                try{
                    returnCheck=batch.Compare(s.id,t);
                    returnedMatch=returnCheck.reason=="matched";
                    if(returnedMatch){
                        returned=returnCheck.shiftPx;
                        restore=!returned.HasValue?"unconfirmed":Math.Abs(returned.Value)<=2?"position_verified":"position_offset";
                    }else{status="anchor_mismatch";restore="unconfirmed";}
                }catch{restore="unconfirmed";}
            }
            return new {id=s.id,platform=s.platform,status=status,written=false,pauses=pauses,pausedMs=pausedMs,
                phase=phase,errorCode=errorCode,bindRetries=bindRetries,
                movedCheck=movedCheck,returnCheck=returnCheck,
                sampled=first,steps=steps,beginMs=beginStep,endMs=endStep,matched=matched,shiftPx=shifted,
                restore=restore,returnedMatch=returnedMatch,returnPx=returned,method=t==null?"none":t.method,
                elapsedMs=timer.ElapsedMilliseconds};
        }
        bool allowSave=options.Collect&&t!=null&&!t.lost&&!Target.Stopping&&!Target.FocusChanged&&
            status!="midnight"&&restore!="interrupted"&&(Target.CanPause||Resume.Beijing.Date==now.Date);
        if(allowSave&&checkpoint!=null&&Increment.CanUseSnapshot(status)){
            bool safe;
            var earlier=checkpoint.Export(now,out undated,out media,out safe);
            if(safe&&earlier.Count>0){
                if(scanStatus==null)scanStatus=status;
                items=earlier;usedCheckpoint=true;status="verified_partial";
            }
        }
        if(allowSave&&items.Count>0){
            string folder=Path.Combine(data,"inbox",s.id);
            Directory.CreateDirectory(folder);
            if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException();
            Save(Path.Combine(folder,"batch-"+stamp+".json"),new {platform=s.platform,group=s.group,rows=items,capture=new {group=s.group,mode=s.platform=="qq"?"window_ocr":"window_text",coverage="partial",status=status,undated=undated,media=media,observedAt=now.ToString("s")}});
            written=true;
            if(journal!=null){
                if(status=="crossed_start"){
                    if(File.Exists(journal))File.Delete(journal);
                }else if(!usedCheckpoint&&consistency!="mismatch")Journal.Write(journal,s,p,now);
            }
        }
        var marks=p.Rows.Select(row=>row.Time(now)).Where(v=>v.HasValue).Select(v=>v.Value.ToString("s")).ToArray();
        return new {id=s.id,platform=s.platform,status=status,pauses=pauses,pausedMs=pausedMs,continued=options.Continue,first=first,steps=steps,pages=pages,older=p.Growth,overlap=p.Overlap,
            audit=audit,phase=phase,errorCode=errorCode,bindRetries=bindRetries,
            scanMs=scanTime.ElapsedMilliseconds,idleLimitMs=watchHistory?(long?)IdleLimitMs:null,
            idleMs=watchHistory?(long?)(scanTime.ElapsedMilliseconds-lastAdvanceMs):null,
            from=now.AddHours(-24).ToString("s"),through=now.ToString("s"),earliest=marks.FirstOrDefault(),latest=marks.LastOrDefault(),
            merged=p.Rows.Count,markers=marks.Length,consistency=consistency,comparison=comparison,scanStatus=scanStatus,
            difference=difference,resolvedClocks=resolvedClocks,settledRetries=t==null?0:t.unsettled,refreshes=t==null?0:t.refreshes,
            checkpointRows=usedCheckpoint?checkpoint.Rows.Count:0,
            checkpointEarliest=usedCheckpoint?checkpoint.Rows.Select(row=>row.Time(now)).Where(v=>v.HasValue).Select(v=>v.Value.ToString("s")).FirstOrDefault():null,
            method=t==null?"none":t.method,restore=restore,
            eligible=items.Count,media=media,undated=undated,written=written,selectedMs=selectedMs,initialMs=initialMs,
            elapsedMs=timer.ElapsedMilliseconds,restoreMs=restoreMs,verifyMs=verifyMs,
            cache=t==null?null:new {lists=t.cachedLists,ms=t.cacheMs,fallbacks=t.cacheFallbacks,stableHeads=t.stableHeads},
            reads=t==null?null:new {full=t.fullReads,incremental=t.fastReads,rows=t.readRows,fallbacks=t.fallbacks,readMs=t.readMs,stepMs=t.stepMs},
            scroll=t==null?null:new {moved=t.viewportMoved,visible=t.visibleRows,canScrollItem=t.itemAvailable,itemRequests=t.itemMoves,hasPattern=t.pattern!=null}};
    }
    static int Main(string[] args){
        if(args.Length==1&&args[0]=="--self-test")return Tests.Run();
        if(args.Length==1&&args[0]=="--ocr-self-test")return QqOcr.SelfTest();
        options=Selection.Parse(args);
        if(options==null)return 2;
        string root=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,".."));
        data=Path.Combine(root,"work","group-study");
        if(!File.Exists(Path.Combine(data,"sources.json")))return 3;
        Target.CancelFile=Path.Combine(data,"STOP");
        if(Target.Stopping)return 4;
        bool created;
        using(var gate=new Mutex(true,"Local\\GroupStudyDigestBatch",out created)){
            if(!created)return 5;
            try{
                Target.SetProcessDPIAware();
                stamp=DateTime.UtcNow.AddHours(8).ToString("yyyyMMdd-HHmmss-fff");
                var sources=Json.Deserialize<Config>(File.ReadAllText(Path.Combine(data,"sources.json"))).sources;
                if(sources==null||sources.Any(s=>!Regex.IsMatch(s.id??"","^[a-z][a-z0-9_-]{1,25}$")||String.IsNullOrWhiteSpace(s.group)||Regex.IsMatch(s.group,"^(微信|QQ|聊天记录|WeChat|Weixin|腾讯QQ|文件传输助手)$",RegexOptions.IgnoreCase)))return 6;
                if(sources.GroupBy(s=>s.id).Any(g=>g.Count()!=1)||sources.GroupBy(s=>s.platform+"|"+s.group).Any(g=>g.Count()!=1))return 6;
                var selected=options.Pick(sources);
                if(selected.Count==0)return 9;
                string file=Path.Combine(data,"probe-"+(options.Request??stamp)+".json");
                if(File.Exists(file)||(options.Request!=null&&selected.Any(s=>File.Exists(TraceFor(s.id)))))return 10;
                if(options.Parallel!=null){
                    if(options.Collect&&!options.Continue&&selected.Any(s=>File.Exists(Journal.PathFor(data,s))))return 11;
                    using(var batch=new ParallelBatch(selected.Count,Resume.Beijing)){
                        var parallel=batch.Run(selected,s=>Run(s,batch));
                        Save(file,new {mode=options.Trial?"trial":options.Collect?"collect":"check24h",
                            request=options.Request,stamp=stamp,parallel=true,windows=batch.Windows,crossCheck=options.Check?batch.CrossCheck(selected):null,
                            focusChanged=Target.FocusChanged,interrupted=Target.Stopping,results=parallel});
                    }
                    return Target.FocusChanged?7:0;
                }
                var info=new List<object>();
                foreach(var s in selected){
                    if(Target.Stopping||Target.FocusChanged)break;
                    info.Add(Run(s));
                }
                Save(file,new {mode=options.Collect?"collect":options.Check?"check24h":"probe",request=options.Request,stamp=stamp,focusChanged=Target.FocusChanged,interrupted=Target.Stopping,results=info});
                return Target.FocusChanged?7:0;
            }catch{return 8;}
        }
    }
}
internal static class Tests {
    public static int Run(){
        try{
            var now=new DateTime(2026,3,1,14,0,0);
            if(new Row("昨天 13:00").Time(now)!=now.AddDays(-1).AddHours(-1))return 10;
            if(new Row("12月30日 9:08").Time(now)!=new DateTime(2025,12,30,9,8,0))return 11;
            Func<string,List<Row>> page=str=>str.Split('|').Select(t=>new Row(t)).ToList();
            var p=new Pages();
            if(p.Add(page("10:01|m|n|n|s"))!="first"||p.Add(page("昨天 13:20|y|昨天 16:32|z|10:01|m|n"))!="older"||p.Growth!=4||!p.Reached(now))return 12;
            int u,m;bool o;
            if(p.Export(now,out u,out m,out o).Count!=5||!o)return 13;
            if(p.Add(page("none|x|y"))!="gap")return 14;
            var q=new Pages();q.Add(page("x|y|z|x|y|z"));if(q.Add(page("a|x|y|z"))!="ambiguous_overlap")return 15;
            var h=new Pages();h.Add(page("hi|[图片]|12:00|a|11:00|b"));if(h.Export(now,out u,out m,out o).Count>0||o||u!=1||m!=1)return 16;
            return BatchTests.Run();
        }catch{return 17;}
    }
}
