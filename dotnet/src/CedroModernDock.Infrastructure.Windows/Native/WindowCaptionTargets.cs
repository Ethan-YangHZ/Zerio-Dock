using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using CedroModernDock.Core.Application;

namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>Event-prepared accessibility rectangles for custom-drawn captions.
/// UI Automation never runs inside the mouse hook or on the Dock UI thread.</summary>
public sealed class WindowCaptionTargets:IDisposable
{
    public sealed record Control(string Name,string Id,string Class,WindowZoomRect Bounds,int Parent,bool Actionable);
    private const long MaximizeStyle = 0x01000000;
    private const long CaptionMask = 0xC30000;
    private sealed record Request(IntPtr Window,uint Process,WindowZoomRect Frame,uint Dpi,long CaptionStyle,bool Maximized);
    private sealed record Cached(Request Request,WindowZoomRect[] Relative,long PreparedAt,bool RightAligned);
    private readonly object _gate=new();
    private readonly Dictionary<(IntPtr Window,bool Maximized),Cached> _cache=new();
    private Request? _pending;
    private bool _working,_disposed;
    private Request? _accessibilityPending;
    private bool _accessibilityWorking;
    private IntPtr _lastWindow;
    private Request? _lastRequest;
    private long _lastAttempt;

    public void Prepare(IntPtr window) => Prepare(window, false);
    internal void Prepare(IntPtr window, bool restored)
    {
        if(window==IntPtr.Zero||!User32.IsWindowVisible(window)||Win32WindowQuery.IsMinimized(window))return;
        if(User32.GetWindowThreadProcessId(window,out uint pid)==0||pid==Environment.ProcessId)return;
        long style=User32.GetWindowLongPtr(window,-16).ToInt64();
        long captionStyle=style&CaptionMask;
        // Frameless applications can supply all three buttons without WS_MINIMIZEBOX.
        if ((captionStyle & 0x20000) == 0 && (captionStyle & 0xC00000) != 0) return;
        var frame=WindowZoomSurface.ReadBounds(window);if(frame==null)return;
        var request=new Request(window,pid,frame.Value,GetDpiForWindow(window),captionStyle,(style&MaximizeStyle)!=0);
        lock(_gate)
        {
            if(_disposed)return;
            long now=Environment.TickCount64;
            if(!restored && _cache.TryGetValue((window,request.Maximized),out var cached)&&cached.Request.Process==pid&&SameSize(cached.Request,request)&&cached.Relative.Length>0
                &&(_lastWindow==window||now-cached.PreparedAt<2000)){_lastWindow=window;return;}
            if(!restored && _lastRequest is {} last&&last.Window==window&&last.Process==pid&&last.Frame==request.Frame&&SameSize(last,request)&&now-_lastAttempt<1000)return;
            _lastWindow=window;_lastRequest=request;_lastAttempt=now;_pending=request;
            if(_working)return;
            _working=true;_=Task.Run(Discover);
        }
    }
    // One bounded strip on a foreground or geometry change. Never read pixels
    // inside the input hook or retain them in the caption cache.
    private static WindowZoomRect? ReadCustomCaption(Request request)
    {
        var frame = request.Frame;
        if (Win32WindowQuery.GetForegroundTaskbarWindow() != request.Window ||
            WindowZoomSurface.ReadBounds(request.Window) != frame) return null;
        double scale = Math.Clamp(request.Dpi / 96d, 1, 4);
        int width = Math.Min(frame.Width, (int)(220 * scale));
        int height = Math.Min(frame.Height / 4, (int)(60 * scale));
        if (width < 80 || height < 16) return null;
        var region = new WindowZoomRect(frame.X + frame.Width - width, frame.Y, width, height);
        using var strip = new GenieCompositeCanvas.Pixels(width, height);
        if (!strip.Capture(region) || CaptionGlyphs.Find(strip.Buffer, width, scale) is not { } button)
            return null;
        if (Win32WindowQuery.GetForegroundTaskbarWindow() != request.Window ||
            WindowZoomSurface.ReadBounds(request.Window) != frame) return null;
        return button with { X = region.X + button.X, Y = region.Y + button.Y };
    }

