using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

internal sealed class Row {
    public string Text,Sender;
    public Row(string text,string sender=""){Text=text.Trim();Sender=sender;}
    static readonly Regex Clock = new Regex(@"^(?:(?<day>昨天|今天|前天|星期[一二三四五六日]|(?:\d{4}[年./-])?\d{1,2}[月./-]\d{1,2}日?)\s+)?(?<h>[01]?\d|2[0-3])[:：](?<m>[0-5]\d)$");
    public static bool IsTime(string text){return Clock.IsMatch(text.Trim());}
    public bool Media{get{return Regex.IsMatch(Text,@"^\[(图片|表情|动画表情|语音|视频|文件|聊天记录|小程序|名片|红包|转账|位置|链接).*?\]$");}}
    public string Key{get{return Sender+"\u001f"+Text;}}
    public DateTime? Time(DateTime now){
        var m=Clock.Match(Text);if(!m.Success)return null;
        var dt=now.Date;
        string s=m.Groups["day"].Value;
        if(s=="昨天")dt=dt.AddDays(-1);
        else if(s=="前天")dt=dt.AddDays(-2);
        else if(s.StartsWith("星期")){
            int offset=((int)dt.DayOfWeek-"日一二三四五六".IndexOf(s[2])+7)%7;
            if(offset==0)return null;
            dt=dt.AddDays(-offset);
        }else if(s!=""&&s!="今天"){
            s=s.Replace("年","-").Replace("月","-").Replace("日","").Replace(".","-").Replace("/","-");
            bool hasYear=s.Length>=8;
            if(!hasYear)s=dt.Year+"-"+s;
            if(!DateTime.TryParseExact(s,"yyyy-M-d",CultureInfo.InvariantCulture,DateTimeStyles.None,out dt))return null;
            if(!hasYear&&dt>now.Date)dt=dt.AddYears(-1);
        }
        dt=dt.AddHours(int.Parse(m.Groups["h"].Value)).AddMinutes(int.Parse(m.Groups["m"].Value));
        return dt>now?null:(DateTime?)dt;
    }
}
internal sealed class Pages {
    public int MessageCount {get{return Rows.Count(row=>!Row.IsTime(row.Text));}}
    public List<Row> Rows=new List<Row>();
    public int Overlap=0;
    public int Growth=0;
    public string Add(List<Row> page){
        if(Object.ReferenceEquals(page,Rows)&&Rows.Count>0)return "stable";
        if(page.Count==0)return "empty";
        if(Rows.Count==0){Rows.AddRange(page);return "first";}
        if(page.Select(r=>r.Key).SequenceEqual(Rows.Select(r=>r.Key)))return "stable";
        // Page anchors must be exact, ordered, unique and include distinct content.
        // A live list may retain some newer rows or grow at both ends.
        int best=0,pos=-1;
        for(int i=0;i<page.Count;i++){
            int n=0;
            while(i+n<page.Count&&n<Rows.Count&&page[i+n].Key==Rows[n].Key)n++;
            if(n>best){best=n;pos=i;}
        }
        if(best<2||!Rows.Take(best).Where(r=>!r.Media&&!Row.IsTime(r.Text)).Select(r=>r.Key).Distinct().Skip(1).Any())return "gap";
        int check=Math.Min(best,6);
        if(Count(page,Rows,check)!=1||Count(Rows,Rows,check)!=1)return "ambiguous_overlap";
        if(pos+best<page.Count&&best<Rows.Count)return "diverged";
        if(pos==0)return "stable";
        Rows.InsertRange(0,page.Take(pos));
        Growth+=pos;Overlap=best;
        return "older";
    }
    static int Count(List<Row> data,List<Row> target,int n){
        int count=0;for(int i=0;i+n<=data.Count;i++){
            int j=0;while(j<n&&data[i+j].Key==target[j].Key)j++;if(j==n)count++;
        }return count;
    }
    public bool Reached(DateTime now){
        var cutoff=now.AddHours(-24);
        return Rows.Any(r=>r.Time(now)<cutoff);
    }
    public List<object> Export(DateTime now,out int undated,out int media,out bool ordered){
        var items=new List<object>();undated=0;media=0;ordered=true;
        DateTime? clock=null,prev=null;
        foreach(var row in Rows){
            if(Row.IsTime(row.Text)){
                clock=row.Time(now);
                if(clock.HasValue&&prev.HasValue&&clock.Value<prev.Value)ordered=false;
                if(clock.HasValue)prev=clock;
                continue;
            }
            if(row.Media){media++;continue;}
            if(!clock.HasValue){undated++;continue;}
            if(clock.Value<now.AddHours(-24))continue;
            items.Add(new {date=clock.Value.ToString("yyyy-MM-dd"),time=clock.Value.ToString("HH:mm"),sender=Alias(row.Sender),text=row.Text,inferred=true});
        }
        if(!ordered)items.Clear();
        return items;
    }
    static string Alias(string sender){
        if(String.IsNullOrEmpty(sender))return "";
        using(var h=System.Security.Cryptography.SHA256.Create())
            return "p-"+BitConverter.ToString(h.ComputeHash(System.Text.Encoding.UTF8.GetBytes(sender)),0,8).Replace("-","");
    }
}
