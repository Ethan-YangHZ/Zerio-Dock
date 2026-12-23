using System.Diagnostics;
using CedroModernDock.Core.Models;
using CedroModernDock.Core.Application;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace CedroModernDock.Views;

public partial class MainWindow
{
    private sealed record ClickBounce(TranslateTransform Shift,double Started,double Height,bool Vertical,double Duration);
    private readonly Dictionary<Image,ClickBounce> _clickBounces=new();
    private readonly Stopwatch _clickBounceClock=Stopwatch.StartNew();
    protected virtual double ClickBounceNow=>_clickBounceClock.Elapsed.TotalSeconds;
    private bool _clickBounceFramePending;
    private int _clickBounceGeneration;
    private bool ClickBounceAllowed=>!_systemReduceMotion&&!_dockClosed&&!_sorting&&!_externalDrag&&_openMenus==0
        &&VisibilityState is not (DockVisibilityState.Hidden or DockVisibilityState.Hiding or DockVisibilityState.Showing);

    private void InitializeClickBounce()
    {
        Closed+=(_,_)=>CancelClickBounces();
    }
    private void BeginClickBounce(Button button)
    {
        if (!ClickBounceAllowed || !AuroraOptions.LaunchBounceEnabled ||
            !ReferenceEquals(button.GetVisualRoot(), this)) return;
        var image=button.GetVisualDescendants().OfType<Image>().FirstOrDefault();
        if(image==null)return;
        // Image-only translation composes with the button's existing wave transform;
        // the running indicator and the layout slot stay fixed.
        var shift=image.RenderTransform as TranslateTransform??new TranslateTransform();
        image.RenderTransform=shift;shift.X=shift.Y=0;
        _clickBounces[image]=new(shift,ClickBounceNow,
            image.Bounds.Height * AuroraOptions.BounceHeight / 100d, WaveVertical,
            AuroraOptions.BounceMilliseconds / 1000d);
        ScheduleAutoHide();
        QueueClickBounceFrame();
    }
    private void QueueClickBounceFrame()
    {
        if(_clickBounceFramePending||_clickBounces.Count==0||_dockClosed)return;
        _clickBounceFramePending=true;int generation=_clickBounceGeneration;
        RequestAnimationFrame(_=>RenderClickBounces(generation));
    }
    private void RenderClickBounces(int generation)
    {
        if(generation!=_clickBounceGeneration)return;
        _clickBounceFramePending=false;
        if(!ClickBounceAllowed){CancelClickBounces();ScheduleAutoHide();return;}
        double now=ClickBounceNow;
        var dock=_appServices?.DockService.GetDock();
        foreach(var (image,bounce) in _clickBounces.ToArray())
        {
            double progress=(now-bounce.Started)/bounce.Duration;
            if(progress>=1||bounce.Vertical!=WaveVertical||!ReferenceEquals(image.GetVisualRoot(),this))
            {bounce.Shift.X=bounce.Shift.Y=0;_clickBounces.Remove(image);continue;}
            // One main hop and a smaller settling hop, both with gentle takeoff/landing.
            double height = bounce.Height * AuroraMotion.Launch(progress);
            bool towardNegative=bounce.Vertical?dock?.HorizontalAnchor==DockHorizontalAnchor.RIGHT
                :dock?.BottomFlush==true||dock?.VerticalAnchor==DockVerticalAnchor.DOWN;
            if(bounce.Vertical)bounce.Shift.X=towardNegative?-height:height;
            else bounce.Shift.Y=towardNegative?-height:height;
        }
        if(_clickBounces.Count>0)QueueClickBounceFrame();else ScheduleAutoHide();
        UpdateWaveSurface(); ApplyMonitorClip();
    }
    private void CancelClickBounces()
    {
        _clickBounceGeneration++;_clickBounceFramePending=false;
        foreach(var bounce in _clickBounces.Values)bounce.Shift.X=bounce.Shift.Y=0;
        _clickBounces.Clear();
    }
}
