using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using CedroModernDock.Infrastructure.Windows.Native;

namespace CedroModernDock.Views;

/// <summary>A clipped compositor backdrop behind one surface, leaving icon animation space transparent.</summary>
public sealed partial class GlassSurface : IDisposable
{
    private readonly Window _owner;
    private readonly Border _surface;
    private readonly Func<int> _transparency;
    private readonly bool _isDock;
    private int _lastTransparency=-1;
    private readonly IBrush? _originalEdge;
    private readonly BoxShadows _originalShadow;
    private readonly Thickness _originalEdgeThickness;
    private bool IsBrowser => _owner is LaunchpadWindow;
    private IBrush FallbackBrush => IsBrowser ? GlassTheme.LaunchpadFallback : _isDock ? GlassTheme.AuroraFallbackBrush : GlassTheme.FallbackBrush;
    private Window? _backdrop;
    private GlassBackdropBehavior? _behavior;
    private bool _disposed, _syncing, _failed;
    private (int X, int Y, int Width, int Height, int Radius) _clip;
    public bool IsEnabled { get; private set; }
    public bool IsPresentationVisible { get; private set; } = true;
    internal IntPtr BackdropHandle=>_backdrop?.IsVisible==true?_backdrop.TryGetPlatformHandle()?.Handle??IntPtr.Zero:IntPtr.Zero;

    public GlassSurface(Window owner, Border surface, Func<int>? transparency=null, bool isDock=false)
    {
        _owner = owner; _surface = surface; _transparency=transparency??(()=>25);
        _isDock = isDock;
        _originalEdge = surface.BorderBrush; _originalShadow = surface.BoxShadow;
        _originalEdgeThickness=surface.BorderThickness;
        owner.LayoutUpdated += OnLayout;
        owner.PositionChanged += OnPosition;
        owner.PropertyChanged += OnOwnerProperty;
        owner.Closed += OnClosed;
    }

    public void SetEnabled(bool enabled)
    {
        IsEnabled=enabled;
        _surface.BorderBrush=enabled?GlassTheme.EdgeBrush:_originalEdge;
        _surface.BoxShadow=enabled?GlassTheme.Shadow:_originalShadow;
        _surface.BorderThickness=enabled?new Thickness(1):_originalEdgeThickness;
        _lastTransparency = -1;
        Refresh();
    }
    internal void EnableDockMaterial()=>SetEnabled(true);

    public void SetPresentationVisible(bool visible)
    {
        if (_disposed) return;
        IsPresentationVisible = visible;
        // Also synchronize when visibility is unchanged: the owner may have
        // just completed a native slide after its position notification ran.
        Refresh();
    }

    public void Refresh()
    {
        if (_disposed || _syncing) return;
        _syncing = true;
        try
        {
            int transparency=Math.Clamp(_transparency(),0,100);
            if (IsEnabled && _lastTransparency != transparency)
            {
                if (_lastTransparency < 0)
                {
                    _surface.BorderBrush = IsBrowser ? _originalEdge : _isDock ? GlassTheme.AuroraEdgeBrush : GlassTheme.EdgeBrush;
                    _surface.BoxShadow = IsBrowser ? GlassTheme.LaunchpadShadow : _isDock ? GlassTheme.AuroraShadow : GlassTheme.Shadow;
                }
                _lastTransparency=transparency;
                if (_backdrop is not null) _backdrop.TransparencyBackgroundFallback = FallbackBrush;
                _surface.SetCurrentValue(Border.BackgroundProperty,
                    _failed && transparency < 100 ? FallbackBrush : IsBrowser ? GlassTheme.LaunchpadBrush : GlassTheme.SurfaceBrush(transparency, _isDock));
            }
            if(transparency==100){HideBackdrop();return;}
            if (!IsEnabled || !IsPresentationVisible || !_owner.IsVisible || _owner.Opacity <= 0 || _owner.WindowState == WindowState.Minimized)
            { HideBackdrop(); return; }
            if (_failed || _surface.Bounds.Width <= 0 || _surface.Bounds.Height <= 0 ||
                _owner.TryGetPlatformHandle() is not { HandleDescriptor: "HWND" } ownerHandle) return;
            if (_backdrop == null)
            {
                _backdrop = new Window
                {
                    Title = "Zerio Dock glass backdrop", ShowActivated = false, ShowInTaskbar = false,
                    CanResize = false, SystemDecorations = SystemDecorations.None, Background = Brushes.Transparent,
                    TransparencyLevelHint = new[] { WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.Transparent },
                    TransparencyBackgroundFallback = FallbackBrush,
                    Topmost = false, IsHitTestVisible = false
                };
                _backdrop.ExcludeFromTaskSwitcher();
                _backdrop.PropertyChanged += (_, e) =>
                {
                    if (e.Property == TopLevel.ActualTransparencyLevelProperty) ApplyFallback();
                };
            }
            var surfacePoint = _surface.PointToScreen(default);
            if (_backdrop.TryGetPlatformHandle() is not { } handle) return;
            _behavior ??= new GlassBackdropBehavior(handle.Handle, ownerHandle.Handle);
            // Keep the native acrylic clip aligned with the animated browser, not its layout slot.
            var scale = IsBrowser && _surface.RenderTransform is ScaleTransform transform ? transform : null;
            int width = (int)Math.Ceiling(_surface.Bounds.Width * _owner.RenderScaling * (scale?.ScaleX ?? 1));
            int height = (int)Math.Ceiling(_surface.Bounds.Height * _owner.RenderScaling * (scale?.ScaleY ?? 1));
            int radius = (int)Math.Round(_surface.CornerRadius.TopLeft * _owner.RenderScaling * (scale?.ScaleX ?? 1));
            var backing=BackingBounds(_owner,new PixelRect(surfacePoint,new PixelSize(width,height)));
            var point=backing.Position;
            var ownerPoint=_owner.PointToScreen(default);
            _behavior.SetSurfaceBounds(point.X-ownerPoint.X,point.Y-ownerPoint.Y,backing.Width,backing.Height);
            if (_backdrop.Position != point) _backdrop.Position = point;
            _backdrop.Width = backing.Width / _owner.RenderScaling;
            _backdrop.Height = backing.Height / _owner.RenderScaling;
            _backdrop.Opacity = _owner.Opacity * (_isDock
                ? Math.Min(1, (100-transparency)/38d) : 1-transparency/100d);
            int clipX=surfacePoint.X-point.X,clipY=surfacePoint.Y-point.Y;
            UpdateBackdropClip(handle.Handle,clipX,clipY,width,height,radius);
            // Install input/order constraints and clip before the first visible frame.
            if (!_backdrop.IsVisible) _backdrop.Show();
            if (_backdrop.Position != point) _backdrop.Position = point;
            // No owner relationship: owned windows are always above their owner.
            // Insert this click-through backing window immediately below the real UI.
            GetWindowRect(handle.Handle, out var rect);
            if (rect.Left != point.X || rect.Top != point.Y || rect.Right - rect.Left != backing.Width || rect.Bottom - rect.Top != backing.Height ||
                GetWindow(handle.Handle, 3) != ownerHandle.Handle) // GW_HWNDPREV
                User32.SetWindowPos(handle.Handle, ownerHandle.Handle, point.X, point.Y, backing.Width, backing.Height, Win32Constants.SWP_NOACTIVATE);
            ApplyFallback();

        }
        catch (Exception error)
        {
            _failed = true;
            HideBackdrop();
            _surface.SetCurrentValue(Border.BackgroundProperty, FallbackBrush);
            CrashLogger.Log($"GLASS BACKDROP FALLBACK: {error}");
        }
        finally { _syncing = false; }
    }

