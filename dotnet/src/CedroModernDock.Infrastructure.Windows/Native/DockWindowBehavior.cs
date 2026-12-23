namespace CedroModernDock.Infrastructure.Windows.Native;

using System;
using System.Text;
using System.Runtime.InteropServices;

/// <summary>
/// Applies dock-specific Win32 window behavior that Avalonia alone cannot provide:
/// <list type="bullet">
/// <item><b>WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW</b> — the dock never steals focus
/// and never appears in the taskbar or Alt-Tab cycle.</item>
/// <item><b>Topmost overlay</b> — the main dock remains above ordinary and
/// maximized windows without activation. Shell popups and fullscreen surfaces
/// can temporarily take priority through YieldToShell.</item>
/// <item><b>Subclass</b> — defense in depth: intercepts minimize commands
/// (SC_MINIMIZE, SIZE_MINIMIZED) in case a shell path minimizes it anyway.</item>
/// </list>
/// </summary>
public sealed partial class DockWindowBehavior : IDisposable
{
    private IntPtr _hwnd;
    private readonly Action<string>? _onStatus;
    private SubclassProc? _subclassProc; // kept alive to prevent GC of the native callback
    private bool _subclassed;
    private bool _overlay, _yieldToShell;
    private readonly uint _taskbarCreated=User32.RegisterWindowMessage("TaskbarCreated");
    public Action? MotionPreferencesChanged {get;set;}
    public Action? ShellRecreated { get; set; }

    public DockWindowBehavior(IntPtr hwnd, Action<string>? onStatus = null)
    {
        _hwnd = hwnd;
        _onStatus = onStatus;
    }

    public void Apply()
    {
        if (_hwnd == IntPtr.Zero)
        {
            _onStatus?.Invoke("ERROR: HWND is zero — window not opened yet?");
            return;
        }

        ApplyExtendedStyles();
        SetOverlayMode(true);

        // Store the delegate in a field so it is not garbage-collected while
        // the native subclass is active (would cause a crash on next message).
        _subclassProc = new SubclassProc(HandleMessage);
        _subclassed = Comctl32.SetWindowSubclass(_hwnd, _subclassProc, UIntPtr.Zero, IntPtr.Zero);

        _onStatus?.Invoke($"HWND=0x{_hwnd:X} | Subclass={(_subclassed ? "OK" : "FAIL")}");
    }

