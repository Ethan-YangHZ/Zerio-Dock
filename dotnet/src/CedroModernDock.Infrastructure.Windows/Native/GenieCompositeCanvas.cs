using System.Runtime.InteropServices;
using CedroModernDock.Core.Application;
namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>One layered HWND composites the deformed sheet; source app windows are never modified.</summary>
internal sealed class GenieCompositeCanvas:IDisposable
{
    internal sealed class Pixels:IDisposable
    {
        public readonly IntPtr DC,Bits;
        private readonly IntPtr _bitmap,_old;
        public readonly int Width,Height;
        public Pixels(int width,int height)
        {
            Width=width;Height=height;
            if(width<=0||height<=0||(long)width*height>8_000_000)throw new InvalidOperationException("Window image exceeds animation budget.");
            DC=CreateCompatibleDC(IntPtr.Zero);
            var info=new BitmapInfo{Size=40,Width=width,Height=-height,Planes=1,BitCount=32};
            _bitmap=CreateDIBSection(DC,ref info,0,out var bits,IntPtr.Zero,0);Bits=bits;
            if(DC==IntPtr.Zero||_bitmap==IntPtr.Zero){if(_bitmap!=IntPtr.Zero)DeleteObject(_bitmap);if(DC!=IntPtr.Zero)DeleteDC(DC);throw new InvalidOperationException("Window image unavailable.");}
            _old=SelectObject(DC,_bitmap);
        }
        public bool Capture(WindowZoomRect rect)
        {
            var screen=GetDC(IntPtr.Zero);
            try{return screen!=IntPtr.Zero&&BitBlt(DC,0,0,Width,Height,screen,rect.X,rect.Y,0x40CC0020);}
            finally{if(screen!=IntPtr.Zero)ReleaseDC(IntPtr.Zero,screen);}
        }
        // PrintWindow draws at the native origin even when DWM omits invisible
        // borders. Compact the visible rows in place instead of allocating a second DIB.
        public static Pixels? CaptureWindow(IntPtr window, WindowZoomRect frame)
        {
            var dpi = SetThreadDpiAwarenessContext(new IntPtr(-4));
            Pixels? full = null;
            try
            {
                if (!GetWindowRect(window, out var rect)) return null;
                int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
                int x = frame.X - rect.Left, y = frame.Y - rect.Top;
                if (x < 0 || y < 0 || frame.Width <= 0 || frame.Height <= 0 ||
                    (long)x + frame.Width > width || (long)y + frame.Height > height) return null;
                full = new Pixels(width, height);
                if (!PrintWindow(window, full.DC, 2) || !GdiFlush()) return null;
                CompactRows(full.Buffer, width, x, y, frame.Width, frame.Height);
                var result = full;
                full = null; // ownership passes to the capture worker
                return result;
            }
            finally
            {
                full?.Dispose();
                if (dpi != IntPtr.Zero) SetThreadDpiAwarenessContext(dpi);
            }
        }

