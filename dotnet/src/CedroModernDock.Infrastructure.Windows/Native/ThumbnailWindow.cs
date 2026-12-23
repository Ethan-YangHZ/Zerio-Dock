using System;
using System.Runtime.InteropServices;

namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>
/// A small borderless, non-activating top-level window that hosts a single
/// DWM thumbnail. DWM thumbnails composite above the host window's own content
/// and ignore window regions, so rounded corners are achieved with
/// DWMWA_WINDOW_CORNER_PREFERENCE (Win11 DWM corner rounding), which clips the
/// thumbnail at the composition level.
/// </summary>
public sealed class ThumbnailWindow : IDisposable
{
    private const int WM_NCHITTEST = 0x0084;
    private const int HTTRANSPARENT = -1;
    private const int HTCLIENT = 1;
    private const string ClassName = "CedroDockThumbnailWindow";

    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_DONOTROUND = 1;
    private const int DWMWCP_ROUND = 2;
    private const int DWMWCP_ROUNDSMALL = 3;

    private static readonly IntPtr _hInstance = Kernel32.GetModuleHandle(null);

    private static readonly WndProc WndProcImpl = (hwnd, msg, wParam, lParam) =>
    {
        var self = GetInstance(hwnd);
        if (msg == 0x0082) self?.ReleaseResources(); // WM_NCDESTROY, including owner destruction
        if (msg == WM_NCHITTEST)
            return new IntPtr(self is { _inputTransparent: false } ? HTCLIENT : HTTRANSPARENT);
        // Receive the click without stealing foreground rights from the application.
        if (msg == 0x0021) return new IntPtr(3); // WM_MOUSEACTIVATE / MA_NOACTIVATE
        if (self is { _inputTransparent: false })
        {
            switch (msg)
            {
                case (uint)Win32Constants.WM_MOUSEMOVE:
                    self.OnPointerEntered();
                    return IntPtr.Zero;
                case (uint)Win32Constants.WM_MOUSELEAVE:
                    self._pointerInside = false;
                    self._pressed = false;
                    self.PointerExited?.Invoke();
                    return IntPtr.Zero;
                case 0x0201: // WM_LBUTTONDOWN
                    self._pressed = true;
                    return IntPtr.Zero;
                case (uint)Win32Constants.WM_LBUTTONUP:
                    bool pressed = self._pressed;
                    self._pressed = false;
                    int x = (short)(lParam.ToInt64() & 0xffff), y = (short)((lParam.ToInt64() >> 16) & 0xffff);
                    if (pressed && x >= 0 && y >= 0 && x < self._width && y < self._height)
                        self.Clicked?.Invoke();
                    return IntPtr.Zero;
            }
        }
        return User32.DefWindowProc(hwnd, msg, wParam, lParam);
    };

    private static readonly nint WndProcPtr = Marshal.GetFunctionPointerForDelegate(WndProcImpl);

    private readonly IntPtr _hwnd;
    private IntPtr _thumb;
    private int _x, _y, _width, _height;
    private readonly bool _inputTransparent;
    private bool _pointerInside, _pressed, _disposed;

    public Action? Clicked { get; set; }
    public Action? PointerEntered { get; set; }
    public Action? PointerExited { get; set; }

    public IntPtr Handle => _hwnd;

    /// <summary>Current screen rect in physical pixels (updated by ctor and Move).</summary>
    public (int X, int Y, int Width, int Height) ScreenRect => (_x, _y, _width, _height);

    /// <summary>True when the physical screen point is inside this window's rect.</summary>
    public bool ContainsPoint(int x, int y) =>
        x >= _x && x < _x + _width && y >= _y && y < _y + _height;

    static ThumbnailWindow()
    {
        var wc = new WNDCLASS
        {
            lpfnWndProc = WndProcPtr,
            hInstance = _hInstance,
            lpszClassName = ClassName,
            hbrBackground = IntPtr.Zero
        };
        User32.RegisterClass(wc);
    }