    public void SetOverlayMode(bool enabled)
    {
        if(_overlay==enabled)return;
        _overlay=enabled;
        if(enabled){User32.SetParent(_hwnd,IntPtr.Zero);User32.SetWindowLongPtr(_hwnd,-8,IntPtr.Zero);}
        else AttachToDesktop();
        SetFrontLayer(enabled&&!_yieldToShell);
    }
    public void YieldToShell(bool yield)
    {
        if(_yieldToShell==yield)
        {
            // Another topmost application can cover the Dock without clearing
            // its flag. Restore order on the existing coalesced window event.
            if(_overlay&&!yield)SetFrontLayer(true);
            return;
        }
        _yieldToShell=yield;if(_overlay)SetFrontLayer(!yield);
    }
    private static bool TaskbarPrecedes(IntPtr hwnd)
    {
        if(!GetWindowRect(hwnd,out var dock))return false;
        var window=User32.GetWindow(hwnd,3);
        for(int count=0;window!=IntPtr.Zero && count<1024;count++,window=User32.GetWindow(window,3))
        {
            var name=new StringBuilder(128);User32.GetClassName(window,name,name.Capacity);
            if((name.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") && User32.IsWindowVisible(window) && GetWindowRect(window,out var bar)
                && bar.Left<dock.Right && bar.Right>dock.Left && bar.Top<dock.Bottom && bar.Bottom>dock.Top)return true;
        }
        return false;
    }
    public static void RestoreEdgeLayer(IntPtr hwnd)
    {
        if(TaskbarPrecedes(hwnd))User32.SetWindowPos(hwnd,new IntPtr(-1),0,0,0,0,
            Win32Constants.SWP_NOACTIVATE|Win32Constants.SWP_NOMOVE|Win32Constants.SWP_NOSIZE);
    }
    public bool IsBehindForegroundWindow()
    {
        if(!_overlay||_yieldToShell||_hwnd==IntPtr.Zero)return false;
        var foreground=Win32WindowQuery.GetForegroundWindow();
        if(foreground==IntPtr.Zero||foreground==_hwnd)return false;
        var window=User32.GetWindow(_hwnd,3);
        for(int count=0;window!=IntPtr.Zero&&count<1024;count++,window=User32.GetWindow(window,3))
            if(window==foreground)return true;
        return false;
    }

    public void BringOverlayForward(bool fullscreen=false)
    {
        if(!_overlay||_yieldToShell)return;

        // HWND_TOPMOST establishes the band. For a host already in that band,
        // explicitly move ahead of other fullscreen overlays without activation.
        if(fullscreen&&(User32.GetWindowLongPtr(_hwnd,Win32Constants.GWL_EXSTYLE).ToInt64()&Win32Constants.WS_EX_TOPMOST)!=0)
            User32.SetWindowPos(_hwnd,IntPtr.Zero,0,0,0,0,Win32Constants.SWP_NOACTIVATE|Win32Constants.SWP_NOMOVE|Win32Constants.SWP_NOSIZE);
        else
            SetFrontLayer(true);
    }
    [DllImport("user32.dll")]private static extern bool GetWindowRect(IntPtr hwnd,out RECT rect);
    private void SetFrontLayer(bool front)=>User32.SetWindowPos(_hwnd,front?new IntPtr(-1):new IntPtr(-2),0,0,0,0,
        Win32Constants.SWP_NOACTIVATE|Win32Constants.SWP_NOMOVE|Win32Constants.SWP_NOSIZE);
    private void ApplyExtendedStyles()
    {
        IntPtr exStylePtr = User32.GetWindowLongPtr(_hwnd, Win32Constants.GWL_EXSTYLE);
        int exStyle = exStylePtr.ToInt32();

        exStyle |= Win32Constants.WS_EX_NOACTIVATE | Win32Constants.WS_EX_TOOLWINDOW;
        exStyle &= ~Win32Constants.WS_EX_APPWINDOW; // remove taskbar entry

        User32.SetWindowLongPtr(_hwnd, Win32Constants.GWL_EXSTYLE, new IntPtr(exStyle));
    }

    /// <summary>
    /// Parents the dock to the desktop icons window. The dock stays a popup
    /// window (screen coordinates and layered transparency are preserved), but
    /// being owned by the desktop it survives "Show Desktop" and sits behind
    /// every normal window — exactly like the desktop icons.
    /// </summary>
    private void AttachToDesktop()
    {
        IntPtr desktop = FindDesktopWindow();
        if (desktop == IntPtr.Zero)
        {
            _onStatus?.Invoke("AttachToDesktop: desktop window not found");
            return;
        }

        User32.SetParent(_hwnd, desktop);
        _onStatus?.Invoke($"Attached to desktop 0x{desktop:X}");
    }

    /// <summary>
    /// Locates the desktop window that hosts the desktop icons: the WorkerW
    /// containing a SHELLDLL_DefView child (created on demand by Progman).
    /// Falls back to Progman itself when no such WorkerW exists.
    /// </summary>
    private static IntPtr FindDesktopWindow()
    {
        IntPtr progman = User32.FindWindow("Progman", null);
        if (progman == IntPtr.Zero)
            return IntPtr.Zero;

        // Ask Progman to create the icons WorkerW if it does not exist yet.
        User32.SendMessageTimeout(progman, Win32Constants.WM_PROGMAN_CREATE_DESKTOP,
            IntPtr.Zero, IntPtr.Zero, Win32Constants.SMTO_ABORTIFHUNG, 1000, out _);

        IntPtr workerW = FindWorkerWWithIcons();
        return workerW != IntPtr.Zero ? workerW : progman;
    }

    private static IntPtr FindWorkerWWithIcons()
    {
        IntPtr found = IntPtr.Zero;
        User32.EnumWindows((hWnd, _) =>
        {
            var className = new StringBuilder(256);
            User32.GetClassName(hWnd, className, className.Capacity);
            if (className.ToString() == "WorkerW" &&
                User32.FindWindowEx(hWnd, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
            {
                found = hWnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private IntPtr HandleMessage(
        IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam,
        UIntPtr uIdSubclass, IntPtr dwRefData)
    {
        // Avalonia can reapply extended styles on show/theme/topmost updates.
        // Keep the desktop toolbar out of Alt+Tab before the style is committed.
        if (uMsg == 0x007C && wParam.ToInt32() == Win32Constants.GWL_EXSTYLE && lParam != IntPtr.Zero)
        {
            var styles = Marshal.PtrToStructure<NativeStyleChange>(lParam);
            styles.NewStyle = (styles.NewStyle | (uint)(Win32Constants.WS_EX_TOOLWINDOW | Win32Constants.WS_EX_NOACTIVATE))
                & ~(uint)Win32Constants.WS_EX_APPWINDOW;
            Marshal.StructureToPtr(styles, lParam, false);
        }
        // Auto-hide moves the real window off-screen. Shell Show Desktop may
        // instead submit SWP_HIDEWINDOW; it must not hide this persistent toolbar.
        if (_overlay && uMsg == 0x0046 && lParam != IntPtr.Zero)
        {
            var position = Marshal.PtrToStructure<NativeWindowPosition>(lParam);
            position.Flags &= ~0x0080u;
            Marshal.StructureToPtr(position, lParam, false);
        }
        if(uMsg==0x0312 && DispatchHotkey(wParam.ToInt32()))return IntPtr.Zero;
        if(uMsg==0x001A)MotionPreferencesChanged?.Invoke();
        if(uMsg==_taskbarCreated){if(_overlay)SetFrontLayer(!_yieldToShell);ShellRecreated?.Invoke();}
        // 1. Block explicit minimize (SC_MINIMIZE) — covers normal "Minimize"
        //    clicks and Win+D "Show Desktop" (which sends SC_MINIMIZE).
        if (uMsg == Win32Constants.WM_SYSCOMMAND)
        {
            int command = wParam.ToInt32() & 0xFFF0;
            if (command == Win32Constants.SC_MINIMIZE)
            {
                _onStatus?.Invoke("Blocked SC_MINIMIZE");
                return IntPtr.Zero; // swallow the message; do not minimize
            }
        }

        // 2. Win+D may also minimize windows through other paths. If we receive
        //    WM_SIZE with SIZE_MINIMIZED, undo it so the dock stays on the desktop.
        if (uMsg == Win32Constants.WM_SIZE && wParam.ToInt32() == Win32Constants.SIZE_MINIMIZED)
        {
            User32.ShowWindow(_hwnd, 4); // SW_SHOWNOACTIVATE: never steal keyboard focus.
            _onStatus?.Invoke("Restored from SIZE_MINIMIZED (Win+D defense)");
        }

        return Comctl32.DefSubclassProc(hWnd, uMsg, wParam, lParam);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeStyleChange { public uint OldStyle, NewStyle; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeWindowPosition
    {
        public IntPtr Window, InsertAfter;
        public int X, Y, Width, Height;
        public uint Flags;
    }
    public void Dispose()
    {
        DisposeHotkeys();
        if (_subclassed && _subclassProc != null && _hwnd != IntPtr.Zero)
        {
            Comctl32.RemoveWindowSubclass(_hwnd, _subclassProc, UIntPtr.Zero);
            _subclassed = false;
        }

        _subclassProc = null;
        _hwnd = IntPtr.Zero;
    }
}
