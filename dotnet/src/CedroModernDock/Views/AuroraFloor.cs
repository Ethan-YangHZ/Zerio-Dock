using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.Platform;
using Avalonia.VisualTree;
using CedroModernDock.Core.Application;
using CedroModernDock.ViewModels;
using SkiaSharp;

namespace CedroModernDock.Views;

/// <summary>Live DWM blur underneath, refracted wallpaper and contrast marks above.
/// Only the wallpaper file is read. No screen or application pixels are captured.</summary>
public sealed class AuroraFloor : Control
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SystemParametersInfo(uint action, uint length, StringBuilder path, uint flags);
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromSeconds(8) };
    private Bitmap? _texture;
    private (string Path, long Modified) _loaded;
    private bool _loading;
    private int _revision;

    private void ReleaseWallpaper()
    {
        if (!_watch.IsEnabled && _texture == null) return;
        ++_revision;
        _watch.Stop();
        _texture?.Dispose();
        _texture = null;
        _loaded = default;
    }
    private Rect _floor;
    private double _radius, _lens, _alpha;
    private bool _vertical, _far;
    private readonly List<(double Center, bool Divider)> _marks = new();
    private static readonly IBrush Ink = new SolidColorBrush(Color.Parse("#D2111216"));
    private static readonly IBrush Hairline = new SolidColorBrush(Color.Parse("#65212428"));
    private static readonly IPen Glint = new Pen(new SolidColorBrush(Color.Parse("#78FFFFFF")), .8);
    private static readonly IPen Inner = new Pen(new SolidColorBrush(Color.Parse("#280D1520")), 1);

    public AuroraFloor()
    {
        _watch.Tick += (_, _) => Reload();
        DetachedFromVisualTree += (_, _) => ReleaseWallpaper();
    }

    private async void Reload()
    {
        if (_loading || !OperatingSystem.IsWindows()) return;
        _loading = true;
        int revision = _revision;
        try
        {
            var previous = _loaded;
            var result = await Task.Run(() =>
            {
                var path = new StringBuilder(1024);
                if (!SystemParametersInfo(0x73,1024,path,0)) return default;
                var file = new FileInfo(path.ToString());
                if (!file.Exists || file.Length > 64_000_000 || file.FullName.StartsWith(@"\\"))
                    return default;
                var key = (file.FullName, file.LastWriteTimeUtc.Ticks);
                if (key == previous) return (key, (Bitmap?)null);
                using var codec = SKCodec.Create(file.FullName);
                if (codec == null || (long)codec.Info.Width * codec.Info.Height > 48_000_000) return default;
                var dims = codec.GetScaledDimensions(Math.Min(1f, 800f / Math.Max(1,codec.Info.Width)));
                using var src = SKBitmap.Decode(codec,new SKImageInfo(dims.Width,dims.Height));
                if (src == null) return default;
                int h = Math.Clamp(640 * src.Height / src.Width, 80, 1200);
                using var small = new SKBitmap(640,h,SKColorType.Bgra8888,SKAlphaType.Premul);
                using var canvas = new SKCanvas(small);
                using var filter = SKImageFilter.CreateBlur(2.6f,2.6f,SKShaderTileMode.Clamp);
                using var paint = new SKPaint { ImageFilter = filter };
                canvas.DrawBitmap(src,new SKRect(0,0,640,h),paint);
                canvas.Flush();
                // Avalonia copies the premultiplied BGRA rows before the SKBitmap
                // is released. No intermediate PNG, encoded buffer or second decode.
                return (key, new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul,
                    small.GetPixels(), new PixelSize(640,h), new Vector(96,96), small.RowBytes));
            });
            if (!_watch.IsEnabled || revision != _revision || result.Item1 == previous)
            {
                result.Item2?.Dispose();
                return;
            }
            var next = result.Item2;
            _texture?.Dispose();
            _texture = next;
            _loaded = result.Item1;
            InvalidateVisual();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            if (revision != _revision) return;
            // A solid wallpaper, slideshow race or inaccessible path can use DWM alone.
            _texture?.Dispose(); _texture = null; _loaded = default; InvalidateVisual();
        }
        finally
        {
            _loading = false;
            if (revision != _revision && _watch.IsEnabled) Reload();
        }
    }

    internal void Sync(Rect bounds, MainWindowViewModel vm, bool vertical, bool far, double strain)
    {
        IsVisible = true;
        _floor = bounds; _vertical = vertical; _far = far;
        _radius = Math.Min(vm.DockCornerRadius.TopLeft, Math.Min(bounds.Height,bounds.Width)/2);
        _lens = vm.AuroraOptions.Lens * .01 * (1 + .25 * strain);
        _alpha = (100 - vm.AuroraOptions.Transparency) * .01;
        if (_lens <= 0 || _alpha <= 0) ReleaseWallpaper();
        else if (!_watch.IsEnabled) { _watch.Start(); Reload(); }
        _marks.Clear();
        InvalidateVisual();
    }

    internal void Mark(double center, bool divider) => _marks.Add((center,divider));

    private void DrawRefraction(DrawingContext dc, Bitmap texture)
    {
        if (TopLevel.GetTopLevel(this) is not Window host ||
            host.Screens.ScreenFromWindow(host) is not { } screen) return;
        var point = this.PointToScreen(_floor.Position);
        var monitor = screen.Bounds;
        double scale = Math.Max(monitor.Width / texture.Size.Width, monitor.Height / texture.Size.Height);
        double unit = host.RenderScaling / scale;
        double x0 = (point.X - monitor.X + (texture.Size.Width * scale - monitor.Width)/2) / scale;
        double y0 = (point.Y - monitor.Y + (texture.Size.Height * scale - monitor.Height)/2) / scale;
        // A continuous nine-slice map compresses the rim and expands the center.
        // Recompute UVs from screen coordinates while the two ends move.
        double w = _floor.Width, h = _floor.Height;
        double rim = Math.Min(9, Math.Min(w,h)*.18), inner = rim * (1 + _lens * .8);
        Span<double> x = stackalloc double[]{0,rim,w-rim,w};
        Span<double> y = stackalloc double[]{0,rim,h-rim,h};
        Span<double> u = stackalloc double[]{0,inner,w-inner,w};
        Span<double> v = stackalloc double[]{0,inner,h-inner,h};
        using var opacity = dc.PushOpacity(Math.Min(.58, _alpha * 1.25) * Math.Min(1,_lens*1.6));
        for (int i=0;i<3;i++)
        for (int j=0;j<3;j++)
        {
            var source = new Rect(x0 + u[i]*unit,y0 + v[j]*unit,(u[i+1]-u[i])*unit,(v[j+1]-v[j])*unit);
            var dest = new Rect(_floor.X+x[i],_floor.Y+y[j],x[i+1]-x[i],y[j+1]-y[j]);
            dc.DrawImage(texture,source,dest);
        }
    }

    public override void Render(DrawingContext dc)
    {
        if (_floor.Width < 3 || _floor.Height < 3 || DataContext is not MainWindowViewModel vm) return;
        using var clip = dc.PushClip(new RoundedRect(_floor,_radius));
        if (_alpha > 0)
        {
            if (_texture != null && _lens > 0) DrawRefraction(dc,_texture);
            dc.DrawRectangle(null,Inner,_floor.Deflate(1.3),_radius,_radius);
            dc.DrawRectangle(null,Glint,_floor.Deflate(.5),_radius,_radius);
        }
        double diameter = AuroraMotion.Dot(vm.IconsSize) * vm.DisplayScale;
        double inset = Math.Max(3,vm.DisplayMargin.Left * .38);
        foreach (var (center,divider) in _marks)
        {
            if (divider)
            {
                var line = _vertical ? new Rect(_floor.Left+8,center-.5,Math.Max(1,_floor.Width-16),1)
                    : new Rect(center-.5,_floor.Top+8,1,Math.Max(1,_floor.Height-16));
                dc.FillRectangle(Hairline,line);
                continue;
            }
            var pt = _vertical ? new Point(_far ? _floor.Right-inset : _floor.Left+inset,center)
                : new Point(center,_far ? _floor.Bottom-inset : _floor.Top+inset);
            dc.DrawEllipse(Ink,Glint,pt,diameter/2,diameter/2);
        }
    }
}
