using System.Runtime.InteropServices;
namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>Intercept standard and accessibility-identified caption clicks before Windows minimizes.
/// No injection/subclassing of foreign processes; all other input passes through.</summary>
public sealed class WindowMinimizeInterceptor:IDisposable
{
    private readonly Hook _callback;
    private readonly Func<bool> _enabled;
    private readonly Action<IntPtr> _request;
    private IntPtr _hook,_pressed;
    public void AfterRestore(IntPtr window)
    {
        if (Eligible(window) && Win32WindowQuery.GetForegroundTaskbarWindow() == window)
            _captions.Prepare(window, restored: true);
    }

    private Dictionary<IntPtr,uint> _targets=new();
    private readonly WindowCaptionTargets _captions=new();
    private uint _threadId;
    private volatile bool _stopping;
    private readonly Thread _thread;
    public WindowMinimizeInterceptor(Func<bool> enabled,Action<IntPtr> request)
    {
        _enabled=enabled;_request=request;_callback=Handle;
        _thread=new Thread(Run){IsBackground=true,Name="Zerio caption input"};
        _thread.SetApartmentState(ApartmentState.STA);_thread.Start();
    }
    private void Run()
    {
        _threadId=GetCurrentThreadId();
        try
        {
            _hook=SetWindowsHookEx(14,_callback,Kernel32.GetModuleHandle(null),0);
            CedroModernDock.Core.Application.DockInteractionDiagnostics.Write("genie.titlebar.hook",()=>new{installed=Installed,error=Marshal.GetLastWin32Error(),thread=_threadId});
            if(_hook!=IntPtr.Zero&&!_stopping)System.Windows.Forms.Application.Run();
        }
        finally{if(_hook!=IntPtr.Zero)UnhookWindowsHookEx(_hook);_hook=IntPtr.Zero;GC.KeepAlive(_callback);}
    }
    public void UpdateTargets(IEnumerable<IntPtr> handles)
    {
        var next=new Dictionary<IntPtr,uint>();
        foreach(var h in handles)if(User32.GetWindowThreadProcessId(h,out uint pid)!=0)next[h]=pid;
        Volatile.Write(ref _targets,next);
        var foreground=Win32WindowQuery.GetForegroundTaskbarWindow();
        if(_enabled()&&next.ContainsKey(foreground))_captions.Prepare(foreground);
    }
    private bool Eligible(IntPtr window)=>_enabled()&&Volatile.Read(ref _targets).TryGetValue(window,out uint expected)
        &&User32.GetWindowThreadProcessId(window,out uint actual)!=0&&expected==actual;
    public bool Installed=>_hook!=IntPtr.Zero;
    private IntPtr Handle(int code,IntPtr message,IntPtr data)
    {
        if(code<0||_stopping)return CallNextHookEx(_hook,code,message,data);
        try
        {
            long msg=message.ToInt64();
            if(msg is not (0x201 or 0x202))return CallNextHookEx(_hook,code,message,data);
            var mouse=Marshal.PtrToStructure<Mouse>(data);
            if(msg==0x201)
            {
                _pressed=IntPtr.Zero;
                var window=GetAncestor(WindowFromPoint(mouse.Point),2);
                bool eligible=window!=IntPtr.Zero&&IsWindowEnabled(window)&&Eligible(window);
                bool hit=eligible&&HitMinimize(window,mouse.Point);
                bool denied=false;
                // Leave privileged apps' own caption input untouched when the
                // Dock cannot control them; never swallow a working system click.
                if(hit)try{WindowActivationPermission.Check(window);}catch(UnauthorizedAccessException){hit=false;denied=true;}
                CedroModernDock.Core.Application.DockInteractionDiagnostics.Write("genie.titlebar.down",()=>new{handle=window.ToInt64(),eligible,hit,denied});
                if(hit){_pressed=window;return (IntPtr)1;}
            }
            else if(_pressed!=IntPtr.Zero)
            {
                var window=_pressed;_pressed=IntPtr.Zero;
                if(User32.IsWindow(window)&&Eligible(window)&&GetAncestor(WindowFromPoint(mouse.Point),2)==window&&HitMinimize(window,mouse.Point))
                {
                    CedroModernDock.Core.Application.DockInteractionDiagnostics.Write("genie.titlebar.intercept",()=>new{handle=window.ToInt64()});
                    _request(window);
                }
                return (IntPtr)1;
            }
        }
        catch(Exception e){System.Diagnostics.Debug.WriteLine(e);}
        return CallNextHookEx(_hook,code,message,data);
    }
    // WM_NCHITTEST wins over any cached, accessibility or legacy title bar
    // rectangle. Only genuinely ambiguous results may consult custom controls.
    public static bool? NativeMinimizeHit(long code) => code switch
    {
        8 => true,                         // HTMINBUTTON
        0 or 1 or 2 => null,               // HTNOWHERE, HTCLIENT, HTCAPTION
        _ => false                         // includes maximize/restore, close and resize
    };

