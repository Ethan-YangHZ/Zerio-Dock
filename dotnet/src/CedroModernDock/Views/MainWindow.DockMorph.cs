using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using System.Diagnostics;
namespace CedroModernDock.Views;
public partial class MainWindow
{
    private readonly Stopwatch _dockMorphClock=Stopwatch.StartNew();
    protected virtual double DockMorphNow=>_dockMorphClock.Elapsed.TotalMilliseconds;
    protected virtual bool DockLayoutAnimationsEnabled=>!_systemReduceMotion&&TryGetPlatformHandle()?.HandleDescriptor=="HWND";
    private Dictionary<Control,(Point Origin,Size Size)>? _dockMorphSnapshot;
    private readonly Dictionary<string,(Point Origin,Size Size)> _dockMorphApplications=new(StringComparer.OrdinalIgnoreCase);
    private static string? MorphApplicationIdentity(Control control)
    {
        var identity=control.DataContext switch
        {
            CedroModernDock.ViewModels.MinimizedWindowViewModel window=>"window:"+window.Handle.ToInt64(),
            CedroModernDock.ViewModels.RunningAppViewModel app=>app.WindowIdentity,
            CedroModernDock.ViewModels.DockItemViewModel app=>app.WindowIdentity,
            _=>null
        };
        var section=control.FindAncestorOfType<ItemsControl>()?.Name;
        var area=section=="PinnedItems"?"applications":section;
        return identity==null?null:area+":"+identity;
    }
    private Rect _dockMorphFrom;
    private Size _dockMorphInitialSize,_dockMorphTargetSize;
    private bool _dockMorphActive,_dockMorphMeasuring;
    private double _dockMorphStarted,_dockMorphProgress=1;
    private int _dockMorphGeneration;
    private CedroModernDock.Core.Application.GenieTimeline? _dockMorphTimeline;
    private readonly Dictionary<WaveIcon,(Vector Offset,Vector Scale)> _dockMorphOffsets=new();
    private void CaptureDockMorph()
    {
        if(_dockMorphSnapshot!=null)return;
        if(_genieAutoHolds==0&&(_autoController.Progress<1||VisibilityState is DockVisibilityState.Hidden or DockVisibilityState.Hiding or DockVisibilityState.Showing))return;
        if(!DockLayoutAnimationsEnabled||_sorting||_dockClosed||!IsVisible)return;
        var surface=this.FindControl<Border>("DockSurface");if(surface==null||surface.Bounds.Width<=0)return;
        _dockMorphSnapshot=this.GetVisualDescendants().OfType<Control>().Where(b=>b.IsEffectivelyVisible&&b.Bounds.Width>0&&b.Bounds.Height>0&&
            (b is Button button&&(button.DataContext!=null||button.Name=="LaunchpadButton")
                ||b.Name is "WaveSeparatorHorizontal" or "WaveSeparatorVertical" or "RightSeparatorHorizontal" or "RightSeparatorVertical"))
            .ToDictionary(b=>(Control)b,b=>
            {
                var rect=new Rect(b.Bounds.Size).TransformToAABB(b.TransformToVisual(this)!.Value);
                return(new Point(Position.X+rect.X*RenderScaling,Position.Y+rect.Y*RenderScaling),new Size(rect.Width*RenderScaling,rect.Height*RenderScaling));
            });
        _dockMorphFrom=new Rect(Position.X+surface.Bounds.X*RenderScaling,Position.Y+surface.Bounds.Y*RenderScaling,surface.Bounds.Width*RenderScaling,surface.Bounds.Height*RenderScaling);
        _dockMorphApplications.Clear();
        foreach(var pair in _dockMorphSnapshot)
            if(MorphApplicationIdentity(pair.Key) is {} identity)_dockMorphApplications.TryAdd(identity,pair.Value);
        _dockMorphInitialSize=ClientSize;_dockMorphMeasuring=_dockMorphSnapshot.Count>0;
        _dockMorphGeneration++;_dockMorphActive=false;
    }
    private void StartDockMorph()
    {
        _dockMorphMeasuring=false;
        if(_dockMorphSnapshot==null)return;
        RebuildWaveGeometry();_dockMorphOffsets.Clear();
        bool changed=_dockMorphSnapshot.Count!=_waveIcons.Length;
        double sourceEnd=double.NegativeInfinity;
        foreach(var icon in _waveIcons)
        {
            icon.LayoutShift.Matrix=Matrix.Identity;
            var size=new Rect(icon.Control.Bounds.Size).TransformToAABB(icon.Control.TransformToVisual(this)!.Value).Size;
            bool existed=_dockMorphSnapshot.TryGetValue(icon.Control,out var previous);
            if(!existed&&MorphApplicationIdentity(icon.Control) is {} identity)
                existed=_dockMorphApplications.TryGetValue(identity,out previous);
            var scale=existed?new Vector(previous.Size.Width/Math.Max(1,size.Width*RenderScaling),previous.Size.Height/Math.Max(1,size.Height*RenderScaling))
                :WaveVertical?new Vector(1,0):new Vector(0,1);
            icon.LayoutShift.Matrix=Matrix.CreateScale(scale.X,scale.Y);
            var currentBounds=new Rect(icon.Control.Bounds.Size).TransformToAABB(icon.Control.TransformToVisual(this)!.Value);
            var current=new Point(Position.X+currentBounds.X*RenderScaling,Position.Y+currentBounds.Y*RenderScaling);
            // New entries occupy zero length in the source row, then acquire
            // their own target slot on the same interpolation as their neighbors.
            // Giving every new card a full-size slot at the old edge stacks them.
            var old=existed?previous.Origin:double.IsFinite(sourceEnd)
                ?WaveVertical?new Point(current.X,sourceEnd):new Point(sourceEnd,current.Y)
                :current;
            sourceEnd=(WaveVertical?old.Y:old.X)+(existed?(WaveVertical?previous.Size.Height:previous.Size.Width):0);
            // The host owns movement perpendicular to the row (auto-hide,
            // monitor and DPI changes). Reflow must never compensate that axis.
            var offset=WaveVertical?new Vector(0,(old.Y-current.Y)/RenderScaling):new Vector((old.X-current.X)/RenderScaling,0);
            changed|=!existed||Math.Abs(WaveVertical?offset.Y:offset.X)*RenderScaling>.5
                ||Math.Abs(previous.Size.Width-size.Width*RenderScaling)>.5||Math.Abs(previous.Size.Height-size.Height*RenderScaling)>.5;
            _dockMorphOffsets[icon]=(offset,scale);icon.LayoutShift.Matrix=Matrix.CreateScale(scale.X,scale.Y)*Matrix.CreateTranslation(offset.X,offset.Y);
        }
        if(!changed)
        {
            _dockMorphSnapshot=null;
            foreach(var icon in _waveIcons)icon.LayoutShift.Matrix=Matrix.Identity;
            FinishDockMorph();return;
        }
        _dockMorphSnapshot=null;_dockMorphActive=true;_dockMorphProgress=0;_dockMorphStarted=DockMorphNow;_dockMorphTimeline=_linkedGenieTimeline;
        int generation=++_dockMorphGeneration;
        RenderDockMorph(generation);
    }
    private void RenderDockMorph(int generation)=>RenderDockMorphFrame(generation,true);
    private void RenderDockMorphFrame(int generation,bool schedule)
    {
        if(generation!=_dockMorphGeneration||_dockClosed||!_dockMorphActive)return;
        double duration = AuroraOptions.Reflow;
        double t = _autoController.Progress <= 0 ? 1 : _dockMorphTimeline?.LayoutProgress ?? Math.Clamp((DockMorphNow-_dockMorphStarted)/duration,0,1);
        _dockMorphProgress = _dockMorphTimeline != null ? t : t * t * (3 - 2 * t);
        foreach(var pair in _dockMorphOffsets)
        {
            var (offset,scale)=pair.Value;double p=_dockMorphProgress;
            pair.Key.LayoutShift.Matrix=Matrix.CreateScale(scale.X+(1-scale.X)*p,scale.Y+(1-scale.Y)*p)*Matrix.CreateTranslation(offset.X*(1-p),offset.Y*(1-p));
        }
        UpdateWaveSurface();UpdateMinimizedThumbnails();
        TraceDockLayout("layout.frame");
        if(t<1){if(schedule)RequestAnimationFrame(_=>RenderDockMorph(generation));return;}
        FinishDockMorph();
    }
    private void FinishDockMorph()
    {
        _dockMorphActive=false;_dockMorphGeneration++;_dockMorphTimeline=null;
        foreach(var icon in _dockMorphOffsets.Keys)icon.LayoutShift.Matrix=Matrix.Identity;
        _dockMorphOffsets.Clear();_dockMorphApplications.Clear();
        if(_dockMorphTargetSize.Width>0)
        {
            _dockMorphMeasuring=true;
            try{Width=_dockMorphTargetSize.Width;Height=_dockMorphTargetSize.Height;UpdateLayout();ApplyDockPosition();}
            finally{_dockMorphMeasuring=false;}
        }
        UpdateWaveSurface();UpdateMinimizedThumbnails();ScheduleAutoHide();
    }
    private Rect MorphDockSurface(Rect target)
    {
        if(!_dockMorphActive)return target;
        var from=new Rect((_dockMorphFrom.X-Position.X)/RenderScaling,(_dockMorphFrom.Y-Position.Y)/RenderScaling,_dockMorphFrom.Width/RenderScaling,_dockMorphFrom.Height/RenderScaling);
        double Mix(double a,double b)=>a+(b-a)*_dockMorphProgress;
        var result=WaveVertical?new Rect(target.X,Mix(from.Y,target.Y),target.Width,Mix(from.Height,target.Height))
            :new Rect(Mix(from.X,target.X),target.Y,Mix(from.Width,target.Width),target.Height);
        foreach(var icon in _waveIcons)
            if(icon.Control.IsEffectivelyVisible&&icon.Control.TransformToVisual(this) is {} matrix)
            {var r=new Rect(icon.Control.Bounds.Size).TransformToAABB(matrix);result=result.Union(WaveVertical?new Rect(result.X,r.Y,result.Width,r.Height):new Rect(r.X,result.Y,r.Width,result.Height));}
        return result;
    }
}
