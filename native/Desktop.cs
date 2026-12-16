using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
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
    public static volatile bool FocusChanged;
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
    [ThreadStatic] public static bool CanPause;
    public static bool Busy(){
        if(!SafeDesktop())return true;
        uint front;GetWindowThreadProcessId(GetForegroundWindow(),out front);
        return front==0||RightApp(front,new Source{platform="wechat"});
    }
    public void Guard(){
        if(CanPause&&!lost&&!FocusChanged&&!Stopping&&ParallelBatch.Busy())throw new ChatBusy();
        uint now;GetWindowThreadProcessId(handle,out now);
        if(Stopping||lost||FocusChanged||!SafeDesktop()||pid!=now||Title(handle)!=src.group||IsIconic(handle)||!IsWindowVisible(handle)||!RightApp(pid,src)){
            lost=true;throw new InvalidOperationException("unavailable");
        }
        uint front;GetWindowThreadProcessId(GetForegroundWindow(),out front);
        if(front==pid){if(CanPause)throw new ChatBusy();lost=true;throw new InvalidOperationException("in_use");}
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
    public int fullReads,fastReads,readRows,fallbacks;
    public long readMs,stepMs;
    public int cachedLists,cacheFallbacks,stableHeads;
    public long cacheMs;
    bool cacheUnavailable,needGeometry;
    int deferred;
    public bool needsVerification;
    public List<Row> lastComplete;
    public int unsettled;
    public int refreshes;
    // Reacquire only the already-selected chat's list, never a different window.
    void RefreshList(){
        Guard();
        Thread.Sleep(260);
        Guard();
        var root=AutomationElement.FromHandle(handle);
        var current=Find(root,ControlType.List,"消息");
        Guard();
        if(current==null)throw new ElementNotAvailableException();
        list=current;topItem=null;refreshes++;GetPattern();
    }
    public bool ConfirmHead(List<Row> rows){
        var sw=Stopwatch.StartNew();
        try{
            Guard();
            Thread.Sleep(320);
            var first=Head().Take(2).ToList();
            Guard();
            return rows.Count>=2&&first.Count==2&&first[0].Key==rows[0].Key&&first[1].Key==rows[1].Key;
        }finally{readMs+=sw.ElapsedMilliseconds;}
    }
    bool cursorDisabled;
    bool direct=true;
    static bool Keep(string label){return !String.IsNullOrWhiteSpace(label)&&label!="以下为新消息";}
    static CacheRequest RowCache(bool geometry){
        var c=new CacheRequest();
        c.TreeScope=TreeScope.Element;
        c.Add(AutomationElement.NameProperty);
        c.Add(AutomationElement.ControlTypeProperty);
        if(geometry)c.Add(AutomationElement.BoundingRectangleProperty);
        return c;
    }
    void Position(double? y){
        if(firstPosition.HasValue&&y.HasValue&&Math.Abs(firstPosition.Value-y.Value)>2)viewportMoved=true;
        if(y.HasValue)firstPosition=y;
    }
    DateTime observed;
    Row Label(string text){
        var row=new Row(text);
        return CanPause?Resume.Normalize(row,observed):row;
    }
    public TailSample SampleTail(int limit){
        Guard();
        observed=Resume.Beijing;
        var sample=new TailSample();
        var walker=TreeWalker.RawViewWalker;
        var cache=RowCache(true);
        var bounds=list.Current.BoundingRectangle;
        var el=walker.GetLastChild(list,cache);
        for(int i=0;el!=null&&i<limit+16&&sample.Count<limit;i++){
            Guard();
            if(el.Cached.ControlType==ControlType.ListItem&&Keep(el.Cached.Name)){
                var rect=el.Cached.BoundingRectangle;
                sample.Add(Label(el.Cached.Name),rect.IsEmpty||bounds.IsEmpty?null:(double?)(rect.Top-bounds.Top));
            }
            el=walker.GetPreviousSibling(el,cache);
        }
        Guard();
        if(observed.Date!=Resume.Beijing.Date)throw new InvalidOperationException("time_conflict");
        return sample;
    }
    IEnumerable<Row> Head(){
        var walker=TreeWalker.RawViewWalker;
        var cache=RowCache(false);
        var el=walker.GetFirstChild(list,RowCache(true));
        if(el!=null&&!el.Cached.BoundingRectangle.IsEmpty)Position(el.Cached.BoundingRectangle.Top);
        for(int i=0;el!=null&&i<Increment.Limit+12;i++){
            if(i%8==0)Guard();
            if(el.Cached.ControlType==ControlType.ListItem){
                string label=el.Cached.Name;
                if(Keep(label)){readRows++;yield return Label(label);}
            }
            el=walker.GetNextSibling(el,cache);
        }
    }
    public List<Row> Read(List<Row> old=null){
        observed=Resume.Beijing;
        var result=ReadStable(old);
        if(CanPause&&observed.Date!=Resume.Beijing.Date){
            // Never combine two relative-date conventions within one observation.
            observed=Resume.Beijing;
            result=ReadStable(null);
            if(observed.Date!=Resume.Beijing.Date)throw new InvalidOperationException("time_conflict");
        }
        return result;
    }
    List<Row> ReadStable(List<Row> old){
        try{return ReadOnce(old);}
        catch(ElementNotAvailableException){
            if(kind!="chat"||refreshes>=3)throw;
            RefreshList();
            return ReadOnce(old);
        }
    }
    List<Row> ReadOnce(List<Row> old){
        var sw=Stopwatch.StartNew();
        lastComplete=null;
        try{
            Guard();
            if(kind=="chat"&&direct&&!cursorDisabled&&old!=null&&Increment.Eligible(old)){
                List<Row> fragment=null;
                try{
                    fragment=Increment.Read(Head(),old,deferred<2);
                    if(Object.ReferenceEquals(fragment,old)){
                        Guard();
                        deferred++;stableHeads++;fastReads++;
                        return old;
                    }
                    deferred=0;
                    // WeChat can replace list items while loading another page.
                    // Allow the head to settle before falling back to a full scan.
                    if(fragment==null&&old.Count>=110){
                        Guard();Thread.Sleep(480);Guard();unsettled++;
                        fragment=Increment.Read(Head(),old);
                    }
                    if(fragment!=null&&fragment.Count>Increment.Anchor){
                        // Ignore the transient leading slot before committing a prepend.
                        Thread.Sleep(350);
                        var first=Head().Take(2).ToList();
                        if(first.Count!=2||first[0].Key!=fragment[0].Key||first[1].Key!=fragment[1].Key){
                            unsettled++;
                            fragment=Increment.Read(Head(),old);
                        }
                    }
                }
                catch(ElementNotAvailableException){throw;}
                catch(COMException){fragment=null;cursorDisabled=true;}
                catch(NotSupportedException){fragment=null;cursorDisabled=true;}
                catch(InvalidOperationException){if(lost||Stopping||FocusChanged)throw;fragment=null;cursorDisabled=true;}
                Guard();
                if(fragment!=null){
                    fastReads++;
                    if(fragment.Count>Increment.Anchor)needsVerification=true;
                    return fragment;
                }
                fallbacks++;
            }
            fullReads++;
            var rows=Full();
            readRows+=rows.Count;
            lastComplete=rows;
            return rows;
        }finally{readMs+=sw.ElapsedMilliseconds;}
    }
    List<Row> Full(){
        Guard();
        if(kind=="qq")return QqOcr.Read(this);
        // Fetch one subtree, not a live automation element and its geometry
        // for each row. Only keep immediate ListItems, in provider order.
        if(direct&&!cacheUnavailable){
            var watch=Stopwatch.StartNew();
            try{
                var snapshot=CachedList();
                Guard();
                if(snapshot.Count!=0){
                    cachedLists++;
                    if(fullReads==1){needGeometry=true;visibleRows=-1;}
                    return snapshot;
                }
            }catch(ElementNotAvailableException){throw;}
            catch(NotSupportedException){}
            catch(COMException){}
            catch(ArgumentException){}
            catch(InvalidOperationException){if(lost||Stopping||FocusChanged)throw;}
            finally{cacheMs+=watch.ElapsedMilliseconds;}
            cacheFallbacks++;cacheUnavailable=true;
            Guard();
        }
        return LegacyList();
    }
    List<Row> CachedList(){
        var request=RowCache(false);
        request.TreeScope=TreeScope.Element|TreeScope.Children;
        request.TreeFilter=Automation.RawViewCondition;
        request.AutomationElementMode=AutomationElementMode.None;
        var children=list.GetUpdatedCache(request).CachedChildren;
        var rows=new List<Row>(children.Count);
        for(int i=0;i<children.Count;i++){
            if(i%128==0)Guard();
            var item=children[i].Cached;
            if(item.ControlType==ControlType.ListItem&&Keep(item.Name))rows.Add(Label(item.Name));
        }
        return rows;
    }
    void ReadFirstPosition(){
        needGeometry=false;
        var c=RowCache(true);
        c.Add(AutomationElement.IsScrollItemPatternAvailableProperty);
        var first=TreeWalker.RawViewWalker.GetFirstChild(list,c);
        if(first==null||first.Cached.ControlType!=ControlType.ListItem)return;
        var bounds=first.Cached.BoundingRectangle;
        if(!bounds.IsEmpty)Position(bounds.Top);
        if(true.Equals(first.GetCachedPropertyValue(AutomationElement.IsScrollItemPatternAvailableProperty))){
            topItem=first;itemAvailable=true;
        }
    }
    List<Row> LegacyList(){
        var x=new List<Row>();
        var cache=new CacheRequest();
        bool initial=fullReads==1;
        cache.AutomationElementMode=initial?AutomationElementMode.Full:AutomationElementMode.None;
        cache.TreeScope=TreeScope.Element;
        cache.Add(AutomationElement.NameProperty);
        if(initial){
            cache.Add(AutomationElement.BoundingRectangleProperty);
            cache.Add(AutomationElement.IsOffscreenProperty);
            cache.Add(AutomationElement.IsScrollItemPatternAvailableProperty);
        }
        var filter=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem);
        using(cache.Activate()){
            var elements=list.FindAll(TreeScope.Children,filter);
            if(elements.Count==0){direct=false;elements=list.FindAll(TreeScope.Descendants,filter);}
            int visible=0;
            double? y=null;
            topItem=null;
            foreach(AutomationElement el in elements){
                string label=el.Cached.Name;
                if(!Keep(label))continue;
                if(!initial){x.Add(Label(label));continue;}
                if(!el.Cached.IsOffscreen)visible++;
                if(!y.HasValue&&!el.Cached.BoundingRectangle.IsEmpty)y=el.Cached.BoundingRectangle.Top;
                if(topItem==null&&((bool)el.GetCachedPropertyValue(AutomationElement.IsScrollItemPatternAvailableProperty))){
                    topItem=el;itemAvailable=true;
                }
                x.Add(Label(label));
            }
            if(initial){visibleRows=visible;Position(y);}
        }
        Guard();return x;
    }
    public bool AtEnd(){
        if(pattern==null)return true;
        return pattern.Current.VerticalScrollPercent>=99.5;
    }
    // A relative request to one verified HWND. No system input, activation or cursor movement.
    public void Step(bool older){
        var sw=Stopwatch.StartNew();
        try{MovePage(older);}finally{stepMs+=sw.ElapsedMilliseconds;}
    }
    void MovePage(bool older,bool singleUnit=false){
        Guard();
        if(older&&needGeometry){
            try{ReadFirstPosition();}
            catch(ElementNotAvailableException){RefreshList();}
            catch(NotSupportedException){}
            catch(COMException){}
            Guard();
        }
        IntPtr before=GetForegroundWindow();
        if(older&&topItem!=null&&itemMoves==0&&up>=2&&!viewportMoved){
            object move;
            if(topItem.TryGetCurrentPattern(ScrollItemPattern.Pattern,out move)){
                method="ScrollIntoView";itemMoves++;
                Guard();((ScrollItemPattern)move).ScrollIntoView();useItem=true;
            }else itemMoves++;
        }else if(!useWheel&&pattern!=null){
            method="ScrollPattern";
            Guard();pattern.Scroll(ScrollAmount.NoAmount,older?ScrollAmount.SmallDecrement:ScrollAmount.SmallIncrement);
        }else{
            Rect r;if(!GetWindowRect(handle,out r))throw new InvalidOperationException("no_bounds");
            int x=(r.left+r.right)/2, y=(r.top+r.bottom)/2;
            if(list!=null){
                var area=list.Current.BoundingRectangle;
                if(area.IsEmpty||area.Width<20||area.Height<20)throw new InvalidOperationException("no_bounds");
                x=(int)(area.Left+area.Width*.5);y=(int)(area.Top+area.Height*.48);
            }
            if(x<=r.left||x>=r.right||y<=r.top||y>=r.bottom||x<short.MinValue||x>short.MaxValue||y<short.MinValue||y>short.MaxValue)throw new InvalidOperationException("no_bounds");
            int units=older?(TryLargeWheel?5:1):singleUnit?1:Math.Max(1,Math.Min(wheelUnits,5));
            method=units==1?"window_wheel":"window_wheel_batch";
            IntPtr result;
            Guard();
            if(SendMessageTimeout(handle,0x020A,new IntPtr(((older?120:-120)*units)<<16),new IntPtr((x&0xffff)|(y<<16)),0x23,600,out result)==IntPtr.Zero)
                throw new InvalidOperationException("window_timeout");
            wheelUnits+=older?units:-units;
        }
        touched=true;up+=older?1:-1;
        Thread.Sleep(140);
        if(!CanPause&&GetForegroundWindow()!=before&&GetForegroundWindow()==handle){FocusChanged=true;lost=true;throw new InvalidOperationException("focus_changed");}
        Guard();
    }
    public string Restore(bool shortTrial=false){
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
            while(wheelUnits>0&&count++<1000){
                // Keep the same granularity as the trial's three single ticks.
                // WeChat may accelerate one large reverse wheel message.
                if(shortTrial)MovePage(false,true);else Step(false);
            }
            return "reversed_steps";
        }catch(ChatBusy){return "user_active";}catch{return "interrupted";}
    }
}
