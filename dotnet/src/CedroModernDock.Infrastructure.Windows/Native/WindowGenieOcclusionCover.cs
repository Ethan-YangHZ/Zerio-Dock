using System.Runtime.InteropServices;
using CedroModernDock.Core.Application;
namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>A single immutable desktop patch protecting the native window during a Genie restore.
/// Owns its window; a crash cannot leave another application's window hidden.</summary>
public sealed class WindowGenieOcclusionCover:IDisposable
{
    private const string ClassName="ZerioGenieColdRestoreCover";
    private static readonly WndProc Callback=(h,m,w,l)=>m==0x84?new IntPtr(-1):User32.DefWindowProc(h,m,w,l);
    private readonly GenieCompositeCanvas.Pixels _pixels;
    private IntPtr _window;
    static WindowGenieOcclusionCover()
    {
        var cls=new WNDCLASS{lpfnWndProc=Marshal.GetFunctionPointerForDelegate(Callback),hInstance=Kernel32.GetModuleHandle(null),lpszClassName=ClassName};
        User32.RegisterClass(cls);
    }
    private WindowGenieOcclusionCover(WindowZoomRect bounds,WindowZoomRect? dock,IntPtr below)
    {
        _pixels=new(bounds.Width,bounds.Height);
        try
        {
            if(!_pixels.Capture(bounds))throw new InvalidOperationException("Cold restore background unavailable.");
            _window=User32.CreateWindowEx(0x00080000|0x08000000|0x80|0x20|0x8,ClassName,"",0x80000000,bounds.X,bounds.Y,bounds.Width,bounds.Height,IntPtr.Zero,IntPtr.Zero,Kernel32.GetModuleHandle(null),IntPtr.Zero);
            if(_window==IntPtr.Zero)throw new InvalidOperationException("Cold restore cover unavailable.");
            // The cold snapshot contains the Dock itself. Keep the cover opaque
            // underneath it. A hole exposes the real restored window immediately,
            // while an unmodified capture leaves a second, frozen row of icons.
            if (dock is {} bar)
            {
                GdiFlush();
                ExtendAdjacentBackground(_pixels.Buffer, bounds, bar);
            }
            var at=new POINT{X=bounds.X,Y=bounds.Y};var origin=new POINT();var size=new Size{Width=bounds.Width,Height=bounds.Height};
            // The patch is opaque. Ignore the undefined alpha in a desktop GDI copy.
            var blend=new Blend{Alpha=255};
            if(!UpdateLayeredWindow(_window,IntPtr.Zero,ref at,ref size,_pixels.DC,ref origin,0,ref blend,2))throw new InvalidOperationException("Cold restore cover could not be committed.");
            if (!User32.SetWindowPos(_window,GenieCompositeCanvas.InsertionPoint(below),0,0,0,0,
                Win32Constants.SWP_NOACTIVATE | Win32Constants.SWP_NOSIZE | Win32Constants.SWP_NOMOVE | Win32Constants.SWP_SHOWWINDOW))
                throw new InvalidOperationException("Cold restore cover ordering unavailable.");
        }
        catch{if(_window!=IntPtr.Zero)User32.DestroyWindow(_window);_pixels.Dispose();throw;}
    }
    public static WindowGenieOcclusionCover? Create(WindowZoomRect bounds,WindowZoomRect? dock=null,IntPtr below=default)
    {
        try{return new(bounds,dock,below);}catch(InvalidOperationException){return null;}
    }
    public void Dispose(){if(_window==IntPtr.Zero)return;User32.DestroyWindow(_window);_window=IntPtr.Zero;_pixels.Dispose();}
    [StructLayout(LayoutKind.Sequential)]private struct Size{public int Width,Height;}
    [StructLayout(LayoutKind.Sequential,Pack=1)]private struct Blend{public byte Operation,Flags,Alpha,Format;}
    [DllImport("user32.dll")]private static extern bool UpdateLayeredWindow(IntPtr window,IntPtr screen,ref POINT position,ref Size size,IntPtr source,ref POINT origin,uint color,ref Blend blend,uint flags);
    [DllImport("gdi32.dll")]private static extern bool GdiFlush();

    // Cold start only, before the first usable image of the source exists.
    // Extend the nearest unobstructed scanline into the glass footprint once.
    // Coordinates are physical pixels and the monitor may have a negative origin.
    internal static void ExtendAdjacentBackground(Span<uint> pixels, WindowZoomRect bounds, WindowZoomRect bar)
    {
        int left = Math.Max(0, bar.X - bounds.X), top = Math.Max(0, bar.Y - bounds.Y);
        int right = Math.Min(bounds.Width, bar.X + bar.Width - bounds.X);
        int bottom = Math.Min(bounds.Height, bar.Y + bar.Height - bounds.Y);
        if (left >= right || top >= bottom) return;
        int row = top >= bounds.Height - bottom ? top - 1 : bottom;
        if (row < 0 || row >= bounds.Height) return;
        var strip = pixels.Slice(row * bounds.Width + left, right - left);
        for (int y = top; y < bottom; y++)
            strip.CopyTo(pixels.Slice(y * bounds.Width + left, right - left));
    }
}
