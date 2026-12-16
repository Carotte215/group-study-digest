using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;

internal sealed class Source {
    public string id {get;set;}
    public string platform {get;set;}
    public string group {get;set;}
    public string mode {get;set;}
    public bool pair {get;set;}
}
internal sealed class Config {public List<Source> sources {get;set;}}
internal sealed class Target {
    public IntPtr handle;
    public uint pid;
    public Source src;
    public string kind;
    public AutomationElement list;
    public ScrollPattern pattern;
    public bool useWheel;
    public string method="none";
    public int itemMoves=0, wheelUnits=0;
    public int visibleRows=0;
    public bool viewportMoved=false, itemAvailable=false;
    public bool requestedMore=false;
    public bool RequestMore(){
        if(kind!="chat")return false;
        var button=Find(list,ControlType.Button,"查看更多消息");
        if(button==null)return false;
        object action;
        if(!button.TryGetCurrentPattern(InvokePattern.Pattern,out action))return false;
        Guard();method="history_button";requestedMore=true;
        ((InvokePattern)action).Invoke();
        Thread.Sleep(480);
        if(GetForegroundWindow()==handle){FocusChanged=true;lost=true;throw new InvalidOperationException("focus_changed");}
        Guard();return true;
    }
    public double? firstPosition;
    public bool TryLargeWheel;
    AutomationElement topItem;
    bool useItem;
    public int up=0;
    public bool touched=false;
    public bool lost=false;
    public static bool FocusChanged;
    public static string CancelFile;
    public static bool Stopping {get{return System.IO.File.Exists(CancelFile);}}
    public static bool SafeDesktop(){
        IntPtr h=OpenInputDesktop(0,false,0x100);
        if(h==IntPtr.Zero)return false;
        CloseDesktop(h);
        return GetForegroundWindow()!=IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]internal struct Rect {public int left,top,right,bottom;}
    delegate bool EnumCB(IntPtr w, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumCB cb,IntPtr p);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr w,StringBuilder text,int size);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr w,out uint pid);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
    [DllImport("user32.dll")]static extern bool CloseDesktop(IntPtr handle);
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr w,out Rect rect);
    [DllImport("user32.dll")]internal static extern bool GetClientRect(IntPtr w,out Rect rect);
    [DllImport("user32.dll")]static extern IntPtr SendMessageTimeout(IntPtr w,uint msg,IntPtr wp,IntPtr lp,uint flags,uint timeout,out IntPtr result);
    [DllImport("user32.dll")]internal static extern bool SetProcessDPIAware();
    static string Title(IntPtr w) { var b=new StringBuilder(512); GetWindowText(w,b,512);return b.ToString(); }
    static bool RightApp(uint pid,Source s){
        try{
            using(var p=Process.GetProcessById((int)pid)){
                string name=p.ProcessName.ToLowerInvariant();
                return s.platform=="wechat"?(name=="wechat"||name=="weixin"):s.platform=="qq"&&name=="qq";
            }
        }catch{return false;}
    }
    public void Guard(){
        uint now;GetWindowThreadProcessId(handle,out now);
        if(Stopping||lost||FocusChanged||!SafeDesktop()||pid!=now||Title(handle)!=src.group||IsIconic(handle)||!IsWindowVisible(handle)||!RightApp(pid,src)){
            lost=true;throw new InvalidOperationException("unavailable");
        }
        uint front;GetWindowThreadProcessId(GetForegroundWindow(),out front);
        if(front==pid){lost=true;throw new InvalidOperationException("in_use");}
    }
    static AutomationElement Find(AutomationElement root,ControlType type,string name){
        return root.FindFirst(TreeScope.Descendants,new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,type),new PropertyCondition(AutomationElement.NameProperty,name)));
    }
    public static Target Select(Source s,out string status){
        status="not_open";var handles=new List<IntPtr>();
        EnumWindows(delegate(IntPtr w,IntPtr p){
            if(IsWindowVisible(w)&&Title(w)==s.group){
                uint pid;GetWindowThreadProcessId(w,out pid);if(RightApp(pid,s))handles.Add(w);
            }return true;
        },IntPtr.Zero);
        if(handles.Count==0)return null;
        if(handles.Count>1&&!(s.platform=="wechat"&&s.pair&&handles.Count==2)){status="ambiguous";return null;}
        var choices=new List<Target>();
        foreach(var w in handles){
            var t=new Target{handle=w,src=s};GetWindowThreadProcessId(w,out t.pid);
            if(IsIconic(w)){status="minimized";return null;}
            t.Guard();
            if(s.platform=="qq"){t.kind="qq";choices.Add(t);continue;}
            var root=AutomationElement.FromHandle(w);
            var list=Find(root,ControlType.List,"消息");
            if(list==null){status="history_only";continue;}
            t.list=list;t.kind="chat";t.Guard();t.GetPattern();choices.Add(t);
        }
        if(choices.Count!=1){if(choices.Count>1)status="ambiguous";return null;}
        status="ready";return choices[0];
    }
    void GetPattern(){
        pattern=null;
        try{object p;if(list.TryGetCurrentPattern(ScrollPattern.Pattern,out p)&&((ScrollPattern)p).Current.VerticallyScrollable)pattern=(ScrollPattern)p;}catch(InvalidOperationException){}
    }
    public List<Row> Read(){
        Guard();
        if(kind=="qq")return QqOcr.Read(this);
        var x=new List<Row>();
        var cache=new CacheRequest();
        cache.AutomationElementMode=AutomationElementMode.Full;
        cache.TreeScope=TreeScope.Element;
        cache.Add(AutomationElement.NameProperty);
        cache.Add(AutomationElement.BoundingRectangleProperty);
        cache.Add(AutomationElement.IsOffscreenProperty);
        cache.Add(AutomationElement.IsScrollItemPatternAvailableProperty);
        var filter=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem);
        using(cache.Activate()){
            var elements=list.FindAll(TreeScope.Children,filter);
            if(elements.Count==0)elements=list.FindAll(TreeScope.Descendants,filter);
            int visible=0;
            double? y=null;
            topItem=null;
            foreach(AutomationElement el in elements){
                string label=el.Cached.Name;
                if(String.IsNullOrWhiteSpace(label)||label=="以下为新消息")continue;
                if(!el.Cached.IsOffscreen)visible++;
                if(!y.HasValue&&!el.Cached.BoundingRectangle.IsEmpty)y=el.Cached.BoundingRectangle.Top;
                if(topItem==null&&((bool)el.GetCachedPropertyValue(AutomationElement.IsScrollItemPatternAvailableProperty))){
                    topItem=el;itemAvailable=true;
                }
                x.Add(new Row(label));
            }
            visibleRows=visible;
            if(firstPosition.HasValue&&y.HasValue&&Math.Abs(firstPosition.Value-y.Value)>2)viewportMoved=true;
            if(y.HasValue)firstPosition=y;
        }
        Guard();return x;
    }
    public bool AtEnd(){
        if(pattern==null)return true;
        return pattern.Current.VerticalScrollPercent>=99.5;
    }
    // A relative request to one verified HWND. No system input, activation or cursor movement.
    public void Step(bool older){
        Guard();
        IntPtr before=GetForegroundWindow();
        if(older&&topItem!=null&&itemMoves==0&&up>=2&&!viewportMoved){
            object move;
            if(topItem.TryGetCurrentPattern(ScrollItemPattern.Pattern,out move)){
                method="ScrollIntoView";itemMoves++;
                Guard();((ScrollItemPattern)move).ScrollIntoView();useItem=true;
            }else itemMoves++;
        }else if(!useWheel&&pattern!=null){
            method="ScrollPattern";
            pattern.Scroll(ScrollAmount.NoAmount,older?ScrollAmount.SmallDecrement:ScrollAmount.SmallIncrement);
        }else{
            Rect r;if(!GetWindowRect(handle,out r))throw new InvalidOperationException("no_bounds");
            int x=(r.left+r.right)/2, y=(r.top+r.bottom)/2;
            if(list!=null){
                var area=list.Current.BoundingRectangle;
                if(area.IsEmpty||area.Width<20||area.Height<20)throw new InvalidOperationException("no_bounds");
                x=(int)(area.Left+area.Width*.5);y=(int)(area.Top+area.Height*.48);
            }
            if(x<=r.left||x>=r.right||y<=r.top||y>=r.bottom||x<short.MinValue||x>short.MaxValue||y<short.MinValue||y>short.MaxValue)throw new InvalidOperationException("no_bounds");
            int units=older?(TryLargeWheel?5:1):Math.Max(1,Math.Min(wheelUnits,5));
            method=units==1?"window_wheel":"window_wheel_batch";
            IntPtr result;
            Guard();
            if(SendMessageTimeout(handle,0x020A,new IntPtr(((older?120:-120)*units)<<16),new IntPtr((x&0xffff)|(y<<16)),0x23,600,out result)==IntPtr.Zero)
                throw new InvalidOperationException("window_timeout");
            wheelUnits+=older?units:-units;
        }
        touched=true;up+=older?1:-1;
        Thread.Sleep(140);
        if(GetForegroundWindow()!=before&&GetForegroundWindow()==handle){FocusChanged=true;lost=true;throw new InvalidOperationException("focus_changed");}
        Guard();
    }
    public string Restore(){
        if(!touched)return "untouched";
        if(lost||Stopping||FocusChanged)return "interrupted";
        try{
            Guard();
            if(pattern!=null&&!useWheel){pattern.SetScrollPercent(ScrollPattern.NoScroll,100);Thread.Sleep(180);Guard();return AtEnd()?"at_bottom":"unconfirmed";}
            if(useItem){
                var children=list.FindAll(TreeScope.Children,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem));
                if(children.Count>0){
                    object toEnd;
                    if(children[children.Count-1].TryGetCurrentPattern(ScrollItemPattern.Pattern,out toEnd)){
                        Guard();((ScrollItemPattern)toEnd).ScrollIntoView();Thread.Sleep(140);Guard();
                    }
                }
            }
            int count=0;
            while(wheelUnits>0&&count++<1000)Step(false);
            return "reversed_steps";
        }catch{return "interrupted";}
    }
}
