using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

// One process owns the existing session mutex. UIA elements stay on the
// acquiring worker. A busy edge invalidates every worker's selection, even
// if it was inside a long UIA call for the whole foreground interval.
internal sealed class ParallelBatch : IDisposable {
    readonly int count;
    readonly object sync=new object();
    readonly object discovery=new object();
    readonly Dictionary<IntPtr,string> owners=new Dictionary<IntPtr,string>();
    readonly Dictionary<string,TailSample> anchors=new Dictionary<string,TailSample>();
    readonly Dictionary<string,HashSet<string>> sequences=new Dictionary<string,HashSet<string>>();
    readonly ManualResetEventSlim ready=new ManualResetEventSlim(false);
    readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
    bool cancelled;
    public readonly DateTime Through;
    public long Millis {get{return clock.ElapsedMilliseconds;}}
    public int Windows {get{lock(sync)return owners.Count;}}
    public ParallelBatch(int size,DateTime through){count=size;Through=through;}
    public void Dispose(){ready.Dispose();}

    static volatile bool enabled;
    static int generation;
    [ThreadStatic] static int observed;
    public static bool Busy(){
        if(!enabled)return Target.Busy();
        if(Target.Busy()){Interlocked.Increment(ref generation);return true;}
        return observed!=Volatile.Read(ref generation);
    }
    public static bool Waiting(){
        if(!enabled)return Target.Busy();
        int previous=observed;
        observed=Volatile.Read(ref generation);
        return Busy()||observed!=previous;
    }
    public object[] Run(List<Source> sources,Func<Source,object> work){
        var results=new object[count];
        var threads=new List<System.Threading.Thread>();
        enabled=true;
        try{
            for(int i=0;i<count;i++){
                int slot=i;
                var worker=new System.Threading.Thread(()=>{
                    var s=sources[slot];
                    try{results[slot]=work(s);}
                    catch(Exception){
                        results[slot]=new {id=s.id,platform=s.platform,status="worker_error",written=false};
                    }finally{
                        lock(sync){
                            if(!ready.IsSet){cancelled=true;ready.Set();}
                        }
                    }
                });
                worker.SetApartmentState(ApartmentState.MTA);
                worker.Start();
                threads.Add(worker);
            }
            foreach(var worker in threads)while(!worker.Join(150))Busy();
            return results;
        }finally{
            lock(sync){cancelled=true;ready.Set();}
            foreach(var worker in threads)worker.Join();
            enabled=false;
        }
    }
    public void Claim(string id,IntPtr handle){
        lock(sync){
            string owner;
            if(handle==IntPtr.Zero||owners.TryGetValue(handle,out owner)&&owner!=id)
                throw new InvalidOperationException("window_collision");
            owners[handle]=id;
        }
    }
    // The desktop provider may reject simultaneous discovery calls. Retry
    // only this read-only phase, before any scrolling, on the same worker.
    public Target Select(Source s,out string status,ref int retries){
        lock(discovery){
            for(int attempt=0;;attempt++){
                if(Target.Stopping||Target.FocusChanged)throw new InvalidOperationException("stopped");
                if(Busy())throw new ChatBusy();
                try{return Target.Select(s,out status);}
                catch(System.Runtime.InteropServices.COMException){
                    if(attempt>=2)throw;
                    retries++;
                    System.Threading.Thread.Sleep(300*(attempt+1));
                }
            }
        }
    }
    public TailSample Sample(Target t,int limit=16){
        lock(discovery){
            if(Busy())throw new ChatBusy();
            try{return t.SampleTail(limit);}
            catch(System.Runtime.InteropServices.COMException){
                System.Threading.Thread.Sleep(300);
                if(Busy())throw new ChatBusy();
                return t.SampleTail(limit);
            }
        }
    }
    // The short test requires all requested windows before the first move.
    // No raw row or reusable content fingerprint goes into the report.
    public void Rendezvous(string id,TailSample sample){
        lock(sync){
            if(!anchors.ContainsKey(id)){
                if(!sample.Strong)throw new InvalidOperationException("weak_anchor");
                anchors.Add(id,sample);
                if(anchors.Count==count){
                    foreach(var pair in anchors)
                        if(!Matches(pair.Key,pair.Value)){cancelled=true;break;}
                    ready.Set();
                }
            }
        }
        while(!ready.Wait(150)){
            if(Target.Stopping||Target.FocusChanged)throw new InvalidOperationException("stopped");
            if(Busy())throw new ChatBusy();
        }
        if(cancelled)throw new InvalidOperationException("trial_cancelled");
        if(Busy())throw new ChatBusy();
        if(!Matches(id,sample))throw new InvalidOperationException("anchor_mismatch");
    }
    public bool Matches(string id,TailSample sample){
        return anchors.All(pair=>sample.Occurrences(pair.Value)==(pair.Key==id?1:0));
    }
    // Compare against every group's pre-read tail, not just the newest 16
    // rows. No message, nickname or fingerprint leaves this process.
    public void Inspect(string id,Target t,CheckAudit audit,List<Row> rows,bool full){
        if(rows==null||rows.Count==0)return;
        var sample=new TailSample();
        for(int i=rows.Count-1;i>=0;i--)sample.Add(rows[i],null);
        if(full)audit.fullLists++;else audit.fragments++;
        foreach(var pair in anchors){
            if(pair.Key==id||sample.Occurrences(pair.Value)==0)continue;
            audit.otherSource=pair.Key;
            t.lost=true;
            throw new InvalidOperationException("foreign_anchor");
        }
        if(!full)return;
        var anchor=anchors[id];
        int n=sample.Occurrences(anchor);
        int? offset=n==1?(int?)sample.Offset(anchor):null;
        var result=new {rows=rows.Count,reason=n==1?"matched":n==0?"missing_anchor":"duplicate_anchor",
            newerRows=offset,inside16=offset.HasValue&&offset.Value+anchor.Length<=16,
            textOnlyMatches=n==0?sample.TextOccurrences(anchor):(int?)null};
        if(audit.first==null)audit.first=result;
        audit.latest=result;
        if(n==1)audit.matchedLists++;
        else if(audit.firstMismatch==null)audit.firstMismatch=result;
    }
    // Screen the entire merged list, including the interior where a tail
    // alone would not catch a misplaced page. Exclude clocks and media.
    public void Register(string id,List<Row> rows){
        var text=rows.Where(r=>!r.Media&&!Row.IsTime(r.Text)).Select(r=>r.Key).ToArray();
        var keys=new HashSet<string>(StringComparer.Ordinal);
        for(int i=0;i+8<=text.Length;i++){
            var span=text.Skip(i).Take(8).ToArray();
            if(span.Distinct().Take(3).Count()<3)continue;
            keys.Add(string.Concat(span.Select(v=>v.Length.ToString()+":"+v)));
        }
        lock(sync)sequences[id]=keys;
    }
    public object CrossCheck(List<Source> sources){
        var pairs=new List<object>();
        for(int i=0;i<sources.Count;i++)for(int j=i+1;j<sources.Count;j++){
            string left=sources[i].id,right=sources[j].id;
            HashSet<string> a,b;
            sequences.TryGetValue(left,out a);sequences.TryGetValue(right,out b);
            bool comparable=a!=null&&b!=null&&a.Count>0&&b.Count>0;
            pairs.Add(new {left=left,right=right,leftSequences=a==null?0:a.Count,rightSequences=b==null?0:b.Count,
                shared=comparable?(int?)a.Count(x=>b.Contains(x)):null});
        }
        return pairs;
    }
    public TailCheck Compare(string id,Target t){
        var sample=Sample(t);
        var anchor=anchors[id];
        // A burst of messages can push the entire original sequence outside
        // the short sample. Expand once without moving the viewport. Never
        // explain away a foreign or duplicate sequence as a busy chat.
        for(int attempt=0;;attempt++){
            int own=sample.Occurrences(anchor);
            bool foreign=anchors.Any(p=>p.Key!=id&&sample.Occurrences(p.Value)>0);
            if(!foreign&&own==0&&attempt==0&&sample.Count==16){
                sample=Sample(t,48);
                continue;
            }
            var result=new TailCheck{examined=sample.Count,expanded=attempt>0,
                reason=foreign?"foreign_anchor":own>1?"duplicate_anchor":own==0?"missing_anchor":"matched"};
            if(result.reason=="matched"){
                result.newerRows=sample.Offset(anchor);
                result.shiftPx=sample.Shift(anchor);
            }
            return result;
        }
    }
}
internal sealed class CheckAudit {
    public int fullLists,matchedLists,fragments;
    public string otherSource;
    public object first,latest,firstMismatch;
    public TailCheck finalTail;
    public string finalTailError;
    public long? startMs,endMs;
}
internal sealed class TailCheck {
    public int examined;
    public bool expanded;
    public string reason;
    public int? newerRows;
    public double? shiftPx;
}