    private void Discover()
    {
        while(true)
        {
            Request request;
            lock(_gate){if(_disposed||_pending==null){_working=false;return;}request=_pending;_pending=null;}
            var clock=Stopwatch.StartNew();
            WindowZoomRect? button = null;
            try { button = ReadCustomCaption(request); }
            catch (InvalidOperationException error) { Debug.WriteLine(error); }
            if (button is { } target)
            {
                Publish(request, [target], clock, rightAligned: true);
                continue;
            }

            // A foreign UIA provider can stall. Never serialize future visual
            // probes behind it. Allow one UIA reader and one pending request.
            lock (_gate)
            {
                if (_disposed || !ReferenceEquals(_lastRequest, request)) continue;
                _accessibilityPending = request;
                if (_accessibilityWorking) continue;
                _accessibilityWorking = true;
                _ = Task.Run(DiscoverAccessible);
            }
        }
    }

    private void DiscoverAccessible()
    {
        while (true)
        {
            Request request;
            lock (_gate)
            {
                if (_disposed || _accessibilityPending == null) { _accessibilityWorking=false; return; }
                request = _accessibilityPending;
                _accessibilityPending = null;
                if (!ReferenceEquals(_lastRequest, request)) continue;
            }
            var clock=Stopwatch.StartNew();
            try { Publish(request, ReadAccessibleCaption(request), clock, rightAligned: false); }
            catch(Exception error) when(error is ElementNotAvailableException or InvalidOperationException or COMException or UnauthorizedAccessException or System.ComponentModel.Win32Exception){Debug.WriteLine(error);}
        }
    }

    private void Publish(Request request, WindowZoomRect[] rectangles, Stopwatch clock, bool rightAligned)
    {
        if (rectangles.Length == 0 || User32.GetWindowThreadProcessId(request.Window,out uint pid)==0 ||
            pid != request.Process || WindowZoomSurface.ReadBounds(request.Window) != request.Frame ||
            Win32WindowQuery.IsMinimized(request.Window) ||
            ((User32.GetWindowLongPtr(request.Window,-16).ToInt64()&MaximizeStyle)!=0)!=request.Maximized) return;
        var relative=rectangles.Select(r=>r with{X=r.X-request.Frame.X,Y=r.Y-request.Frame.Y}).ToArray();
        lock (_gate)
        {
            // A late result from the covered portion of a restore must not
            // overwrite the buttons measured after the real window is visible.
            if (_disposed || !ReferenceEquals(_lastRequest, request)) return;
            _cache[(request.Window,request.Maximized)]=new(request,relative,Environment.TickCount64,rightAligned);
            while(_cache.Count>32)_cache.Remove(_cache.Keys.First());
        }
        DockInteractionDiagnostics.Write("genie.caption.prepared",()=>new{handle=request.Window.ToInt64(),rightAligned,count=rectangles.Length,milliseconds=clock.ElapsedMilliseconds});
    }
    private static WindowZoomRect[] ReadAccessibleCaption(Request request)
    {
        var root = AutomationElement.FromHandle(request.Window);
        var nodes=new List<Control>();var queue=new Queue<(AutomationElement Element,int Parent,int Depth)>();
        queue.Enqueue((root,-1,0));var walker=TreeWalker.RawViewWalker;
        double header=Math.Min(request.Frame.Height*.25,96*Math.Max(1,request.Dpi/96d));
        int visited=0;
        while(queue.Count>0&&++visited<=180)
        {
            var (element,parent,depth)=queue.Dequeue();var p=element.Current;var r=p.BoundingRectangle;
            if(p.IsOffscreen||!p.IsEnabled||r.IsEmpty||r.Top>request.Frame.Y+header||r.Bottom<request.Frame.Y)continue;
            int index=nodes.Count;
            bool actionable=element.GetCurrentPropertyValue(AutomationElement.IsInvokePatternAvailableProperty) is true
                ||p.ControlType==ControlType.Button||p.ClassName.Contains("Button",StringComparison.OrdinalIgnoreCase);
            nodes.Add(new(p.Name,p.AutomationId,p.ClassName,new((int)Math.Floor(r.X),(int)Math.Floor(r.Y),(int)Math.Ceiling(r.Width),(int)Math.Ceiling(r.Height)),parent,actionable));
            if(depth>=14)continue;
            for(var child=walker.GetFirstChild(element);child!=null&&queue.Count<180;child=walker.GetNextSibling(child))queue.Enqueue((child,index,depth+1));
        }
        long style=User32.GetWindowLongPtr(request.Window,-16).ToInt64();
        return FindMinimizeTargets(nodes,request.Frame,(style&0x20000)!=0,(style&0x10000)!=0);
    }

