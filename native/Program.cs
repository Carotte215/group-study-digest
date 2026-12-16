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
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=32000000};
    static string data;
    static bool save,qq;
    static string stamp;
    static void Save(string file,object dataObj){
        var text=Json.Serialize(dataObj);
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        File.WriteAllText(tmp,text,new UTF8Encoding(false));
        File.Move(tmp,file);
    }
    static object Run(Source s){
        string status="unavailable",restore="untouched";
        long selectedMs=0,initialMs=0;
        int pages=0,steps=0,first=0,undated=0,media=0;
        bool ordered=true;var p=new Pages();Target t=null;
        DateTime now=DateTime.UtcNow.AddHours(8);
        var timer=Stopwatch.StartNew();
        var items=new List<object>();bool written=false;
        try{
            t=Target.Select(s,out status);
            selectedMs=timer.ElapsedMilliseconds;
            if(t!=null){
                if(!t.AtEnd())throw new InvalidOperationException("not_at_bottom");
                var firstPage=t.Read();
                initialMs=timer.ElapsedMilliseconds-selectedMs;
                first=firstPage.Count;
                if(first==0)throw new InvalidOperationException("empty");
                p.Add(firstPage);pages++;
                status="step_limit";int stable=0;
                int max=save?850:32;
                var scanTime=Stopwatch.StartNew();
                for(int k=0;k<max;k++){
                    if(p.Reached(now)){status="crossed_start";break;}
                    if(scanTime.Elapsed.TotalSeconds>(save?360:60)){status="time_limit";break;}
                    if(DateTime.UtcNow.AddHours(8).Date!=now.Date){status="midnight";break;}
                    t.TryLargeWheel=t.kind=="chat"&&(stable>=4||(save&&pages>=2));
                    int stride=(save&&pages>=2&&t.kind=="chat"&&t.pattern==null)?2:1;
                    for(int j=0;j<stride;j++){t.Step(true);steps++;}
                    var page=t.Read();
                    string r=p.Add(page);
                    if(r=="stable"){
                        stable++;
                        if(stable==5&&t.pattern!=null&&!t.useWheel){t.useWheel=true;stable=0;}
                        if(stable>=(t.viewportMoved?21:10)){
                            Thread.Sleep(440);r=p.Add(t.Read());
                            if(r=="stable"&&t.RequestMore())r=p.Add(t.Read());
                            if(r=="stable"){status=t.viewportMoved?"moved_same_list":"unchanged";break;}
                        }
                        else continue;
                    }
                    if(r!="older"){status=r;break;}
                    pages++;stable=0;
                    if(!save){status="older_confirmed";break;}
                }
                items=p.Export(now,out undated,out media,out ordered);
                if(!ordered)status="time_conflict";
            }
        }catch(Exception ex){
            string[] allowed={"not_at_bottom","in_use","window_timeout","no_bounds","focus_changed","unavailable","empty","ocr_empty","title_not_verified","capture_failed","ocr_not_installed","ocr_size","ocr_timeout"};
            status=allowed.Contains(ex.Message)?ex.Message:"error_"+ex.GetType().Name;
        }finally{
            if(t!=null)restore=t.Restore();
        }
        if(save&&items.Count>0&&t!=null&&!t.lost&&!Target.Stopping&&!Target.FocusChanged&&status!="midnight"&&restore!="interrupted"){
            string folder=Path.Combine(data,"inbox",s.id);
            Directory.CreateDirectory(folder);
            if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException();
            Save(Path.Combine(folder,"batch-"+stamp+".json"),new {platform=s.platform,group=s.group,rows=items,capture=new {group=s.group,mode=s.platform=="qq"?"window_ocr":"window_text",coverage="partial",status=status,undated=undated,media=media,observedAt=now.ToString("s")}});
            written=true;
        }
        return new {id=s.id,platform=s.platform,status=status,first=first,steps=steps,pages=pages,older=p.Growth,overlap=p.Overlap,method=t==null?"none":t.method,restore=restore,eligible=items.Count,media=media,undated=undated,written=written,selectedMs=selectedMs,initialMs=initialMs,elapsedMs=timer.ElapsedMilliseconds,scroll=t==null?null:new {moved=t.viewportMoved,visible=t.visibleRows,canScrollItem=t.itemAvailable,itemRequests=t.itemMoves,hasPattern=t.pattern!=null}};
    }
    static int Main(string[] args){
        if(args.Length==1&&args[0]=="--self-test")return Tests.Run();
        if(args.Length==1&&args[0]=="--ocr-self-test")return QqOcr.SelfTest();
        if(args.Any(a=>a!="--probe"&&a!="--collect"&&a!="--qq-ocr"&&a!="--all")||(args.Contains("--collect")&&args.Contains("--probe")))return 2;
        save=args.Contains("--collect");qq=args.Contains("--qq-ocr");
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
                var selected=sources.Where(s=>qq?(s.platform=="qq"&&s.mode=="both"):(s.platform=="wechat"&&(s.mode=="both"||(!save&&s.mode=="window")))).ToList();
                if(selected.Count==0)return 9;
                if(!save&&!args.Contains("--all"))selected=selected.Take(1).ToList();
                string file=Path.Combine(data,"probe-"+stamp+".json");
                var info=new List<object>();
                foreach(var s in selected){
                    if(Target.Stopping||Target.FocusChanged)break;
                    info.Add(Run(s));
                }
                Save(file,new {mode=save?"collect":"probe",focusChanged=Target.FocusChanged,interrupted=Target.Stopping,results=info});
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
            return 0;
        }catch{return 17;}
    }
}
