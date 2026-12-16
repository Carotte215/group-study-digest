using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

internal sealed class ChatBusy : Exception {}

internal static class Resume {
    public static DateTime Beijing {get{return DateTime.UtcNow.AddHours(8);}}
    public static bool Wait(Func<bool> blocked,Func<bool> stop,Func<long> clock,Action sleep){
        long since=-1;
        while(!stop()){
            if(blocked())since=-1;
            else if(since<0)since=clock();
            else if(clock()-since>=3000)return !stop();
            sleep();
        }
        return false;
    }
    // Resolve relative labels at read time. The requested upper bound never moves.
    public static Row Normalize(Row row,DateTime observed){
        var time=row.Time(observed);
        return time.HasValue?new Row(time.Value.ToString("yyyy-MM-dd HH:mm"),row.Sender):row;
    }
    public static bool Align(List<Row> current,Pages old,DateTime through){
        if(old.Rows.Count==0)return false;
        var result=Increment.Reconcile(current,old,through,true);
        return result=="exact"||result=="aligned";
    }
}

// Only dated text and media placeholders inside the requested interval.
// Isolated from inbox: incomplete files never enter ordinary daily reports.
internal sealed class Journal {
    public string binding {get;set;}
    public long through {get;set;}
    public string[] labels {get;set;}
    static JavaScriptSerializer json {get{return new JavaScriptSerializer{MaxJsonLength=32000000};}}
    public static string PathFor(string data,Source s){
        string dir=Path.Combine(data,"checkpoints");
        Directory.CreateDirectory(dir);
        if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException();
        return Path.Combine(dir,s.id+".json");
    }
    public static void Write(string path,Source source,Pages page,DateTime now){
        if(path==null)return;
        var values=new List<string>();DateTime? last=null;
        foreach(var r in page.Rows){
            if(Row.IsTime(r.Text)){
                var t=r.Time(now);
                if(!t.HasValue||t<last)return;
                last=t;
            }
            if(last.HasValue&&last>=now.AddHours(-24))values.Add(r.Text);
        }
        if(values.Count<2||!values.Where(x=>!Row.IsTime(x)&&!new Row(x).Media).Distinct().Skip(1).Any())return;
        var doc=new Journal{binding=Selection.Hash(source),through=now.Ticks,labels=values.ToArray()};
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        File.WriteAllText(tmp,json.Serialize(doc));
        if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
    }
    public static Pages Load(string path,Source s,out DateTime through){
        if(!File.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("no_checkpoint");
        var doc=json.Deserialize<Journal>(File.ReadAllText(path));
        if(doc==null||doc.binding!=Selection.Hash(s)||doc.labels==null||doc.labels.Length<2)
            throw new InvalidOperationException("invalid_checkpoint");
        through=new DateTime(doc.through);
        if(through>Resume.Beijing||!Row.IsTime(doc.labels[0]))throw new InvalidOperationException("invalid_checkpoint");
        var p=new Pages();p.Add(doc.labels.Select(x=>new Row(x)).ToList());return p;
    }
}