// Keep a bounded tail in memory. Incoming messages can extend it while the
// test is running, so compare ordered sequences at every possible offset.
internal sealed class TailSample {
    readonly List<Row> rows=new List<Row>();
    readonly List<double?> top=new List<double?>();
    const int Limit=12;
    public int Count {get{return rows.Count;}}
    public void Add(Row row,double? y){rows.Add(row);top.Add(y);}
    public int Length {get{return Math.Min(Limit,rows.Count);}}
    public bool Strong {get{return Length>=4&&rows.Take(Length).Where(r=>!r.Media&&!Row.IsTime(r.Text))
        .Select(r=>r.Key).Distinct().Skip(1).Any();}}
    IEnumerable<int> Positions(TailSample anchor){
        int n=anchor.Length;
        for(int i=0;i+n<=Count;i++){
            int j=0;
            while(j<n&&rows[i+j].Key==anchor.rows[j].Key)j++;
            if(j==n)yield return i;
        }
    }
    public int Occurrences(TailSample anchor){return Positions(anchor).Take(2).Count();}
    public int? TextOccurrences(TailSample anchor){
        var a=new TailSample();var b=new TailSample();
        foreach(var row in anchor.rows.Take(anchor.Length))if(!Row.IsTime(row.Text))a.Add(row,null);
        if(!a.Strong)return null;
        foreach(var row in rows)if(!Row.IsTime(row.Text))b.Add(row,null);
        return b.Occurrences(a);
    }
    public int Offset(TailSample anchor){return Positions(anchor).Single();}
    public double? Shift(TailSample anchor){
        int start=Positions(anchor).Single();
        for(int i=0;i<anchor.Length;i++)
            if(top[start+i].HasValue&&anchor.top[i].HasValue)
                return Math.Round(top[start+i].Value-anchor.top[i].Value,1);
        return null;
    }
}
