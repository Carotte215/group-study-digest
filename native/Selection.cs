using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

internal sealed class Selection {
    public bool Collect,Check,Qq,All,Continue,Trial;
    public string[] Parallel;
    public string Id,Binding,Request;
    public static Selection Parse(string[] args){
        var s=new Selection();
        var seen=new HashSet<string>();
        foreach(string arg in args){
            if(!seen.Add(arg.Split('=')[0]))return null;
            if(arg=="--collect")s.Collect=true;
            else if(arg=="--resume")s.Continue=true;
            else if(arg=="--check-24h")s.Check=true;
            else if(arg=="--trial")s.Trial=true;
            else if(Regex.IsMatch(arg,@"\A--parallel=[a-z][a-z0-9_-]{1,25}:[a-f0-9]{64}(,[a-z][a-z0-9_-]{1,25}:[a-f0-9]{64}){1,2}\z"))
                s.Parallel=arg.Substring("--parallel=".Length).Split(',');
            else if(arg=="--all")s.All=true;
            else if(arg=="--qq-ocr")s.Qq=true;
            else if(Regex.IsMatch(arg,@"\A--source=[a-z][a-z0-9_-]{1,25}\z"))s.Id=arg.Substring(9);
            else if(Regex.IsMatch(arg,@"\A--binding=[a-f0-9]{64}\z"))s.Binding=arg.Substring(10);
            else if(Regex.IsMatch(arg,@"\A--request=[a-f0-9]{32}\z"))s.Request=arg.Substring(10);
            else if(arg!="--probe")return null;
        }
        if((s.Collect?1:0)+(s.Check?1:0)+(seen.Contains("--probe")?1:0)>1)return null;
        if(s.Parallel!=null){
            if(s.Id!=null||s.Binding!=null||s.Request==null||s.Qq||s.All)return null;
            if(s.Trial? (s.Continue||s.Collect||s.Check||seen.Contains("--probe")) :
               (!s.Collect&&!s.Check||s.Continue&&!s.Collect))return null;
            if(s.Parallel.Select(x=>x.Split(':')[0]).Distinct().Count()!=s.Parallel.Length)return null;
            return s;
        }
        if(s.Trial)return null;
        if(s.Id==null&&(s.Check||s.Binding!=null||s.Request!=null))return null;
        if(s.Id!=null&&(s.All||s.Qq))return null;
        if(s.Continue&&(!s.Collect||s.Request==null))return null;
        if(s.Request!=null&&s.Binding==null)return null;
        return s;
    }
    public static string Hash(Source s){
        using(var hash=SHA256.Create()){
            string text=s.id+"\n"+s.platform+"\n"+s.group+"\n"+s.mode+"\n"+(s.pair?"1":"0");
            return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","").ToLowerInvariant();
        }
    }
    public List<Source> Pick(List<Source> sources){
        var selected=sources.Where(s=>Qq?(s.platform=="qq"&&s.mode=="both"):
            (s.platform=="wechat"&&(s.mode=="both"||(!Collect&&s.mode=="window"))));
        if(Parallel!=null){
            var list=new List<Source>();
            foreach(var key in Parallel){
                var match=selected.SingleOrDefault(s=>s.id+":"+Hash(s)==key);
                if(match==null)return new List<Source>();
                list.Add(match);
            }
            return list;
        }
        if(Id!=null)selected=selected.Where(s=>s.id==Id&&(Binding==null||Hash(s)==Binding));
        var matches=selected.ToList();
        if(Id!=null&&matches.Count!=1)return new List<Source>();
        return !Collect&&!All?matches.Take(1).ToList():matches;
    }
}