    /// <summary>
    /// Creates a thumbnail window for <paramref name="sourceHwnd"/>,
    /// with no DWM border. <paramref name="rounding"/> is the desired corner radius
    /// in pixels (same value the popup rows use): DWM clips the thumbnail at the
    /// nearest supported preset (square, small ~4px or standard ~8px), so very
    /// small dock roundings yield nearly square previews instead of the fixed 8px.
    /// </summary>
    public ThumbnailWindow(IntPtr sourceHwnd, int x, int y, int width, int height, int rounding = 8, bool inputTransparent = false, IntPtr owner = default)
    {
        _inputTransparent = inputTransparent;
        _x = x; _y = y; _width = width; _height = height;
        _hwnd = User32.CreateWindowEx(
            (uint)(Win32Constants.WS_EX_TOOLWINDOW | Win32Constants.WS_EX_NOACTIVATE | (inputTransparent ? 0x20 : 0)),
            ClassName, "",
            (uint)(Win32Constants.WS_POPUP | Win32Constants.WS_VISIBLE),
            x, y, width, height, owner, IntPtr.Zero, _hInstance, IntPtr.Zero);

        if (_hwnd == IntPtr.Zero)
            throw new InvalidOperationException("Failed to create thumbnail window");
        User32.SetWindowLongPtr(_hwnd, Win32Constants.GWLP_USERDATA, GCHandle.ToIntPtr(GCHandle.Alloc(this)));

        int corner = rounding switch
        {
            <= 2 => DWMWCP_DONOTROUND,
            <= 5 => DWMWCP_ROUNDSMALL,
            _ => DWMWCP_ROUND
        };
        DwmThumbnailInterop.SetWindowAttribute(_hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, corner);

        if (!DwmThumbnailInterop.Register(_hwnd, sourceHwnd, out _thumb))
            { Dispose(); throw new InvalidOperationException("Failed to register DWM thumbnail"); }

        var rect = new DwmThumbnailInterop.RECT { Left = 0, Top = 0, Right = width, Bottom = height };
        DwmThumbnailInterop.Update(_thumb, rect);

        User32.SetWindowPos(_hwnd, Win32Constants.HWND_TOPMOST, x, y, width, height, Win32Constants.SWP_NOACTIVATE);
    }

    private static ThumbnailWindow? GetInstance(IntPtr hwnd)
    {
        var pointer = User32.GetWindowLongPtr(hwnd, Win32Constants.GWLP_USERDATA);
        return pointer == IntPtr.Zero ? null : GCHandle.FromIntPtr(pointer).Target as ThumbnailWindow;
    }

    private void OnPointerEntered()
    {
        User32.SetCursor(User32.LoadCursor(IntPtr.Zero, new IntPtr(32649)));
        if (_pointerInside) return;
        _pointerInside = true;
        var tracking = new TRACKMOUSEEVENT { cbSize = (uint)Marshal.SizeOf<TRACKMOUSEEVENT>(),
            dwFlags = Win32Constants.TME_LEAVE, hwndTrack = _hwnd };
        User32.TrackMouseEvent(ref tracking);
        PointerEntered?.Invoke();
    }

    /// <summary>Resizes the host and its DWM destination together; never resizes the source app.</summary>
    public void SetBounds(int x,int y,int width,int height)
    {
        _x=x;_y=y;_width=width;_height=height;
        User32.SetWindowPos(_hwnd,Win32Constants.HWND_TOPMOST,x,y,width,height,Win32Constants.SWP_NOACTIVATE);
        DwmThumbnailInterop.Update(_thumb,new DwmThumbnailInterop.RECT{Right=width,Bottom=height});
    }
    public void Move(int x, int y)
    {
        _x = x; _y = y;
        User32.SetWindowPos(_hwnd, Win32Constants.HWND_TOPMOST, x, y, 0, 0,
            Win32Constants.SWP_NOSIZE | Win32Constants.SWP_NOACTIVATE);
    }

    /// <summary>
    /// Sets the window's per-window alpha (0..255) via layered attributes, used
    /// to fade thumbnails in/out in sync with the popup window.
    /// </summary>
    public void SetOpacity(byte alpha)
    {
        IntPtr exStylePtr = User32.GetWindowLongPtr(_hwnd, Win32Constants.GWL_EXSTYLE);
        int exStyle = exStylePtr.ToInt32();
        if ((exStyle & Win32Constants.WS_EX_LAYERED) == 0)
        {
            User32.SetWindowLongPtr(_hwnd, Win32Constants.GWL_EXSTYLE,
                new IntPtr(exStyle | Win32Constants.WS_EX_LAYERED));
        }
        User32.SetLayeredWindowAttributes(_hwnd, 0, alpha, Win32Constants.LWA_ALPHA);
    }

    public void Dispose()
    {
        if (_disposed) return;
        ReleaseResources();
        if (_hwnd != IntPtr.Zero) User32.DestroyWindow(_hwnd);
    }

    private void ReleaseResources()
    {
        if (_disposed) return;
        _disposed = true;
        if (_thumb != IntPtr.Zero)
        {
            DwmThumbnailInterop.Unregister(_thumb);
            _thumb = IntPtr.Zero;
        }
        if (_hwnd != IntPtr.Zero)
        {
            var pointer = User32.GetWindowLongPtr(_hwnd, Win32Constants.GWLP_USERDATA);
            User32.SetWindowLongPtr(_hwnd, Win32Constants.GWLP_USERDATA, IntPtr.Zero);
            if (pointer != IntPtr.Zero) GCHandle.FromIntPtr(pointer).Free();
        }
    }
}
