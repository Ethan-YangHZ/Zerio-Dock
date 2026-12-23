using System.Runtime.InteropServices;

namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>Keeps a non-interactive material window behind its visible UI.</summary>
public sealed class GlassBackdropBehavior : IDisposable
{
    private readonly IntPtr _window, _surface;
    private readonly SubclassProc _procedure;
    private bool _disposed, _repairing, _cloaked;
    private (int X, int Y, int Width, int Height)? _surfaceBounds;

    public GlassBackdropBehavior(IntPtr window, IntPtr surface)
    {
        _window = window; _surface = surface;
        _procedure = HandleMessage;
        if (!Comctl32.SetWindowSubclass(window, _procedure, new UIntPtr(0x474C4153), IntPtr.Zero))
            throw new InvalidOperationException("Glass window subclass could not be installed.");
        if (!Comctl32.SetWindowSubclass(surface, _procedure, new UIntPtr(0x474C4153), IntPtr.Zero))
        {
            Comctl32.RemoveWindowSubclass(window, _procedure, new UIntPtr(0x474C4153));
            throw new InvalidOperationException("Glass surface subclass could not be installed.");
        }
        // This layer follows the Dock timeline; an independent DWM hide fade leaves a glass ghost.
        DwmThumbnailInterop.SetWindowAttribute(window,3,1); // DWMWA_TRANSITIONS_FORCEDISABLED
        long flags = User32.GetWindowLongPtr(window, Win32Constants.GWL_EXSTYLE).ToInt64();
        User32.SetWindowLongPtr(window, Win32Constants.GWL_EXSTYLE,
            new IntPtr(flags | Win32Constants.WS_EX_TOOLWINDOW | Win32Constants.WS_EX_NOACTIVATE | 0x20));
    }

    // Stop the compositor from presenting its retained acrylic frame before
    // Avalonia stops rendering or Windows begins hiding the backing HWND.
    public void SuppressPresentation()
    {
        if (_disposed || _cloaked) return;
        SetCloaked(true);
        // Cloaking and stopping the WinRT renderer use different commit queues.
        // Finish the cloak before Hide can retire the acrylic visual.
        if (_cloaked) DwmFlush();
    }

    [DllImport("dwmapi.dll")] private static extern int DwmFlush();

    private void SetCloaked(bool value)
    {
        if (!_disposed && _cloaked != value &&
            DwmThumbnailInterop.SetWindowAttribute(_window, 13, value ? 1 : 0)) // DWMWA_CLOAK
            _cloaked = value;
    }
    public void SetSurfaceBounds(int offsetX, int offsetY, int width, int height)
    {
        if(_disposed)return;
        _surfaceBounds = (offsetX, offsetY, width, height);
        // Publish the new constraint before any framework size/position setter.
        // One native operation commits the backing layer's complete geometry.
        if(TryGetBounds(out var bounds)&&GetWindowRect(_window,out var actual)&&
            (actual.Left!=bounds.X||actual.Top!=bounds.Y||actual.Right-actual.Left!=width||actual.Bottom-actual.Top!=height))
            User32.SetWindowPos(_window,_surface,bounds.X,bounds.Y,width,height,Win32Constants.SWP_NOACTIVATE);
    }
    private bool TryGetBounds(out WindowPosition position)
    {
        position = default;
        if (_surfaceBounds is not {} bounds || !GetWindowRect(_surface, out var owner)) return false;
        position.X = owner.Left + bounds.X; position.Y = owner.Top + bounds.Y;
        position.Width = bounds.Width; position.Height = bounds.Height;
        return true;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    private IntPtr HandleMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam,
        UIntPtr id, IntPtr data)
    {
        if (window == _surface)
        {
            var result = Comctl32.DefSubclassProc(window, message, wParam, lParam);
            if (message == 0x0047 && !_disposed && !_repairing) // WM_WINDOWPOSCHANGED
            {
                long surfaceStyle = User32.GetWindowLongPtr(_surface, Win32Constants.GWL_EXSTYLE).ToInt64();
                long materialStyle = User32.GetWindowLongPtr(_window, Win32Constants.GWL_EXSTYLE).ToInt64();
                bool positioned = !TryGetBounds(out var bounds) || GetWindowRect(_window, out var material) &&
                    material.Left == bounds.X && material.Top == bounds.Y && material.Right - material.Left == bounds.Width && material.Bottom - material.Top == bounds.Height;
                if (positioned && User32.GetWindow(_window, 3) == _surface &&
                    ((surfaceStyle ^ materialStyle) & Win32Constants.WS_EX_TOPMOST) == 0)
                    return result;
                _repairing = true;
                try
                {
                    User32.SetWindowPos(_window, _surface, 0, 0, 0, 0,
                        Win32Constants.SWP_NOMOVE | Win32Constants.SWP_NOSIZE | Win32Constants.SWP_NOACTIVATE);
                }
                finally { _repairing = false; }
            }
            return result;
        }
        if (message == 0x0018) // WM_SHOWWINDOW
        {
            if (wParam == IntPtr.Zero) SuppressPresentation();
            var result = Comctl32.DefSubclassProc(window, message, wParam, lParam);
            if (wParam != IntPtr.Zero) SetCloaked(false);
            return result;
        }
        if (message == 0x0084) return new IntPtr(-1); // HTTRANSPARENT
        if (message == 0x0021) return new IntPtr(3); // MA_NOACTIVATE
        if (message == 0x0046 && lParam != IntPtr.Zero) // WM_WINDOWPOSCHANGING
        {
            // Constrain the pending operation before it reaches the compositor.
            // An asynchronous repair leaves a frame of acrylic above the icons.
            var position = Marshal.PtrToStructure<WindowPosition>(lParam);
            if ((position.Flags & 0x0080) != 0) SuppressPresentation(); // SWP_HIDEWINDOW
            // Resize/restore may submit stale normal bounds, even while hidden.
            // Constrain the pending geometry before it reaches the compositor.
            if (TryGetBounds(out var bounds))
            {
                position.X = bounds.X; position.Y = bounds.Y;
                position.Width = bounds.Width; position.Height = bounds.Height;
                position.Flags &= ~0x0003u; // SWP_NOMOVE | SWP_NOSIZE
            }
            position.InsertAfter = _surface;
            position.Flags &= ~0x0004u; // SWP_NOZORDER
            Marshal.StructureToPtr(position, lParam, false);
            return IntPtr.Zero;
        }
        if (message == 0x0047 && lParam != IntPtr.Zero) // SWP_SHOWWINDOW can bypass WM_SHOWWINDOW.
        {
            var result = Comctl32.DefSubclassProc(window, message, wParam, lParam);
            var position = Marshal.PtrToStructure<WindowPosition>(lParam);
            if ((position.Flags & 0x0040) != 0) SetCloaked(false);
            return result;
        }
        return Comctl32.DefSubclassProc(window, message, wParam, lParam);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPosition
    {
        public IntPtr Window, InsertAfter;
        public int X, Y, Width, Height;
        public uint Flags;
    }

    public void Dispose()
    {
        if (_disposed) return;
        SetCloaked(false);
        _disposed = true;
        Comctl32.RemoveWindowSubclass(_window, _procedure, new UIntPtr(0x474C4153));
        Comctl32.RemoveWindowSubclass(_surface, _procedure, new UIntPtr(0x474C4153));
    }
}
