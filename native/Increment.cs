using System;
using System.Collections.Generic;
using System.Linq;

// A prefix is a page fragment, never a replacement for the previously verified tail.
// Only the full read uses UIA FindAll. The cursor can stop at the first unique anchor.
internal static class Increment {
    public const int Anchor=8;
    public const int Limit=96;
    public static bool CanUseSnapshot(string status){
        return status=="verification_failed"||status=="error_ElementNotAvailableException"||
            status=="error_COMException"||status=="window_timeout";
    }

    public static bool Eligible(List<Row> old){
        if(old.Count<Anchor || !old.Take(Anchor).Where(r=>!r.Media&&!Row.IsTime(r.Text))
            .Select(r=>r.Key).Distinct().Skip(1).Any())return false;
        for(int i=1;i+6<=old.Count;i++){
            if(Same(old,i,old,6))return false;
        }
        return true;
    }
    static bool Same(List<Row> page,int pos,List<Row> old,int n){
        for(int j=0;j<n;j++)if(page[pos+j].Key!=old[j].Key)return false;
        return true;
    }
    // The short prefix may defer a read, never append, replace or verify any row.
    // The caller must periodically request the regular eight-item anchor as well.
    public static List<Row> Read(IEnumerable<Row> incoming,List<Row> old,bool detectStable=false){
        var prefix=new List<Row>();
        foreach(var row in incoming){
            prefix.Add(row);
            if(detectStable&&prefix.Count==3&&old.Count>=110&&Same(prefix,0,old,3)&&
               prefix.Where(r=>!r.Media&&!Row.IsTime(r.Text)).Select(r=>r.Key).Distinct().Skip(1).Any()){
                bool unique=true;
                for(int i=1;i+3<=old.Count;i++)if(Same(old,i,old,3)){unique=false;break;}
                if(unique)return old;
            }
            int pos=prefix.Count-Anchor;
            if(pos>=0 && Same(prefix,pos,old,Anchor)){
                // An ambiguous anchor requires the original full-page merge.
                for(int i=0;i<pos;i++)if(i+6<=prefix.Count&&Same(prefix,i,old,6))return null;
                return prefix;
            }
            if(prefix.Count>=Limit)break;
        }
        return null;
    }

    // Revalidate before reporting a successful crossing. A live tail can grow.
    public static bool Verified(List<Row> current,List<Row> old){
        return old.Count>0&&current.Count>=old.Count&&Same(current,0,old,old.Count);
    }

    // A newly loaded first row may resolve to a time separator. It had no
    // preceding clock. Never replace a dated message, media or a middle row.
    public static bool ResolvedClock(List<Row> current,List<Row> old,DateTime now){
        if(old.Count<Anchor+1||current.Count!=old.Count||Row.IsTime(old[0].Text)||old[0].Media||
            !current[0].Time(now).HasValue||Times(current,now)==null)return false;
        if(!old.Skip(1).Where(r=>!Row.IsTime(r.Text)&&!r.Media).Select(r=>r.Key).Distinct().Skip(1).Any())return false;
        for(int i=1;i<old.Count;i++)if(current[i].Key!=old[i].Key)return false;
        return true;
    }

    // Test the entire sequence, not just a repeated short anchor. Return a unique
    // position, -1 for no match, -2 for ambiguity. Don't mutate the historic page.
    static int Unique(List<Row> current,List<Row> old){
        int start=-1;
        if(old.Count==0)return -1;
        for(int i=0;i+old.Count<=current.Count;i++){
            if(!Same(current,i,old,old.Count))continue;
            if(start>=0)return -2;
            start=i;
        }
        return start;
    }
    static List<DateTime?> Times(List<Row> input,DateTime now){
        var times=new List<DateTime?>();
        DateTime? mark=null;
        foreach(var row in input){
            if(!Row.IsTime(row.Text)){times.Add(mark);continue;}
            var next=row.Time(now);
            if(!next.HasValue||(mark.HasValue&&next.Value<mark.Value))return null;
            mark=next;
        }
        return times;
    }
    // Allow new date separators only when every previously dated row retains
    // its original minute. All text and media must match exactly, once, in order.
    public static string Reconcile(List<Row> current,Pages p,DateTime now,bool resuming=false){
        var old=p.Rows;
        if(!resuming&&Verified(current,old))return "exact";
        var messages=old.Where(r=>!Row.IsTime(r.Text)).ToList();
        var positions=Enumerable.Range(0,current.Count).Where(i=>!Row.IsTime(current[i].Text)).ToList();
        if((messages.Count<Anchor&&(!resuming||old[0].Time(now)==null))||!messages.Where(r=>!r.Media).Select(r=>r.Key).Distinct().Skip(1).Any())return "weak_anchor";
        int offset=Unique(positions.Select(i=>current[i]).ToList(),messages);
        if(offset==-2)return "duplicate_sequence";
        if(offset<0)return positions.Count<messages.Count?"shorter_list":"different_sequence";
        // Ignore the live tail that arrived during a pause, including new time labels.
        var oldTimes=Times(old,now);var freshTimes=Times(current.Take(positions[offset+messages.Count-1]+1).ToList(),now);
        if(oldTimes==null||freshTimes==null)return "invalid_time";
        for(int i=0;i<oldTimes.Count;i++)
            if(oldTimes[i].HasValue&&oldTimes[i]!=freshTimes[offset+i])return "changed_time";
        int last=positions[offset+messages.Count-1];
        if(last+1<old.Count)return "shorter_list";
        // The snapshot is the sole source. Do not copy a later live tail or
        // splice around removed rows, and do not drop a trailing time label.
        if(Row.IsTime(old[old.Count-1].Text))return "trailing_marker";
        int previous=old.Count;
        p.Rows=current.GetRange(0,last+1);
        p.Growth+=p.Rows.Count-previous;
        if(previous!=p.Rows.Count)p.Overlap=messages.Count;
        return "aligned";
    }
    public static object Difference(List<Row> current,List<Row> old){
        int head=0,tail=0,n=Math.Min(current.Count,old.Count);
        while(head<n&&current[head].Key==old[head].Key)head++;
        while(tail<n&&current[current.Count-tail-1].Key==old[old.Count-tail-1].Key)tail++;
        return new {previous=old.Count,current=current.Count,matchingHead=head,matchingTail=tail};
    }
}