    private static bool SameSize(Request a,Request b)=>a.Frame.Width==b.Frame.Width&&a.Frame.Height==b.Frame.Height&&a.Dpi==b.Dpi&&a.CaptionStyle==b.CaptionStyle&&a.Maximized==b.Maximized;
    public bool TryHit(IntPtr window,POINT point,out bool hit)
    {
        hit=false;
        long style=User32.GetWindowLongPtr(window,-16).ToInt64();
        bool maximized=(style&MaximizeStyle)!=0;
        Cached? cached;
        lock (_gate)
        {
            if (_disposed) return false;
            // Restoring the same window must not lose the last normal caption
            // to a late maximized result, or vice versa.
            if (!_cache.TryGetValue((window,maximized),out cached) &&
                !_cache.TryGetValue((window,!maximized),out cached)) return false;
        }
        if(User32.GetWindowThreadProcessId(window,out uint pid)==0||pid!=cached.Request.Process)return false;
        var frame=WindowZoomSurface.ReadBounds(window);if(frame==null)return false;
        var previous=cached.Request;
        if(previous.Dpi!=GetDpiForWindow(window) ||
           previous.CaptionStyle!=(style&CaptionMask))return false;
        var current=frame.Value;
        bool resized=previous.Maximized!=maximized || previous.Frame.Width!=current.Width || previous.Frame.Height!=current.Height;
        if(resized && !cached.RightAligned)return false;
        foreach(var r in cached.Relative)
        {
            if(!ContainsCaptionPoint(r,previous.Frame.Width,current,point))continue;
            // When the frame changes, reuse only a verified three-glyph group.
            // Native snap/maximize hit-testing must still confirm its neighbour.
            if(resized && !WindowMinimizeInterceptor.IsMaximizeAt(window,
                current.X+current.Width-previous.Frame.Width+r.X+r.Width+r.Width/2,
                current.Y+r.Y+r.Height/2))return false;
            hit=true;
            break;
        }
        return true;
    }

    public static bool ContainsCaptionPoint(WindowZoomRect relative,int measuredWidth,WindowZoomRect current,POINT point)
    {
        int left = current.Width - (measuredWidth - relative.X);
        int x = point.X-current.X, y = point.Y-current.Y;
        return left>=0 && left+relative.Width<=current.Width && relative.Y>=0 &&
            relative.Y+relative.Height<=current.Height &&
            x>=left && x<left+relative.Width && y>=relative.Y && y<relative.Y+relative.Height;
    }

