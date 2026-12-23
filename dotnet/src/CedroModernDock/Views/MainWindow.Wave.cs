using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
namespace CedroModernDock.Views;
public partial class MainWindow
{
    private sealed class WaveIcon(Control control, Rect bounds, bool icon)
    {
        public readonly Control Control=control;
        public Rect Bounds=bounds;
        public readonly bool IsIcon=icon;
        public readonly ScaleTransform Scale=new(1,1);
        public readonly TranslateTransform Shift=new();
        public readonly MatrixTransform LayoutShift=new();
        public double CurrentScale=1,CurrentOffset;
    }
    private WaveIcon[] _waveIcons=Array.Empty<WaveIcon>();
    private double[] _waveScales=Array.Empty<double>(),_waveWidths=Array.Empty<double>(),_waveOffsets=Array.Empty<double>();
    private bool _waveInside,_wavePending,_waveDirty=true,_waveGeometryQueued,_waveGeometryVertical;
    private int _waveGeneration;
    private double _waveMouse,_waveIntensity;
    private readonly Stopwatch _waveClock=Stopwatch.StartNew();
    private double _waveTransitionStart,_waveTransitionFrom,_waveTransitionTarget,_waveTransitionDuration;
    private double _waveBaseSize=48,_waveCenter,_waveFit=1;
    private Thickness _wavePadding;
    private double PeakScale => AuroraOptions.MagnificationPercent / 100d;
    private double AuroraPitch => Math.Max(1, (DataContext as MainWindowViewModel) is { } vm ? vm.DisplayIconSize + vm.DisplaySpacing : 64);
    private AuroraMotion.Lens AuroraLens => new(_waveCenter, AuroraPitch, (PeakScale - 1) * _waveIntensity * _waveFit);
    public bool WaveFramePending=>_wavePending;
    private bool WaveAllowed=>AuroraOptions.MagnificationEnabled&&!_systemReduceMotion&&!_dockClosed&&!_sorting&&!_externalDrag&&_openMenus==0
        &&VisibilityState is not (DockVisibilityState.Hidden or DockVisibilityState.Hiding or DockVisibilityState.Showing);
    private bool WaveVertical=>(DataContext as MainWindowViewModel)?.IsVerticalDock==true;
    private void InitializeWave()
    {
        LayoutUpdated+=(_,_)=>UpdateWaveSurface();
        AddHandler(PointerMovedEvent,OnWaveMoved,RoutingStrategies.Bubble,true);
        PointerEntered+=OnWaveMoved;
        PointerExited+=(_,_)=>{_waveInside=false;QueueWaveFrame();};
        Closed+=(_,_)=>{ResetWave();foreach(var icon in _waveIcons)icon.Control.PropertyChanged-=OnWaveControlChanged;};
        if(this.FindControl<ScrollViewer>("DockViewport") is {} viewport)viewport.ScrollChanged+=(_,args)=>
        {
            // Extent changes also raise ScrollChanged. Only a real scroll needs
            // to suspend hover; refreshing content must preserve magnification.
            if(args.OffsetDelta!=default)ResetWave();
            _waveDirty=true;if(_waveInside)QueueWaveFrame();
        };
    }
    private void OnWaveMoved(object? sender,PointerEventArgs args)
    {
        if(!WaveAllowed){ResetWave();return;}
        var point=args.GetPosition(this);
        // The transparent native window reserves rendering room above/beside
        // the bar. Only the visible rounded surface may start magnification.
        var surface=this.FindControl<Border>("DockSurface");
        bool overExpandedIcon = _waveInside && _waveIcons.Any(icon =>
            icon.IsIcon && icon.Control.IsEffectivelyVisible && icon.Control.TransformToVisual(this) is { } transform
            && new Rect(icon.Control.Bounds.Size).TransformToAABB(transform).Contains(point));
        if(surface==null||!new RoundedRect(surface.Bounds,surface.CornerRadius).ContainsExclusive(point) && !overExpandedIcon)
        {
            if(_waveInside){_waveInside=false;QueueWaveFrame();}
            return;
        }
        _waveInside=true;_waveMouse=WaveVertical?point.Y:point.X;
        QueueWaveFrame();
    }
    private void ConfigureWaveLayout()
    {
        _waveDirty=true;
        var bar=this.FindControl<Border>("DockBar");if(bar==null)return;
        bar.Padding=default;
        _wavePadding = WavePaddingAtScale((DataContext as MainWindowViewModel)?.DisplayScale ?? 1);
        bar.Margin=_wavePadding;
    }

