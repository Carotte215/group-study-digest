// Test-only adapters. No Windows desktop, UIA, active accounts or real inbox.
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;

internal static class TestClock {
    [ThreadStatic] public static long delay;
    // The second process must have its own batch filename even when the
    // first one already published a partial batch before the restart.
    public static long ms=Environment.GetEnvironmentVariable("SCENARIO")=="resume"?90000:0;
    public static bool multi {get{return Environment.GetEnvironmentVariable("SCENARIO").StartsWith("parallel");}}
    public static DateTime UtcNow {get{return new DateTime(2026,12,31,15,59,30,DateTimeKind.Utc).AddMilliseconds(ms);}}
}
internal static class Thread {public static void Sleep(int milliseconds){
    if(TestClock.multi)System.Threading.Thread.Sleep(milliseconds);else TestClock.ms+=milliseconds;
}}
internal class Stopwatch {
    bool running;
    long elapsed,started;
    public static Stopwatch StartNew(){var s=new Stopwatch();s.Start();return s;}
    public void Start(){if(!running){running=true;started=Now;}}
    public void Stop(){if(running){elapsed+=Now-started;running=false;}}
    readonly System.Diagnostics.Stopwatch wall=System.Diagnostics.Stopwatch.StartNew();
    long Now {get{return TestClock.multi?wall.ElapsedMilliseconds+TestClock.delay:TestClock.ms;}}
    public long ElapsedMilliseconds {get{return elapsed+(running?Now-started:0);}}
    public TimeSpan Elapsed {get{return TimeSpan.FromMilliseconds(ElapsedMilliseconds);}}
}
internal class QqOcr {public static int SelfTest(){throw new NotSupportedException();}}
internal class Target {
    public IntPtr handle=new IntPtr(19);
    public uint pid=22;
    public bool lost,needsVerification,TryLargeWheel,useWheel,viewportMoved,itemAvailable;
    public object pattern;
    public int unsettled,refreshes,fullReads,fastReads,readRows,fallbacks,cachedLists,cacheFallbacks,stableHeads,visibleRows,itemMoves;
    public long readMs,stepMs,cacheMs;
    public string method="fixture",kind="chat";
    public List<Row> lastComplete;
    [ThreadStatic] public static bool CanPause;
    public static bool FocusChanged;
    string group;
    int position;
    static readonly System.Threading.Barrier peers=new System.Threading.Barrier(3);
    static readonly System.Diagnostics.Stopwatch busyPeriod=new System.Diagnostics.Stopwatch();
    static int discoveryFailures;
    public static string CancelFile;
    static string mode{get{return Environment.GetEnvironmentVariable("SCENARIO");}}
    static int calls=0;
    static bool firstPause=false,secondPause=false,restarted=false;
    static long busyFrom=-1;
    static string root{get{return Path.GetDirectoryName(CancelFile);}}
    static void Event(string value){File.AppendAllText(Path.Combine(root,"events.txt"),TestClock.ms+" "+value+"\n");}
    public static bool SetProcessDPIAware(){return true;}
    public static bool Stopping {get{
        if(mode=="stop"&&TestClock.ms>=1500)File.WriteAllText(CancelFile,"");
        return File.Exists(CancelFile);
    }}
    public static bool Busy(){
        if(TestClock.multi)return busyPeriod.IsRunning&&busyPeriod.ElapsedMilliseconds<650;
        if(mode=="stop")return true;
        if(mode=="startup"&&TestClock.ms<4000)return true;
        if(busyFrom<0)return false;
        long e=TestClock.ms-busyFrom;
        if(mode=="long_wait")return e<420000;
        if(mode=="bounce")return e<1000||(e>=3250&&e<4500);
        return e<2000;
    }
    public static Target Select(Source s,out string status){
        if(TestClock.multi){
            status="ready";
            if(mode=="parallelTransient"&&s.id=="qb"&&discoveryFailures++==0)
                throw new System.Runtime.InteropServices.COMException();
            if(mode=="parallelMissing"&&s.id=="qc"){status="not_open";return null;}
            return new Target{group=s.id,handle=new IntPtr(mode=="parallelCollision"?19:s.id[1])};
        }
        if(Busy())throw new Exception("selection while busy");
        Event("select");
        if(mode=="resume"||mode=="mismatch"||mode=="dupe"||mode=="label"){
            TestClock.ms=90000;restarted=true;
        }
        var t=new Target();
        if(mode=="changed"&&firstPause)t.handle=new IntPtr(444);
        if(mode=="minimized"&&firstPause){status="minimized";return null;}
        status="ready";
        return t;
    }
    public bool AtEnd(){return true;}
    public bool ConfirmHead(List<Row> rows){return false;}
    public bool RequestMore(){Event("more");return false;}
    public TailSample SampleTail(int limit){
        var sample=new TailSample();
        if(mode.EndsWith("Check")||mode=="parallelPause"){
            if(mode=="parallelGrowthCheck"&&position>0)
                for(int i=9;i>=0;i--)sample.Add(new Row("new-"+i),100-i);
            for(int i=9;i>=0&&sample.Count<limit;i--)sample.Add(new Row(group+"-private-"+i),300-i);
            if(sample.Count<limit)sample.Add(Resume.Normalize(new Row("23:40"),Resume.Beijing),0);
            return sample;
        }
        string label=mode=="parallelSame"?"all":group;
        if(mode=="parallelSwap"&&position>0&&group=="qb")label="qa";
        if(mode=="parallelUnknown"&&position>0&&group=="qb")label="unknown";
        if(mode=="parallelBurst"&&position>0)
            for(int i=0;i<10;i++)sample.Add(new Row("incoming-"+i),600-i*10);
        if(mode=="parallelIncoming"&&position>0)sample.Add(new Row("new"),60);
        for(int i=0;i<18&&sample.Count<limit;i++)sample.Add(new Row(label+"-private-"+i),500-i*30+position*90);
        return sample;
    }
    public void Step(bool older){
        if(TestClock.multi){
            if(mode=="parallelCrash"||mode=="parallelPause"&&!busyPeriod.IsRunning){
                if(!peers.SignalAndWait(3000))throw new Exception("workers not concurrent");
                if(mode=="parallelCrash")Environment.Exit(73);
                lock(peers)if(!busyPeriod.IsRunning)busyPeriod.Start();
                if(group=="qc")System.Threading.Thread.Sleep(900);
            }
            if(ParallelBatch.Busy())throw new ChatBusy();
            if(mode=="parallelIdleCheck"&&group=="qa"){TestClock.delay+=60000;return;}
            position++;
            System.Threading.Thread.Sleep(60);
            return;
        }
        if(Busy())throw new Exception("step while busy");
        Event("step");calls++;
        if(mode=="crash")Environment.Exit(73);
        if(mode=="idle"){TestClock.ms+=30000;return;}
        if(mode=="flat"||mode=="late"){TestClock.ms+=1000;return;}
        if(mode=="progress"||mode=="many"){TestClock.ms+=mode=="many"?200:50000;return;}
        if(mode=="final_progress"){TestClock.ms+=calls==1?120000:1000;return;}
        if(mode=="budget"&&firstPause){TestClock.ms+=5000;return;}
        if(mode=="resume"||mode=="normal"||mode=="startup")return;
        if(!firstPause||(mode=="twice"&&!secondPause)){
            if(firstPause)secondPause=true;
            firstPause=true;
            if(mode=="midnight")TestClock.ms=30000;
            if(mode=="budget")TestClock.ms=110000;
            busyFrom=TestClock.ms;
            Event("busy");
            throw new ChatBusy();
        }
    }
    public List<Row> Read(List<Row> old=null){
        if(TestClock.multi){
            if(ParallelBatch.Busy())throw new ChatBusy();
            var data=new List<string>{"23:40"};
            string owner=mode=="parallelSwapCheck"&&group=="qb"&&position>0?"qa":group;
            for(int i=0;i<10;i++)data.Add(owner+"-private-"+i);
            if(mode=="parallelGrowthCheck")for(int i=0;i<10;i++)data.Add("new-"+i);
            if(mode=="parallelSharedCheck"&&group!="qc")
                for(int i=0;i<8;i++)data.Insert(0,"forward-"+i);
            if(position>0||mode=="parallelResume")data.InsertRange(0,new[]{"昨天 23:59","old","00:01",group+"-early"});
            lastComplete=data.Select(x=>Resume.Normalize(new Row(x),Resume.Beijing)).ToList();
            return lastComplete;
        }
        if(Busy())throw new Exception("read while busy");
        if(mode=="before_first")Environment.Exit(73);
        Event("read");fullReads++;
        if((mode=="progress"||mode=="many")&&old!=null){
            // Multiple earlier messages can belong to the very same minute.
            var history=new List<Row>(old);
            history.InsertRange(0,new[]{new Row("2026-12-31 23:40"),new Row("older-"+fullReads)});
            if(fullReads>=(mode=="many"?855:6))history.Insert(0,new Row("2026-12-30 23:59"));
            lastComplete=history;
            return history;
        }
        if(mode=="final_progress"&&calls==1&&old!=null){
            needsVerification=true;lastComplete=null;
            return old;
        }
        var day=Resume.Beijing;
        bool tomorrow=day.Year==2027;
        string earlier=tomorrow?"前天 ":"昨天 ";
        string today=tomorrow?"昨天 ":"";
        var body=new List<string>{today+"23:40","one","two","[图片]","three","four",today+"23:55","five","six","seven","eight","nine","ten"};
        if(mode=="mismatch")body[4]="changed";
        if(mode=="dupe")body.AddRange(body.ToArray());
        if(mode=="label")body[0]=today+"23:41";
        if(mode=="idle"||mode=="budget"||mode=="flat"||(mode=="late"&&calls<25)){
            if(mode=="idle"&&old!=null)body.Add("live-tail-"+calls);
        }
        else if(mode=="final_progress"&&calls>0){
            body.InsertRange(0,new[]{today+"23:35","added"});
            if(calls>1)body.Insert(0,earlier+"23:59");
        }
        else if(old!=null||restarted)body.InsertRange(0,new[]{earlier+"23:59","exclude-old",today+"00:01","early-1","early-2"});
        if((old==null&&(firstPause||restarted))&&mode!="dupe"){
            body.Add(tomorrow?"00:00":today+"23:59");
            body.Add("exclude-new");
        }
        lastComplete=body.Select(x=>Resume.Normalize(new Row(x),day)).ToList();
        readRows+=lastComplete.Count;
        return lastComplete;
    }
    public string Restore(bool shortTrial=false){
        if(lost)return "interrupted";
        if(TestClock.multi){position=mode=="parallelOffset"&&group=="qa"?-1:0;return "reversed_steps";}
        Event("restore");return "untouched";
    }
}