    public static WindowZoomRect[] FindMinimizeTargets(IReadOnlyList<Control> nodes,WindowZoomRect frame,bool canMinimize,bool canMaximize)
    {
        if(!canMinimize)return Array.Empty<WindowZoomRect>();
        bool Header(Control c)=>c.Bounds.Width>0&&c.Bounds.Height>0&&c.Bounds.Y>=frame.Y-2
            &&c.Bounds.Y+c.Bounds.Height<=frame.Y+Math.Min(frame.Height*.25,frame.Height)
            &&c.Bounds.X>=frame.X&&c.Bounds.X+c.Bounds.Width<=frame.X+frame.Width;
        var forbidden = nodes.Where(c => c.Actionable && Header(c) && (IsMaximize(c) || IsClose(c))).ToArray();
        var found=nodes.Where(c=>c.Actionable&&Header(c)&&IsMinimize(c)).Select(c=>c.Bounds).ToList();
        // Frameless web apps may expose unnamed min/max controls but a semantic
        // window-controls group and a named close control. Require all of those
        // signals and the actual adjacent rectangles; never guess screen offsets.
        if(canMaximize)
        for(int parent=0;parent<nodes.Count;parent++)
        {
            if(!IsCaptionGroup(nodes[parent]))continue;
            var row=nodes.Where(c=>c.Parent==parent&&c.Actionable&&Header(c)).OrderBy(c=>c.Bounds.X).ToArray();
            if(row.Length!=3||IsMaximize(row[0])||IsMinimize(row[1])||!IsClose(row[2])||IsClose(row[0])||IsClose(row[1]))continue;
            var a=row[0].Bounds;var b=row[1].Bounds;var c=row[2].Bounds;
            if(Math.Abs(a.Y-b.Y)>2||Math.Abs(a.Y-c.Y)>2||Math.Abs(a.Height-b.Height)>2||Math.Abs(a.Height-c.Height)>2
                ||Math.Abs(a.X+a.Width-b.X)>2||Math.Abs(b.X+b.Width-c.X)>2||a.Width>a.Height*3||b.Width>b.Height*3||c.Width>c.Height*3)continue;
            found.Add(a);
        }
        return found.Where(r => !forbidden.Any(c => r.X < c.Bounds.X+c.Bounds.Width &&
            c.Bounds.X < r.X+r.Width && r.Y < c.Bounds.Y+c.Bounds.Height && c.Bounds.Y < r.Y+r.Height))
            .Distinct().ToArray();
    }
    private static bool IsMaximize(Control c) => c.Name.Trim() is "最大化" or "还原" or "向下还原" or "最大化窗口"
        || Tokens(c.Name+" "+c.Id+" "+c.Class).Any(t => t is "maximize" or "restore" or "maxbtn" or "btnmax"
            or "maxbutton" or "maximizebutton" or "restorebutton" or "restorebtn" or "btnrestore");
    private static bool IsMinimize(Control c)=>c.Name.Trim() is "最小化" or "最小化窗口"
        ||c.Name.Trim().Equals("Minimize",StringComparison.OrdinalIgnoreCase)||c.Name.Trim().Equals("Minimize window",StringComparison.OrdinalIgnoreCase)
        ||Tokens(c.Id+" "+c.Class).Any(t=>t is "minbtn" or "btnmin" or "minbutton" or "buttonmin" or "minimize" or "minimizebutton" or "buttonminimize" or "minimizebtn" or "btnminimize" or "minimizewindow" or "minimizewindowbutton");
    private static bool IsClose(Control c)=>c.Name.Trim() is "关闭" or "关闭窗口"||Tokens(c.Name+" "+c.Id+" "+c.Class).Any(t=>t is "close" or "closebtn" or "btnclose" or "closebutton");
    private static bool IsCaptionGroup(Control c)
    {
        var tokens=Tokens(c.Name+" "+c.Id+" "+c.Class).ToArray();
        return tokens.Any(t=>t is "window" or "windows" or "caption" or "titlebar")&&tokens.Any(t=>t is "controls" or "buttons");
    }
    private static IEnumerable<string> Tokens(string text)=>text.ToLowerInvariant().Split(new[]{' ','.',':','_','-','/'},StringSplitOptions.RemoveEmptyEntries);
    public void Dispose(){lock(_gate){_disposed=true;_pending=null;_accessibilityPending=null;_cache.Clear();}}
    [DllImport("user32.dll")]private static extern uint GetDpiForWindow(IntPtr window);
}