    private void UpdateBackdropClip(IntPtr handle,int x,int y,int width,int height,int radius)
    {
        var desired=(x,y,width,height,radius);
        if(_clip==desired)return;
        var region=CreateRoundRectRgn(x,y,x+width+1,y+height+1,radius*2,radius*2);
        if(region==IntPtr.Zero)throw new InvalidOperationException("Glass clipping region could not be created.");
        if(User32.SetWindowRgn(handle,region,false)==0){DeleteObject(region);throw new InvalidOperationException("Glass clipping region could not be applied.");}
        _clip=desired;
    }

    internal static PixelRect BackingBounds(Window owner,PixelRect surface)
    {
        // The Dock's acrylic swapchain follows the same stable render host.
        // Only its rounded region changes during reflow; other glass windows
        // keep their existing surface-sized backing.
        return owner is MainWindow or LaunchpadWindow?new PixelRect(owner.PointToScreen(default),
            new PixelSize((int)Math.Ceiling(owner.ClientSize.Width*owner.RenderScaling),(int)Math.Ceiling(owner.ClientSize.Height*owner.RenderScaling))):surface;
    }

    private void HideBackdrop()
    {
        // Cloak before Window.Hide stops its renderer: a DWM transition flag
        // alone does not suppress a retained DirectComposition acrylic visual.
        _behavior?.SuppressPresentation();
        _backdrop?.Hide();
    }
    private void ApplyFallback()
    {
        if (_backdrop == null) return;
        bool blur = _backdrop.ActualTransparencyLevel == WindowTransparencyLevel.AcrylicBlur ||
                    _backdrop.ActualTransparencyLevel == WindowTransparencyLevel.Blur;
        _backdrop.Background = blur ? Brushes.Transparent : FallbackBrush;
    }
    private void OnLayout(object? sender, EventArgs e) => Refresh();
    private void OnPosition(object? sender, PixelPointEventArgs e) => Refresh();
    private void OnOwnerProperty(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Visual.IsVisibleProperty || e.Property == Visual.OpacityProperty || e.Property == Window.WindowStateProperty)
            Refresh();
    }
    private void OnClosed(object? sender, EventArgs e) => Dispose();

    internal void ReleaseHiddenBackdrop()
    {
        if (_disposed || _isDock || _owner.IsVisible || _backdrop == null) return;
        ReleaseBackdrop();
    }

    private void ReleaseBackdrop()
    {
        _behavior?.Dispose();
        _behavior = null;
        var previous = _backdrop;
        _backdrop = null;
        _clip = default;
        previous?.Close();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _owner.LayoutUpdated -= OnLayout; _owner.PositionChanged -= OnPosition;
        _owner.PropertyChanged -= OnOwnerProperty; _owner.Closed -= OnClosed;
        ReleaseBackdrop();
    }
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr value);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
}
