using CedroModernDock.Core.Application;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
namespace CedroModernDock.Infrastructure.Windows.Native;
public sealed record ForegroundContext(bool? OrdinaryApplication,bool ShellSurface,bool FullScreen,bool ShellPopup=false,ScreenBounds? FullScreenMonitor=null);
/// <summary>One out-of-context foreground WinEvent subscription; no mouse hook or polling.</summary>
public sealed class ForegroundWindowMonitor:IDisposable
{
    private readonly WinEventProc _callback;
    private readonly System.Threading.Timer _locationRefresh;
    private IntPtr _hook,_shellHook,_minimizeHook;
    public bool IsDisposed{get;private set;}
    public ForegroundWindowMonitor(Action<ForegroundContext> changed,Action? shellLayerChanged=null,Action<IntPtr>? minimized=null,Action? applicationsChanged=null)
    {
        _locationRefresh=new System.Threading.Timer(_=>{if(!IsDisposed)shellLayerChanged?.Invoke();},null,Timeout.Infinite,Timeout.Infinite);
        _callback=(_,evt,hwnd,obj,child,_,_)=>{
            try{
                if(IsDisposed)return;
                if(evt==3){changed(Read());applicationsChanged?.Invoke();return;}
                if(evt is 0x16 or 0x17){if(evt==0x16&&hwnd!=IntPtr.Zero)minimized?.Invoke(hwnd);shellLayerChanged?.Invoke();applicationsChanged?.Invoke();return;}
                if(obj!=0 || child!=0)return;
                if(evt==0x800B){_locationRefresh.Change(150,Timeout.Infinite);return;}
                if(evt is 0x8001 or 0x8002 or 0x8003 or 0x8017 or 0x8018){shellLayerChanged?.Invoke();applicationsChanged?.Invoke();return;}
                var name=new StringBuilder(128);User32.GetClassName(hwnd,name,name.Capacity);
                if(name.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" || evt==0x8004 && hwnd==GetDesktopWindow())
                    shellLayerChanged?.Invoke();
            }catch(Exception error){Debug.WriteLine(error);}
        };
        _hook=SetWinEventHook(3,3,IntPtr.Zero,_callback,0,0,0);
        _shellHook=SetWinEventHook(0x8001,0x8018,IntPtr.Zero,_callback,0,0,2);
        _minimizeHook=SetWinEventHook(0x16,0x17,IntPtr.Zero,_callback,0,0,2);
    }
    public static bool IsExclusiveFullScreen(bool maximized,long style,bool coversMonitor)=>!maximized&&(style&0x00C00000)==0&&coversMonitor;
    [DllImport("user32.dll")]private static extern bool IsZoomed(IntPtr hwnd);
    public static ForegroundContext Read()
    {
        var hwnd=Win32WindowQuery.GetForegroundWindow();
        if(hwnd==IntPtr.Zero||!User32.IsWindowVisible(hwnd)||IsIconic(hwnd)||DwmThumbnailInterop.IsCloaked(hwnd))return new(false,false,false);
        if(GetWindowRect(hwnd,out var visibleRect)&&(visibleRect.Right-visibleRect.Left<=1||visibleRect.Bottom-visibleRect.Top<=1))return new(false,false,false);
        User32.GetWindowThreadProcessId(hwnd,out uint pid);
        if(pid==Environment.ProcessId)return new(null,false,false);
        var name=new StringBuilder(256);User32.GetClassName(hwnd,name,name.Capacity);string cls=name.ToString();
        if(cls is "Progman" or "WorkerW" or "SHELLDLL_DefView")return new(false,false,false);
        if(cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")return new(null,true,false);
        try
        {
            using var process=Process.GetProcessById((int)pid);
            if(process.ProcessName is "StartMenuExperienceHost" or "ShellExperienceHost" or "SearchHost" or "SearchApp")
                return new(null,true,false,true);
        }
        catch(InvalidOperationException){return new(null,false,false);}
        catch(ArgumentException){return new(null,false,false);}
        catch(System.ComponentModel.Win32Exception){return new(null,false,false);}
        bool fullscreen=false;ScreenBounds? fullScreenMonitor=null;
        if(GetWindowRect(hwnd,out var rect) && GetMonitorInfo(MonitorFromWindow(hwnd,2),out var info))
        {
            // Maximized decorated windows are ordinary applications, not exclusive/fullscreen surfaces.
            long style=User32.GetWindowLongPtr(hwnd,-16).ToInt64();
            fullscreen=IsExclusiveFullScreen(IsZoomed(hwnd),style,rect.Left<=info.Monitor.Left && rect.Top<=info.Monitor.Top && rect.Right>=info.Monitor.Right && rect.Bottom>=info.Monitor.Bottom);
            if(fullscreen)fullScreenMonitor=new(info.Monitor.Left,info.Monitor.Top,info.Monitor.Right-info.Monitor.Left,info.Monitor.Bottom-info.Monitor.Top);
        }
        return new(true,false,fullscreen,false,fullScreenMonitor);
    }
    /// <summary>Event-driven snapshot of actual visible windows overlapping the fully shown Dock.</summary>
    public static bool HasVisibleApplication(ScreenBounds dock)
    {
        bool found=false;
        User32.EnumWindows((hwnd,_)=>{
            if(!User32.IsWindowVisible(hwnd)||IsIconic(hwnd)||DwmThumbnailInterop.IsCloaked(hwnd))return true;
            User32.GetWindowThreadProcessId(hwnd,out uint pid);if(pid==Environment.ProcessId)return true;
            var name=new StringBuilder(256);User32.GetClassName(hwnd,name,name.Capacity);
            bool shell=name.ToString() is "Progman" or "WorkerW" or "SHELLDLL_DefView" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
            if(shell)return true;
            try{using var process=Process.GetProcessById((int)pid);if(process.ProcessName is "StartMenuExperienceHost" or "ShellExperienceHost" or "SearchHost" or "SearchApp")return true;}
            catch(ArgumentException){return true;}catch(InvalidOperationException){return true;}catch(System.ComponentModel.Win32Exception){return true;}
            if(DwmGetWindowAttribute(hwnd,9,out var r,Marshal.SizeOf<RECT>())!=0 && !GetWindowRect(hwnd,out r))return true;
            var facts=new DesktopWindowFacts(true,false,false,false,(User32.GetWindowLongPtr(hwnd,-20).ToInt64()&0x80)!=0,false,GetWindowTextLength(hwnd)>0,new(r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top));
            found=DesktopWindowPolicy.OccupiesMonitor(facts,dock);return !found;
        },IntPtr.Zero);
        return found;
    }
    [DllImport("dwmapi.dll")]private static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out RECT rect,int size);
    [DllImport("user32.dll")]private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern int GetWindowTextLength(IntPtr hwnd);
    public void Dispose(){IsDisposed=true;_locationRefresh.Dispose();if(_hook!=IntPtr.Zero){UnhookWinEvent(_hook);_hook=IntPtr.Zero;}if(_shellHook!=IntPtr.Zero){UnhookWinEvent(_shellHook);_shellHook=IntPtr.Zero;}if(_minimizeHook!=IntPtr.Zero){UnhookWinEvent(_minimizeHook);_minimizeHook=IntPtr.Zero;}GC.KeepAlive(_callback);}
    [DllImport("user32.dll")]private static extern IntPtr GetDesktopWindow();
    private delegate void WinEventProc(IntPtr hook,uint evt,IntPtr hwnd,int obj,int child,uint thread,uint time);
    [DllImport("user32.dll")]private static extern IntPtr SetWinEventHook(uint min,uint max,IntPtr module,WinEventProc callback,uint process,uint thread,uint flags);
    [DllImport("user32.dll")]private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")]private static extern bool GetWindowRect(IntPtr hwnd,out RECT rect);
    [DllImport("user32.dll")]private static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
    [StructLayout(LayoutKind.Sequential)]private struct MonitorInfo{public uint Size;public RECT Monitor,Work;public uint Flags;}
    [DllImport("user32.dll",EntryPoint="GetMonitorInfoW")]private static extern bool GetMonitorInfoNative(IntPtr monitor,ref MonitorInfo info);
    private static bool GetMonitorInfo(IntPtr monitor,out MonitorInfo info){info=new(){Size=(uint)Marshal.SizeOf<MonitorInfo>()};return GetMonitorInfoNative(monitor,ref info);}
}