        internal static void CompactRows(Span<uint> pixels, int stride, int x, int y, int width, int height)
        {
            if (stride == width && x == 0 && y == 0) return;
            // Destination starts no later than source. CopyTo handles row overlap.
            for (int row = 0; row < height; row++)
                pixels.Slice((row + y) * stride + x, width).CopyTo(pixels.Slice(row * width, width));
        }
        public byte[] Freeze(double radius=0,byte[]? reuse=null)
        {
            var bytes=reuse??new byte[Width*Height*4];Marshal.Copy(Bits,bytes,0,bytes.Length);
            WindowGeniePixels.PrepareOpaqueFrame(bytes,Width,Height,radius);
            return bytes;
        }
        public void Load(byte[] data)=>Marshal.Copy(data,0,Bits,data.Length);
        public unsafe Span<uint> Buffer=>new(Bits.ToPointer(),Width*Height);
        public void Dispose(){SelectObject(DC,_old);DeleteObject(_bitmap);DeleteDC(DC);}
    }
    private const string ClassName="NexusGenieCompositeCanvas";
    private static readonly WndProc Callback=(hwnd,msg,w,l)=>msg==0x84?new IntPtr(-1):User32.DefWindowProc(hwnd,msg,w,l);
    static GenieCompositeCanvas()
    {
        var wc=new WNDCLASS{lpfnWndProc=Marshal.GetFunctionPointerForDelegate(Callback),hInstance=Kernel32.GetModuleHandle(null),lpszClassName=ClassName};
        User32.RegisterClass(wc);
    }
    private readonly IntPtr _window;
    private Pixels _canvas;
    private readonly byte[] _source;
    private readonly int _width, _height;
    private WindowZoomRect _bounds;
    private readonly WindowZoomRect _envelope;
    private bool _disposed,_shown;
    public GenieCompositeCanvas(WindowZoomRect source,WindowZoomRect icon,byte[] pixels,WindowZoomRect? textureBounds=null)
    {
        int x=Math.Min(source.X,icon.X),y=Math.Min(source.Y,icon.Y);
        var monitor=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(icon.X,icon.Y)).Bounds;
        x=Math.Min(x,monitor.Left);y=Math.Min(y,monitor.Top);
        _envelope=new(x,y,Math.Max(Math.Max(source.X+source.Width,icon.X+icon.Width),monitor.Right)-x,Math.Max(Math.Max(source.Y+source.Height,icon.Y+icon.Height),monitor.Bottom)-y);
        // Usually a small window only travels across a fraction of the screen.
        // Allow space for a moving dock target and retain the full fallback below.
        const int margin = 64;
        int left = Math.Max(x, Math.Min(source.X, icon.X) - margin);
        int top = Math.Max(y, Math.Min(source.Y, icon.Y) - margin);
        int right = Math.Min(x + _envelope.Width, Math.Max(source.X + source.Width, icon.X + icon.Width) + margin);
        int bottom = Math.Min(y + _envelope.Height, Math.Max(source.Y + source.Height, icon.Y + icon.Height) + margin);
        _bounds = new(left, top, right - left, bottom - top);
        var texture=textureBounds??source;
        _width = texture.Width;
        _height = texture.Height;
        if (_width <= 0 || _height <= 0 || (long)_width * _height > 8_000_000 ||
            pixels.Length != (long)_width * _height * 4)
            throw new InvalidOperationException("Invalid animation texture dimensions.");
        _source = pixels;
        _canvas = new Pixels(_bounds.Width, _bounds.Height);
        _window=User32.CreateWindowEx(0x00080000|0x08000000|0x80|0x20,ClassName,"",0x80000000,_bounds.X,_bounds.Y,_bounds.Width,_bounds.Height,IntPtr.Zero,IntPtr.Zero,Kernel32.GetModuleHandle(null),IntPtr.Zero);
        if(_window==IntPtr.Zero){_canvas.Dispose();throw new InvalidOperationException("Animation surface unavailable.");}
    }
    private ReadOnlySpan<uint> Texture => MemoryMarshal.Cast<byte, uint>(_source.AsSpan());

    public void Draw(WindowGenieGeometry.Mesh sheet)
    {
        if(_disposed)return;
        EnsureSheetFits(sheet);
        WindowGenieRasterizer.Draw(sheet,_bounds,Texture,_width,_height,_canvas.Buffer);
        Present();
    }
    private void EnsureSheetFits(WindowGenieGeometry.Mesh sheet)
    {
        if (_bounds == _envelope) return;
        int start = sheet.Horizontal ? _bounds.Y : _bounds.X;
        int end = start + (sheet.Horizontal ? _bounds.Height : _bounds.Width);
        int left = sheet.Horizontal ? _bounds.X : _bounds.Y;
        int right = left + (sheet.Horizontal ? _bounds.Width : _bounds.Height);
        foreach (var row in sheet.Rows)
        {
            if (row.Axis >= start && row.Axis <= end && row.Left >= left && row.Right <= right)
                continue;
            // Unexpected target movement or Aurora bend. Grow once before drawing,
            // never clip a frame or change the source resolution.
            var expanded = new Pixels(_envelope.Width, _envelope.Height);
            _canvas.Dispose();
            _canvas = expanded;
            _bounds = _envelope;
            break;
        }
    }
    public void DrawUndeformed(WindowZoomRect frame)
    {
        if(_disposed)return;
        var target = _canvas.Buffer;
        target.Clear();
        int x=frame.X-_bounds.X,y=frame.Y-_bounds.Y;
        if(frame.Width==_width && frame.Height==_height && x>=0 && y>=0 &&
           x+_width<=_bounds.Width && y+_height<=_bounds.Height)
        {
            var input = Texture;
            for (int row = 0; row < _height; row++)
                input.Slice(row * _width, _width).CopyTo(target.Slice((row+y)*_bounds.Width+x, _width));
        }
        else DrawScaled(frame, x, y);
        Present();
    }
    // Use the actual visible backing, even at the boundary of the topmost
    // band. Its WS_EX_TOPMOST flag can lag the owner during a shell handoff.
    // Other callers (launchpad and ordinary minimize) retain their old order.
    public IntPtr DockLayer { get; set; }
    internal static IntPtr InsertionPoint(IntPtr dockLayer) =>
        dockLayer != IntPtr.Zero && User32.IsWindow(dockLayer) && User32.IsWindowVisible(dockLayer)
            ? dockLayer : Win32Constants.HWND_TOPMOST;

    // Only the resized terminal frame needs GDI+. Keep the pin local to that draw.
    private unsafe void DrawScaled(WindowZoomRect frame, int x, int y)
    {
        fixed (byte* bits = _source)
        {
            using var texture = new System.Drawing.Bitmap(_width, _height, _width*4,
                System.Drawing.Imaging.PixelFormat.Format32bppPArgb, (IntPtr)bits);
            using var mesh = System.Drawing.Graphics.FromHdc(_canvas.DC);
            mesh.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            mesh.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
            mesh.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            mesh.DrawImage(texture, new System.Drawing.Rectangle(x,y,frame.Width,frame.Height),
                new System.Drawing.Rectangle(0,0,_width,_height),System.Drawing.GraphicsUnit.Pixel);
            mesh.Flush();
        }
    }
    private void Present()
    {
        var blend=new Blend{Alpha=255,Format=1};
        var position=new POINT{X=_bounds.X,Y=_bounds.Y};var origin=new POINT();var dimensions=new Size{Width=_bounds.Width,Height=_bounds.Height};
        if(!UpdateLayeredWindow(_window,IntPtr.Zero,ref position,ref dimensions,_canvas.DC,ref origin,0,ref blend,2))throw new InvalidOperationException("Animation frame could not be presented.");
        if (_shown) return;
        if (!User32.SetWindowPos(_window,InsertionPoint(DockLayer),_bounds.X,_bounds.Y,_bounds.Width,_bounds.Height,
            Win32Constants.SWP_NOACTIVATE | Win32Constants.SWP_SHOWWINDOW))
            throw new InvalidOperationException("Animation surface could not be shown.");
        _shown = true;
    }
    public void Dispose(){if(_disposed)return;_disposed=true;User32.DestroyWindow(_window);_canvas.Dispose();}
    public void EnsureAboveSource()
    {
        if(!_disposed&&_shown)User32.SetWindowPos(_window,InsertionPoint(DockLayer),0,0,0,0,Win32Constants.SWP_NOACTIVATE|0x1u|0x2u);
    }
    [StructLayout(LayoutKind.Sequential)]private struct BitmapInfo{public uint Size;public int Width,Height;public ushort Planes,BitCount;public uint Compression,ImageSize;public int XPels,YPels;public uint Colors,Important;}
    [StructLayout(LayoutKind.Sequential)]private struct Size{public int Width,Height;}
    [StructLayout(LayoutKind.Sequential,Pack=1)]private struct Blend{public byte Operation,Flags,Alpha,Format;}
    [DllImport("gdi32.dll")]private static extern bool GdiFlush();
    [DllImport("gdi32.dll")]private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")]private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")]private static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapInfo info,uint usage,out IntPtr bits,IntPtr section,uint offset);
    [DllImport("gdi32.dll")]private static extern IntPtr SelectObject(IntPtr dc,IntPtr bitmap);
    [DllImport("gdi32.dll")]private static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32.dll")]private static extern bool BitBlt(IntPtr dest,int x,int y,int width,int height,IntPtr source,int sx,int sy,uint operation);
    [DllImport("user32.dll")]private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")]private static extern int ReleaseDC(IntPtr window,IntPtr dc);
    [DllImport("user32.dll")]private static extern bool PrintWindow(IntPtr window,IntPtr dc,uint flags);
    [DllImport("user32.dll")]private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")]private static extern bool GetWindowRect(IntPtr window,out RECT rect);
    [DllImport("user32.dll")]private static extern bool UpdateLayeredWindow(IntPtr window,IntPtr screen,ref POINT position,ref Size size,IntPtr source,ref POINT origin,uint color,ref Blend blend,uint flags);
}