    internal static bool IsMaximizeAt(IntPtr window,int x,int y)
    {
        var pos=new IntPtr(unchecked((y<<16)|(x&0xffff)));
        return SendMessageTimeout(window,0x84,IntPtr.Zero,pos,2,8,out var hit)!=IntPtr.Zero && hit.ToInt64()==9;
    }

    private bool HitMinimize(IntPtr window,POINT p)
    {
        var pos=new IntPtr(unchecked((p.Y<<16)|(p.X&0xffff)));
        bool replied = SendMessageTimeout(window,0x84,IntPtr.Zero,pos,2,8,out var hit) != IntPtr.Zero;
        if (replied && NativeMinimizeHit(hit.ToInt64()) is bool decision) return decision;
        bool ready=_captions.TryHit(window,p,out bool customHit);
        if (CedroModernDock.Core.Application.DockInteractionDiagnostics.Sink != null)
            CedroModernDock.Core.Application.DockInteractionDiagnostics.Write("genie.caption.hit",()=>new{handle=window.ToInt64(),replied,ready,customHit});
        if(ready)return customHit;
        // A custom client area may report synthetic Windows caption rectangles
        // that are nowhere near its actual buttons. Do not reinterpret that click.
        if (replied && hit.ToInt64() == 1) return false;
        var info=new TitleBar{Size=(uint)Marshal.SizeOf<TitleBar>(),States=new uint[6],Rects=new RECT[6]};
        var memory=Marshal.AllocHGlobal(Marshal.SizeOf<TitleBar>());
        try
        {
            Marshal.StructureToPtr(info,memory,false);
            if(SendMessageTimeout(window,0x33f,IntPtr.Zero,memory,2,8,out _)!=IntPtr.Zero)
            {
                info=Marshal.PtrToStructure<TitleBar>(memory);
                var r=info.Rects[2];
                bool Contains(RECT rect) => p.X >= rect.Left && p.X < rect.Right && p.Y >= rect.Top && p.Y < rect.Bottom;
                if (Contains(info.Rects[3]) || Contains(info.Rects[5])) return false;
                if((info.States[2]&0x8001)==0&&r.Right>r.Left&&r.Bottom>r.Top&&Contains(r))return true;
            }
        }
        finally{Marshal.FreeHGlobal(memory);}
        return false;
    }
    public void Dispose(){_stopping=true;_captions.Dispose();if(_threadId!=0)PostThreadMessage(_threadId,0x12,IntPtr.Zero,IntPtr.Zero);GC.KeepAlive(_callback);}
    [StructLayout(LayoutKind.Sequential)]private struct Mouse{public POINT Point;public uint Data,Flags,Time;public UIntPtr Extra;}
    [StructLayout(LayoutKind.Sequential)]private struct TitleBar{public uint Size;public RECT Bounds;[MarshalAs(UnmanagedType.ByValArray,SizeConst=6)]public uint[] States;[MarshalAs(UnmanagedType.ByValArray,SizeConst=6)]public RECT[] Rects;}
    private delegate IntPtr Hook(int code,IntPtr message,IntPtr data);
    [DllImport("user32.dll",SetLastError=true)]private static extern IntPtr SetWindowsHookEx(int id,Hook callback,IntPtr module,uint thread);
    [DllImport("user32.dll")]private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")]private static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
    [DllImport("user32.dll")]private static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")]private static extern IntPtr GetAncestor(IntPtr window,uint flag);
    [DllImport("user32.dll")]private static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("kernel32.dll")]private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")]private static extern bool PostThreadMessage(uint thread,uint msg,IntPtr w,IntPtr l);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern IntPtr SendMessageTimeout(IntPtr h,uint msg,IntPtr w,IntPtr l,uint flags,uint ms,out IntPtr result);
}