    private Thickness WavePaddingAtScale(double displayScale)
    {
        double size=(DataContext as MainWindowViewModel)?.IconsSize??48;
        double pitch = size + AuroraOptions.Gap;
        double side = AuroraOptions.MagnificationEnabled ? new AuroraMotion.Lens(0, pitch, PeakScale - 1).Amplitude + 4 : 0;
        double scale = AuroraOptions.MagnificationEnabled ? PeakScale : 1;
        double extra = 70 + size * (scale - 1) + size * scale * AuroraOptions.BounceHeight / 100d;
        if (WaveVertical && AuroraOptions.HoverLabelsEnabled) extra = Math.Max(extra, 300);
        extra=Math.Ceiling(extra*displayScale); side=Math.Ceiling(side*displayScale);
        // Reserve animation room in the transparent window, not in the resting
        // background. The independent surface follows the rendered icons.
        var dock=_appServices?.DockService.GetDock();
        Thickness padding=WaveVertical
            ? (dock?.HorizontalAnchor==DockHorizontalAnchor.RIGHT?new(extra,side,0,side):new(0,side,extra,side))
            : (dock?.BottomFlush==true||dock?.VerticalAnchor==DockVerticalAnchor.DOWN?new(side,extra,side,0):new(side,0,side,extra));
        // Centered docks reserve equal transparent room on both sides so their
        // window center and visible background center remain the same anchor.
        if(WaveVertical&&dock?.HorizontalAnchor==DockHorizontalAnchor.MIDDLE)
            padding=new(extra,side,extra,side);
        else if(!WaveVertical&&dock?.BottomFlush!=true&&dock?.VerticalAnchor==DockVerticalAnchor.MIDDLE)
            padding=new(side,extra,side,extra);
        return padding;
    }
    private Rect WaveStableBounds(Control control)
    {
        // Translate from the parent to exclude this control's own wave transform.
        var parent=control.GetVisualParent();
        var origin=parent?.TranslatePoint(control.Bounds.Position,this)??control.Bounds.Position;
        return new(origin,control.Bounds.Size);
    }
    private void RebuildWaveGeometry()
    {
        // Re-measuring an indicator or refreshing settings must not collapse
        // an active hover. Retain each control's current transform and interpolate
        // toward its new target; only removed controls lose their wave state.
        if(_waveGeometryVertical!=WaveVertical)ResetWave();
        _waveGeometryVertical=WaveVertical;
        var previous=_waveIcons.ToDictionary(icon=>icon.Control);
        var bar=this.FindControl<Border>("DockBar");if(bar==null)return;
        var controls=bar.GetVisualDescendants().OfType<Control>()
            .Where(control=>control is Button button&&(button.Name=="LaunchpadButton"||button.DataContext is DockItemViewModel or RunningAppViewModel)
                ||control.Name is "WaveSeparatorHorizontal" or "WaveSeparatorVertical" or "RightSeparatorHorizontal" or "RightSeparatorVertical")
            .Where(control=>control.IsEffectivelyVisible&&control.Bounds.Width>0&&control.Bounds.Height>0)
            .Select(control=>
            {
                if(previous.TryGetValue(control,out var existing)){existing.Bounds=WaveStableBounds(control);return existing;}
                return new WaveIcon(control,WaveStableBounds(control),control is Button);
            })
            .OrderBy(icon=>WaveVertical?icon.Bounds.Center.Y:icon.Bounds.Center.X).ToArray();
        foreach(var old in _waveIcons.Where(old=>!controls.Contains(old)))
        {
            old.Control.PropertyChanged-=OnWaveControlChanged;
            old.Scale.ScaleX=old.Scale.ScaleY=1;old.Shift.X=old.Shift.Y=0;
            old.LayoutShift.Matrix=Matrix.Identity;
        }
        _waveIcons=controls;
        foreach(var icon in controls)
        {
            // The Dock owns this transform's timeline. A theme transition would
            // interpolate it a second time and lag behind the native thumbnails.
            icon.Control.Transitions=null;
            if(!previous.ContainsKey(icon.Control))icon.Control.PropertyChanged+=OnWaveControlChanged;
            if(icon.Control.RenderTransform is not TransformGroup current||!current.Children.Contains(icon.LayoutShift))
            {
                var transforms=new TransformGroup();transforms.Children.Add(icon.Scale);transforms.Children.Add(icon.Shift);transforms.Children.Add(icon.LayoutShift);
                icon.Control.RenderTransform=transforms;
            }
            icon.Control.RenderTransformOrigin=WaveVertical
                ?new RelativePoint(_wavePadding.Left>0?1:0,0.5,RelativeUnit.Relative)
                :new RelativePoint(0.5,_wavePadding.Top>0?1:0,RelativeUnit.Relative);
        }
        _waveScales=new double[controls.Length];_waveWidths=new double[controls.Length];_waveOffsets=new double[controls.Length];
        _waveDirty=false;
    }
    private void QueueWaveFrame()
    {
        if(_wavePending||_dockClosed)return;
        if(!WaveAllowed){ResetWave();return;}
        if(_waveDirty)RebuildWaveGeometry();
        _wavePending=true;int generation=_waveGeneration;
        RequestAnimationFrame(_=>RenderWave(generation));
    }
    private void RenderWave(int generation)
    {
        if(generation!=_waveGeneration)return;
        _wavePending=false;
        if(!WaveAllowed){ResetWave();return;}
        if(_waveDirty)RebuildWaveGeometry();
        double now = _waveClock.Elapsed.TotalSeconds;
        _waveBaseSize=_waveIcons.FirstOrDefault(icon=>icon.IsIcon) is {} first?(WaveVertical?first.Bounds.Height:first.Bounds.Width):48;
        _waveFit = 1;
        double targetIntensity=_waveInside?1:0;
        if(targetIntensity!=_waveTransitionTarget)
        {
            _waveTransitionFrom=_waveIntensity;_waveTransitionTarget=targetIntensity;_waveTransitionStart=now;
            _waveTransitionDuration = (_waveInside ? .135 : .175) * Math.Sqrt(Math.Abs(targetIntensity - _waveIntensity));
        }
        double time=Math.Clamp((now-_waveTransitionStart)/Math.Max(.001,_waveTransitionDuration),0,1);
        _waveIntensity=_waveTransitionFrom+(_waveTransitionTarget-_waveTransitionFrom)*(1-Math.Cos(Math.PI*time))/2;
        if(time>=1)_waveIntensity=_waveTransitionTarget;
        _waveCenter=_waveMouse;
        if(_waveIcons.Length>0)_waveCenter=Math.Clamp(_waveCenter,WaveVertical?_waveIcons[0].Bounds.Top:_waveIcons[0].Bounds.Left,WaveVertical?_waveIcons[^1].Bounds.Bottom:_waveIcons[^1].Bounds.Right);
        var lens = AuroraLens;
        for(int i=0;i<_waveIcons.Length;i++)
        {
            var icon=_waveIcons[i];double center=WaveVertical?icon.Bounds.Center.Y:icon.Bounds.Center.X;
            _waveWidths[i] = WaveVertical ? icon.Bounds.Height : icon.Bounds.Width;
            var tile = lens.Tile(center);
            _waveScales[i] = icon.IsIcon ? tile.Scale : 1;
            _waveOffsets[i] = icon.IsIcon ? tile.Offset : lens.Map(center) - center;
        }
        if(_waveIcons.Length>0)
        {
            // Fit the visual expansion to the current monitor/render surface.

            double limit=WaveVertical?ClientSize.Height:ClientSize.Width;
            double low=0;
            var screen=Screens.ScreenFromWindow(this)??Screens.Primary;
            if(screen!=null){low=Math.Max(0,((WaveVertical?screen.Bounds.Y:screen.Bounds.X)-(WaveVertical?Position.Y:Position.X))/RenderScaling);limit=Math.Min(limit,((WaveVertical?screen.Bounds.Bottom:screen.Bounds.Right)-(WaveVertical?Position.Y:Position.X))/RenderScaling);}
            double factor=1;
            for(int i=0;i<_waveIcons.Length;i++)
            {
                double center=WaveVertical?_waveIcons[i].Bounds.Center.Y:_waveIcons[i].Bounds.Center.X;
                double left=_waveOffsets[i]-_waveWidths[i]*(_waveScales[i]-1)/2;
                double right=_waveOffsets[i]+_waveWidths[i]*(_waveScales[i]-1)/2;
                if(left<0 && center-_waveWidths[i]/2>=low)factor=Math.Min(factor,Math.Max(0,(center-_waveWidths[i]/2-low)/-left));
                if(right>0 && center+_waveWidths[i]/2<=limit)factor=Math.Min(factor,Math.Max(0,(limit-center-_waveWidths[i]/2)/right));
            }
            _waveFit=factor;
            for(int i=0;i<_waveIcons.Length;i++){_waveScales[i]=1+(_waveScales[i]-1)*factor;_waveOffsets[i]*=factor;}
        }
        bool settled=_waveIntensity==(_waveInside?1:0);
        for(int i=0;i<_waveIcons.Length;i++)
        {
            var icon = _waveIcons[i];
            icon.CurrentScale = _waveScales[i];
            icon.CurrentOffset = _waveOffsets[i];
            icon.Scale.ScaleX=icon.Scale.ScaleY=icon.CurrentScale;
            double lift = Math.Min(8, _waveBaseSize / 8) * (icon.CurrentScale - 1);
            icon.Shift.X = WaveVertical ? (_wavePadding.Left > 0 ? -lift : lift) : icon.CurrentOffset;
            icon.Shift.Y = WaveVertical ? icon.CurrentOffset : (_wavePadding.Top > 0 ? -lift : lift);
        }
        UpdateWaveSurface();UpdateMinimizedThumbnails();
        if(settled&&!_waveInside){ResetWave();return;}
        if(!settled){_wavePending=true;RequestAnimationFrame(_=>RenderWave(generation));}
    }
    private void ResetWave()
    {
        _waveGeneration++;_wavePending=false;_waveIntensity=0;_waveTransitionFrom=0;_waveTransitionTarget=0;_waveTransitionStart=_waveClock.Elapsed.TotalSeconds;
        foreach(var icon in _waveIcons){icon.Scale.ScaleX=icon.Scale.ScaleY=1;icon.Shift.X=icon.Shift.Y=0;icon.CurrentScale=1;icon.CurrentOffset=0;}
        UpdateWaveSurface();
    }
    private void SyncAuroraFloor(Rect bounds)
    {
        if (this.FindControl<AuroraFloor>("AuroraMaterial") is not { } floor ||
            DataContext is not MainWindowViewModel vm) return;
        bool far = WaveVertical ? _wavePadding.Left > 0 : _wavePadding.Top > 0;
        double strain = _dockMorphActive ? Math.Sin(Math.PI * _dockMorphProgress) : _waveIntensity * .35;
        floor.Sync(bounds,vm,WaveVertical,far,strain);
        foreach (var icon in _waveIcons)
        {
            if (!icon.Control.IsEffectivelyVisible) continue;
            if (icon.IsIcon && (!AuroraOptions.RunningIndicatorsEnabled || icon.Control.DataContext is not
                (DockItemViewModel { IsRunning: true } or RunningAppViewModel { IsRunning: true } and not MinimizedWindowViewModel))) continue;
            if (icon.Control.TransformToVisual(this) is not { } matrix) continue;
            var center = new Rect(icon.Control.Bounds.Size).TransformToAABB(matrix).Center;
            floor.Mark(WaveVertical ? center.Y : center.X, !icon.IsIcon);
        }
    }
    private void UpdateWaveSurface()
    {
        if(_dockClosed || this.FindControl<Border>("DockSurface") is not {} surface ||
            this.FindControl<Border>("DockBar") is not {} bar || bar.Bounds.Width<=0 || bar.Bounds.Height<=0)return;
        var origin=bar.TranslatePoint(default,this)??default;
        var bounds=new Rect(origin,bar.Bounds.Size);
        double inset=4*((DataContext as MainWindowViewModel)?.DisplayScale??1);
        foreach(var icon in _waveIcons)
        {
            if(icon.CurrentScale<=1 && Math.Abs(icon.CurrentOffset)<.001)continue;
            if(!icon.Control.IsEffectivelyVisible || icon.Control.TransformToVisual(this) is not {} matrix)continue;
            var rendered=new Rect(icon.Control.Bounds.Size).TransformToAABB(matrix).Inflate(inset);
            // Expand only along the row. Magnification must not thicken the
            // background; vertical Docks likewise retain their original width.
            rendered=WaveVertical?new Rect(bounds.X,rendered.Y,bounds.Width,rendered.Height)
                :new Rect(rendered.X,bounds.Y,rendered.Width,bounds.Height);
            bounds=bounds.Union(rendered);
        }
        if (_waveIntensity > 0)
        {
            double Map(double x) => AuroraLens.Map(x);
            var baseBounds=new Rect(origin,bar.Bounds.Size);
            var mapped=WaveVertical?new Rect(baseBounds.X,Map(baseBounds.Top),baseBounds.Width,Math.Max(1,Map(baseBounds.Bottom)-Map(baseBounds.Top)))
                :new Rect(Map(baseBounds.Left),baseBounds.Y,Math.Max(1,Map(baseBounds.Right)-Map(baseBounds.Left)),baseBounds.Height);
            bounds=bounds.Union(mapped);
        }
        // Geometry is derived from the same smoothed transforms on this frame.
        // It never resizes/repositions the icon layout or its native window.
        bounds=MorphDockSurface(bounds).Intersect(new Rect(ClientSize));
        if(bounds.Width<=0 || bounds.Height<=0)return;
        SyncAuroraFloor(bounds);
        if(surface.Bounds==bounds){UpdateAuroraCaption();ApplyMonitorClip();return;}
        Canvas.SetLeft(surface,bounds.X);Canvas.SetTop(surface,bounds.Y);
        surface.Width=bounds.Width;surface.Height=bounds.Height;
        surface.Arrange(bounds);
        UpdateAuroraCaption();
        ApplyMonitorClip();
        _glassSurface?.Refresh();
    }
    private Rect DockPresentationBounds()
    {
        var surface=this.FindControl<Border>("DockSurface");
        if(surface==null||surface.Bounds.Width<=0)return new Rect(ClientSize);
        var bounds=surface.Bounds;
        foreach(var shadow in surface.BoxShadow)
            if(!shadow.IsInset&&shadow.Color.A>0)
                bounds=bounds.Union(surface.Bounds.Inflate(Math.Max(0,shadow.Blur+shadow.Spread)).Translate(new Vector(shadow.OffsetX,shadow.OffsetY)));
        foreach(var icon in _waveIcons.Where(icon=>icon.Control.IsEffectivelyVisible))
            if(icon.Control.TransformToVisual(this) is {} matrix)bounds=bounds.Union(new Rect(icon.Control.Bounds.Size).TransformToAABB(matrix));
        foreach(var card in this.GetVisualDescendants().OfType<Grid>().Where(g=>g.Name=="WindowCard"&&g.IsEffectivelyVisible))
            if(card.TransformToVisual(this) is {} matrix)bounds=bounds.Union(new Rect(card.Bounds.Size).TransformToAABB(matrix));
        if (_clickBounces.Count > 0) bounds = bounds.Inflate(_clickBounces.Values.Max(b => b.Height) * PeakScale + 2);
        if (_auroraCaptionBounds is { } caption) bounds = bounds.Union(caption.Inflate(9));
        return bounds.Intersect(new Rect(ClientSize));
    }
    private ScreenBounds WaveDockBounds(PixelPoint anchor)
    {
        var bar=this.FindControl<Border>("DockBar");
        var origin=bar?.TranslatePoint(default,this)??new Point(_wavePadding.Left,_wavePadding.Top);
        return bar==null?new(anchor.X,anchor.Y,ClientSize.Width*RenderScaling,ClientSize.Height*RenderScaling)
            :new(anchor.X+origin.X*RenderScaling,anchor.Y+origin.Y*RenderScaling,bar.Bounds.Width*RenderScaling,bar.Bounds.Height*RenderScaling);
    }
    private bool WavePointerContains(double x,double y)
    {
        var bounds=WaveDockBounds(Position);
        if(x>=bounds.MinX&&x<bounds.MaxX&&y>=bounds.MinY&&y<bounds.MaxY)return true;
        var point=new Point((x-Position.X)/RenderScaling,(y-Position.Y)/RenderScaling);
        foreach(var icon in _waveIcons)
            if(icon.Control.TransformToVisual(this) is {} matrix && new Rect(icon.Control.Bounds.Size).TransformToAABB(matrix).Contains(point))return true;
        return false;
    }
    private void OnWaveControlChanged(object? sender,AvaloniaPropertyChangedEventArgs args)
    {
        if(args.Property==BoundsProperty)
        {
            _waveDirty=true;
            if(_waveGeometryQueued||_dockClosed)return;_waveGeometryQueued=true;
            Avalonia.Threading.Dispatcher.UIThread.Post(()=>{_waveGeometryQueued=false;if(!_dockClosed&&_waveInside)QueueWaveFrame();},Avalonia.Threading.DispatcherPriority.Background);
        }
    }}
