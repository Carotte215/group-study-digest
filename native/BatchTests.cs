using System;
using System.Collections.Generic;
using System.Linq;

internal static class BatchTests {
    public static int Run(){
        Func<string,Selection> parse=line=>Selection.Parse(line.Split(' '));
        foreach(string bad in new[]{"--check-24h","--check-24h --all --source=g1","--source=g1 --source=g2",
            "--check-24h --collect --source=g1","--qq-ocr --source=g1","--source=..","--request="+new string('0',32)})
            if(parse(bad)!=null)return 20;
        var src=new List<Source>{
            new Source{id="g1",platform="wechat",group="Example 1",mode="both"},
            new Source{id="g2",platform="wechat",group="Example 2",mode="window"},
            new Source{id="g3",platform="qq",group="Example 3",mode="both"}
        };
        var opt=parse("--check-24h --source=g2 --binding="+Selection.Hash(src[1])+" --request="+new string('a',32));
        if(!opt.Check||opt.Collect||opt.Pick(src).Single()!=src[1])return 21;
        src[1].group="Changed";
        if(opt.Pick(src).Count!=0||parse("--collect --source=g2").Pick(src).Count!=0||
            parse("--check-24h --source=g3").Pick(src).Count!=0||parse("--check-24h --source=unlisted").Pick(src).Count!=0)return 22;
        if(parse("--collect --source=g1").Pick(src).Single()!=src[0]||parse("--collect").Pick(src).Count!=1)return 23;

        // Synthetic growing windows. Validate ordering and count actual cursor yields.
        var values=Enumerable.Range(0,219).Select(i=>new Row("item-"+i)).ToList();
        var p=new Pages();int reads=0,full=0;
        foreach(int n in new[]{32,63,95,126,157,188,219}){
            var current=values.Skip(values.Count-n).ToList();
            full+=n;
            if(p.Rows.Count==0){p.Add(current);reads+=n;continue;}
            if(!Increment.Eligible(p.Rows))return 24;
            var part=Increment.Read(current.Select(r=>{reads++;return r;}),p.Rows);
            if(part==null||p.Add(part)!="older"||p.Overlap!=Increment.Anchor||!Increment.Verified(current,p.Rows))return 25;
        }
        if(full!=880||reads!=267||p.Rows.Count!=219||p.Growth!=187)return 26;
        var stable=Increment.Read(values,p.Rows);
        if(stable.Count!=8||p.Add(stable)!="stable")return 27;
        var mutation=values.ToList();mutation[85]=new Row("changed");
        if(Increment.Verified(mutation,p.Rows)||!Increment.Verified(values.Concat(new[]{new Row("extra")}).ToList(),p.Rows))return 28;
        if(Increment.Eligible(values.Take(6).ToList())||Increment.Eligible(values.Concat(values).ToList())||
            Increment.Eligible(Enumerable.Repeat(new Row("[图片]"),16).ToList()))return 29;
        if(Increment.Read(values.Skip(1),p.Rows)!=null||Increment.Read(values.Take(6).Concat(values),p.Rows)!=null)return 30;
        var now=new DateTime(2026,4,5,17,0,0);
        var check=new Pages();
        var original=values.Take(18).ToList();
        original.Insert(2,new Row("14:42"));
        check.Add(original);
        var added=new List<Row>{new Row("昨天 15:00"),new Row("prior"),new Row("14:11")};
        var complete=added.Concat(original).ToList();
        if(Increment.Reconcile(complete,check,now)!="aligned"||check.Growth!=3||!check.Reached(now))return 31;
        if(Increment.Reconcile(complete,check,now)!="exact")return 32;
        var lost=complete.ToList();lost.RemoveAt(7);
        var edited=complete.ToList();edited[9]=new Row("edited");
        var shifted=complete.ToList();shifted[5]=new Row("14:44");
        if(Increment.Reconcile(lost,check,now)!="shorter_list"||
           Increment.Reconcile(edited,check,now)!="different_sequence"||
           Increment.Reconcile(shifted,check,now)!="changed_time"||
           Increment.Reconcile(shifted.Concat(complete).ToList(),check,now)!="duplicate_sequence"||
           !Increment.Verified(complete,check.Rows)||check.Growth!=3)return 33;
        var extraMarker=complete.ToList();extraMarker.Insert(12,new Row("14:42"));
        if(Increment.Reconcile(extraMarker,check,now)!="aligned"||check.Growth!=4)return 34;
        if(Increment.Reconcile(values.Skip(180).ToList(),p,now)!="shorter_list"||p.Rows.Count!=219)return 35;
        var pending=values.Take(59).ToList();
        var refresh=pending.ToList();refresh[0]=new Row("16:02");
        if(!Increment.ResolvedClock(refresh,pending,now))return 36;
        refresh[13]=new Row("different");
        if(Increment.ResolvedClock(refresh,pending,now))return 37;
        refresh[13]=pending[13];refresh[0]=new Row("19:00");
        if(Increment.ResolvedClock(refresh,pending,now))return 38;
        refresh[0]=new Row("16:02");pending[0]=new Row("[图片]");
        if(Increment.ResolvedClock(refresh,pending,now))return 39;
        pending[0]=new Row("15:51");
        if(Increment.ResolvedClock(refresh,pending,now))return 40;
        var saved=new Pages();saved.Add(pending);
        var next=new Pages();next.Add(pending);next.Rows[2]=new Row("edited");
        if(Increment.Verified(next.Rows,saved.Rows)||!Increment.Verified(pending,saved.Rows))return 41;
        if(!Increment.CanUseSnapshot("error_ElementNotAvailableException")||
           !Increment.CanUseSnapshot("verification_failed")||
           new[]{"in_use","focus_changed","unavailable","midnight","time_conflict","not_open"}.Any(Increment.CanUseSnapshot))return 42;
        var stableBatch=new Pages();
        stableBatch.Add(new List<Row>{new Row("12:30"),new Row("known"),new Row("12:45"),new Row("checked")});
        int u,m;bool ordered;
        if(stableBatch.Export(now,out u,out m,out ordered).Count!=2||!ordered||u!=0||m!=0)return 43;
        // Simulate two focus changes and a lock. A brief background interval
        // must not allow progress, and STOP interrupts even while locked.
        long tick=0;
        if(!Resume.Wait(()=>tick<1000||(tick>=3250&&tick<4500),()=>false,()=>tick,()=>tick+=250)||tick!=7500)return 44;
        tick=0;
        if(Resume.Wait(()=>true,()=>tick>=500,()=>tick,()=>tick+=250)||tick!=500)return 45;
        var midnight=new DateTime(2026,12,31,23,59,30);
        var later=midnight.AddMinutes(5);
        var same=Resume.Normalize(new Row("昨天 23:55"),later);
        if(same.Key!=Resume.Normalize(new Row("23:55"),midnight).Key||
           Resume.Normalize(new Row("前天 23:50"),later).Time(midnight)!=midnight.Date.AddMinutes(-10))return 46;
        var before=new Pages();
        before.Add(new[]{same}.Concat(values.Take(12)).ToList());
        var live=new[]{Resume.Normalize(new Row("前天 23:50"),later),new Row("too old")}
            .Concat(before.Rows).Concat(new[]{Resume.Normalize(new Row("00:02"),later),new Row("too new")}).ToList();
        if(Resume.Align(before.Rows.Concat(before.Rows).ToList(),before,midnight))return 47;
        if(!Resume.Align(live,before,midnight)||!before.Reached(midnight)||
           before.Export(midnight,out u,out m,out ordered).Count!=12||!ordered)return 48;
        if(Resume.Align(live.Skip(4).ToList(),before,midnight))return 49;
        string file=System.IO.Path.GetTempFileName();
        try{
            // Use a fixed historical cutoff for the disk round-trip.
            var stored=new Pages();
            stored.Add(new[]{new Row("2020-04-05 11:10")}.Concat(values.Take(10)).ToList());
            var end=new DateTime(2020,4,5,11,15,0);
            Journal.Write(file,src[0],stored,end);
            DateTime cutoff;
            var reload=Journal.Load(file,src[0],out cutoff);
            if(cutoff!=end||!Resume.Align(stored.Rows,reload,cutoff))return 50;
            try{Journal.Load(file,src[1],out cutoff);return 51;}catch(InvalidOperationException){}
        }finally{System.IO.File.Delete(file);}
        if(parse("--resume")!=null||parse("--collect --resume --source=g1")!=null)return 52;
        // Unchanged scrolls can stop after a unique, informative head.
        int visited=0;
        var unchanged=Increment.Read(values.Select(x=>{visited++;return x;}),values,true);
        if(visited!=3||!Object.ReferenceEquals(unchanged,values))return 53;
        var probe=new Pages();probe.Add(values);
        if(probe.Add(Increment.Read(values,probe.Rows,true))!="stable"||probe.Growth!=0)return 54;
        var weak=values.Take(3).Concat(values).ToList();
        if(Increment.Read(weak,weak,true).Count!=Increment.Anchor)return 55;
        var prepended=added.Concat(values).ToList();
        var moved=Increment.Read(prepended,values,true);
        if(moved.Count!=added.Count+Increment.Anchor||probe.Add(moved)!="older"||
           !Increment.Verified(prepended,probe.Rows))return 56;
        if(Increment.Read(values.Take(3),values,false)!=null)return 57;
        var mediaHead=Enumerable.Repeat(new Row("[图片]"),3).Concat(values).ToList();
        if(Increment.Read(mediaHead,mediaHead,true).Count!=Increment.Anchor)return 58;
        // A coincidentally repeated three-row prefix delays the change at most
        // until the forced long probe. No rows may be committed on that prefix.
        var repeated=values.Take(3).Concat(prepended).ToList();
        if(!Object.ReferenceEquals(Increment.Read(repeated,values,true),values)||
           !Increment.Read(repeated,values,false).SequenceEqual(values.Take(3).Concat(moved)))return 59;
        return 0;
    }
}
