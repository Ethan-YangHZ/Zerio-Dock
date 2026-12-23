using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Native;
namespace CedroModernDock.Views;
public enum DockVisibilityState { Visible, WaitingToHide, Hiding, Hidden, WaitingToShow, Showing, Suspended }
public partial class MainWindow
{
    private readonly AutoHideController _autoController=new();
    private readonly Stopwatch _autoClock=Stopwatch.StartNew();
    // The only auto-hide timer wakes a deadline. Real animation uses render ticks.
    private readonly DispatcherTimer _autoWake=new();
    private bool _autoFramePending,_applyingAutoPosition,_wasRevealing,_passiveEdgeHold,_dockInputHold;
    private int _autoFrameGeneration;
    private DockAutoHideState? _lastLoggedAutoState;
    private double _lastAppliedAutoProgress=1;
    private bool _autoConfigured,_dockPointer,_edgePointer,_ordinaryForeground,_fullscreenForeground,_shellPopupForeground;
    private bool _edgeAvailable=true,_monitorClipping,_systemReduceMotion,_samplingWakeContext;
    private ScreenBounds _monitorBounds;
    private ScreenBounds[] _revealRegions=Array.Empty<ScreenBounds>();
    private ScreenBounds? _appliedMonitorClip;
    private int _openMenus;
    private PixelPoint _visibleAnchor,_hiddenAnchor;
    private DockEdge _triggerEdge;
    public DockVisibilityState VisibilityState=>(DockVisibilityState)_autoController.State;
    public PixelPoint StableDockPosition=>_autoConfigured?_visibleAnchor:Position;
    private bool RevealBlocked=>_appServices?.RevealControl.IsRevealBlocked==true;
    private DockAutoHideModel AutoHideSettings=>_appServices?.DockService.GetDock().AutoHide??new();
    private bool AutoHideBusy=>_dockMorphActive||_windowZooms.Count>0||_clickBounces.Count>0||!_edgeAvailable||_externalDrag||_sorting||_openMenus>0||_launchpadWindow is {IsVisible:true};
    private int _genieAutoHolds;
    private double _genieAutoStarted,_genieAutoElapsed;
    private double AutoNow=>(_genieAutoHolds>0?_genieAutoStarted:_autoClock.Elapsed.TotalMilliseconds)-_genieAutoElapsed;
    private void PauseAutoHideForGenie()
    {
        if(_genieAutoHolds==0)
        {
            RefreshAutoHide();_genieAutoStarted=_autoClock.Elapsed.TotalMilliseconds;
            _autoWake.Stop();_autoFrameGeneration++;_autoFramePending=false;
        }
        ++_genieAutoHolds;
    }
    private void ResumeAutoHideAfterGenie()
    {
        if(_genieAutoHolds<=0)return;
        if(--_genieAutoHolds==0)
        {
            _genieAutoElapsed+=_autoClock.Elapsed.TotalMilliseconds-_genieAutoStarted;
            if(!_dockClosed&&TryGetPlatformHandle()?.HandleDescriptor=="HWND")ApplyForegroundContext(ForegroundWindowMonitor.Read());
            ScheduleAutoHide();
        }
    }
    private AutoHideOptions CurrentAutoHideOptions()
    {
        var settings=AutoHideSettings;
        return new(settings.EffectiveMode,settings.ShowDelay,settings.HideDelay,settings.EffectiveShowDuration,settings.EffectiveHideDuration,settings.AnimationsEnabled&&!_systemReduceMotion,settings.FullscreenShowDelay);
    }
    protected virtual ForegroundContext? ReadWakeForegroundContext()=>TryGetPlatformHandle()?.HandleDescriptor=="HWND"?ForegroundWindowMonitor.Read():null;
    protected virtual POINT? ReadDockCursor()=>TryGetPlatformHandle()?.HandleDescriptor=="HWND"&&User32.GetCursorPos(out POINT point)?point:null;
    private AutoHideInput ReadAutoHideInput()
    {
        bool dock=_dockPointer||IsPointerOver,edge=_edgePointer;
        if(ReadDockCursor() is {} cursor)
        {
            dock=_autoController.Progress>0&&WavePointerContains(cursor.X,cursor.Y);
            if(_monitorClipping)dock &= cursor.X>=_monitorBounds.MinX && cursor.X<_monitorBounds.MaxX && cursor.Y>=_monitorBounds.MinY && cursor.Y<_monitorBounds.MaxY;
            edge=DockAutoHideGeometry.Contains(_revealRegions,cursor.X,cursor.Y);
        }
        if(edge&&(_autoController.Progress<1||!Topmost||_fullscreenForeground)&&!RevealBlocked&&!_samplingWakeContext)
        {
            _samplingWakeContext=true;
            try
            {
                if(ReadWakeForegroundContext() is {} current)
                {
                    bool full=current.FullScreen&&(current.FullScreenMonitor is not {} monitor||DockAutoHideGeometry.Intersection(monitor,_monitorBounds) is {Width:>0,Height:>0});
                    // Edge polling must recover a missed shell/foreground event without
                    // repeatedly enumerating windows while a real fullscreen app is active.
                    if(full!=_fullscreenForeground||current.ShellPopup!=_shellPopupForeground||Topmost==current.ShellSurface||current.OrdinaryApplication==false&&_ordinaryForeground)
                        ApplyForegroundContext(current);
                }
            }
            finally{_samplingWakeContext=false;}
        }
        if(_shellPopupForeground)edge=false;
        return new(dock,edge,AutoHideBusy,_ordinaryForeground,_fullscreenForeground);
    }
    private void InitializeAutoHide()
    {
        _autoWake.Tick+=(_,_)=>{_autoWake.Stop();_autoFramePending=false;_autoFrameGeneration++;RefreshAutoHide();};
        PointerEntered+=(_,_)=>{_dockPointer=true;RefreshAutoHide();};
        PointerExited+=(_,_)=>{_dockPointer=false;RefreshAutoHide();};
    }
    private ScreenBounds StableShownBounds=>WaveDockBounds(_visibleAnchor);
    protected virtual bool ReadVisibleApplication(ScreenBounds bounds)=>TryGetPlatformHandle()?.HandleDescriptor=="HWND"?ForegroundWindowMonitor.HasVisibleApplication(bounds):_ordinaryForeground;
    private void OnForegroundContext(ForegroundContext context)
    {
        ApplyForegroundContext(context);
        RefreshAutoHide();
        // A maximized browser may cover the Dock without qualifying as
        // exclusive fullscreen. Repair order on the event, never by polling.
        if (_genieAutoHolds == 0 && !context.ShellSurface) ReconcileDockLayer();
    }

    private void ReconcileDockLayer()
    {
        if (_dockClosed || !IsVisible || !Topmost || _shellPopupForeground ||
            (_autoConfigured && _autoController.Progress <= 0) || !IsDockBehindFullscreenWindow()) return;
        CommitAutoHideRevealLayer(true);
        _glassSurface?.Refresh();
    }
    private void ApplyForegroundContext(ForegroundContext context)
    {
        if(context.OrdinaryApplication is bool ordinary)_ordinaryForeground=ordinary;
        if(_monitorBounds.Width>0)_ordinaryForeground=ReadVisibleApplication(StableShownBounds);
        _fullscreenForeground=context.FullScreen&&(context.FullScreenMonitor is not {} fullScreen||DockAutoHideGeometry.Intersection(fullScreen,_monitorBounds) is {Width:>0,Height:>0});_shellPopupForeground=context.ShellPopup;
        // Keep Avalonia's native positioning consistent with the current layer.
        // Fullscreen apps still allow an intentional edge reveal. Only actual
        // shell surfaces (Start/search/taskbar) take priority over the Dock.
        bool yieldToShell=context.ShellSurface;
        Topmost=!yieldToShell;
        _dockBehavior?.YieldToShell(yieldToShell);
        if(_shellPopupForeground)_edgeTrigger?.Hide();
        else if(_autoConfigured && _edgeTrigger?.IsVisible==false)UpdateEdgeSensor();
        if(_autoConfigured && !_shellPopupForeground && _edgeTrigger?.TryGetPlatformHandle() is {HandleDescriptor:"HWND"} sensor)
            DockWindowBehavior.RestoreEdgeLayer(sensor.Handle);
    }
    private bool ApplyAutoHideAnchor(PixelPoint visible)
    {
        if(!AutoHideSettings.IsActive&&!RevealBlocked)
        {
            if(_autoConfigured){DisposeAutoHide();Position=visible;Opacity=1;}
            return false;
        }
        StopPositionAnimation();
        double width=ClientSize.Width*RenderScaling,height=ClientSize.Height*RenderScaling;
        var currentRect=new ScreenBounds(visible.X,visible.Y,width,height);
        var screen=Screens.ScreenFromPoint(visible)??Screens.All.FirstOrDefault(s=>{
            var r=DockAutoHideGeometry.Intersection(currentRect,new(s.Bounds.X,s.Bounds.Y,s.Bounds.Width,s.Bounds.Height));return r.Width>0&&r.Height>0;
        })??Screens.Primary;
        if(screen==null){DisposeAutoHide();Position=visible;return false;}
        var area=screen.Bounds;
        if(!Screens.All.Any(s=>{
            var r=DockAutoHideGeometry.Intersection(currentRect,new(s.Bounds.X,s.Bounds.Y,s.Bounds.Width,s.Bounds.Height));return r.Width>0&&r.Height>0;
        }))
        {
            var recovered=DockAutoHideGeometry.ClampVisible(visible.X,visible.Y,width,height,new(area.X,area.Y,area.Width,area.Height));
            visible=new PixelPoint((int)Math.Round(recovered.X),(int)Math.Round(recovered.Y));
        }
        var bounds=new ScreenBounds(area.X,area.Y,area.Width,area.Height);
        var edge=_appServices?.DockService.GetDock().BottomFlush==true?DockEdge.Bottom:
            DockAutoHideGeometry.Nearest(visible.X,visible.Y,width,height,bounds,(DataContext as ViewModels.MainWindowViewModel)?.IsVerticalDock==true);
        var hidden=DockAutoHideGeometry.Hidden(visible.X,visible.Y,width,height,bounds,edge);
        var nextHidden=new PixelPoint((int)Math.Round(hidden.X),(int)Math.Round(hidden.Y));
        double now=AutoNow;
        _ordinaryForeground=ReadVisibleApplication(WaveDockBounds(visible));
        if(_genieAutoHolds==0)_autoController.Update(ReadAutoHideInput(),now);
        if(_autoConfigured && _autoController.IsAnimating && (_visibleAnchor!=visible || _hiddenAnchor!=nextHidden))
        {
            // Preserve the current physical position on the sliding axis. A
            // normalized progress alone jumps when Dock height changes.
            double progress=DockAutoHideGeometry.ProgressAt(Position.X,Position.Y,visible.X,visible.Y,nextHidden.X,nextHidden.Y,edge);
            _autoController.Rebase(progress,now);
        }
        _monitorBounds=bounds;
        if(TryGetPlatformHandle()?.HandleDescriptor=="HWND")_ordinaryForeground=ReadVisibleApplication(WaveDockBounds(visible));
        _monitorClipping=Screens.All.Any(s=>{
            var other=new ScreenBounds(s.Bounds.X,s.Bounds.Y,s.Bounds.Width,s.Bounds.Height);
            var r=DockAutoHideGeometry.Intersection(new(nextHidden.X,nextHidden.Y,width,height),other);
            return other!=bounds && r.Width>0 && r.Height>0;
        });
        _visibleAnchor=visible;_hiddenAnchor=nextHidden;_triggerEdge=edge;_autoConfigured=true;
        _triggerRegions=DockAutoHideGeometry.TriggerSegments(bounds,WaveDockBounds(visible),edge,AutoHideSettings.WholeEdge,
            Screens.All.Select(s=>new ScreenBounds(s.Bounds.X,s.Bounds.Y,s.Bounds.Width,s.Bounds.Height)));
        _revealRegions=DockAutoHideGeometry.TriggerSegments(bounds,WaveDockBounds(visible),edge,AutoHideSettings.WholeEdge,
            Screens.All.Select(s=>new ScreenBounds(s.Bounds.X,s.Bounds.Y,s.Bounds.Width,s.Bounds.Height)),AutoHideSettings.RevealHeight);
        UpdateEdgeSensor();RefreshAutoHide();return true;
    }
    private void RefreshAutoHide()
    {
        _autoWake.Stop();if(!_autoConfigured||_dockClosed)return;
        // Preserve the currently presented slide position, not a forced reveal.
        // On release the original controller resumes its remaining timeline.
        if(_genieAutoHolds>0)return;
        double now=AutoNow;
        // Window-close and minimize notifications may still be queued. Read the
        // current platform snapshot before the controller consumes a hide due.
        if(_autoController.NextDeadline is double due && now>=due && _autoController.State!=DockAutoHideState.WaitingToShow)
            _ordinaryForeground=ReadVisibleApplication(StableShownBounds);
        _autoController.SetRevealBlocked(RevealBlocked,now);
        _autoController.Configure(CurrentAutoHideOptions(),now);
        var input=ReadAutoHideInput();
        _dockInputHold=input.DockPointer&&!input.InteractionBusy&&input.OrdinaryForeground;
        _passiveEdgeHold=input.EdgePointer&&!input.DockPointer&&!input.InteractionBusy&&input.OrdinaryForeground;
        _autoController.Update(input,now);ApplyAutoHidePosition();
        if(_lastLoggedAutoState!=_autoController.State){
            Trace.WriteLine($"[Cedro AutoHide] {_lastLoggedAutoState} -> {_autoController.State}; dock={input.DockPointer}, edge={input.EdgePointer}, busy={input.InteractionBusy}, app={input.OrdinaryForeground}; monitor={_monitorBounds}; deadline={_autoController.NextDeadline}");
            _lastLoggedAutoState=_autoController.State;
        }
        ScheduleAutoHidePump();
    }
    private void ApplyAutoHidePosition()
    {
        // Off-screen render callbacks may stop. Finish the finite layout once
        // here so an invisible morph cannot keep auto-hide busy indefinitely.
        if(_autoController.Progress<=0&&_dockMorphActive)RenderDockMorph(_dockMorphGeneration);
        // Hide the compositor layer before moving the real window off-screen.
        if(_autoController.Progress<=0)_glassSurface?.SetPresentationVisible(false);
        if(_autoController.State is DockAutoHideState.Hidden or DockAutoHideState.Hiding or DockAutoHideState.Showing)ResetWave();
        bool revealing=_autoController.State==DockAutoHideState.Showing;
        bool enteringScreen=_autoController.Progress>0&&
            (revealing&&!_wasRevealing||_lastAppliedAutoProgress==0);
        bool completedReveal=_wasRevealing&&!revealing&&_autoController.Progress==1;
        var p=DockAutoHideGeometry.Interpolate(_visibleAnchor.X,_visibleAnchor.Y,_hiddenAnchor.X,_hiddenAnchor.Y,_autoController.Progress);
        _applyingAutoPosition=true;
        try{
            var next=new PixelPoint((int)Math.Round(p.X),(int)Math.Round(p.Y));if(Position!=next)Position=next;
            if(!ApplyMonitorClip())
            {
                _edgeAvailable=false;_monitorClipping=false;ClearMonitorClip();_autoController.Reset();Position=_visibleAnchor;
                UpdateStatus("屏幕边界裁剪不可用，Dock 保持显示。");
            }
        }
        finally{_applyingAutoPosition=false;}
        // Fullscreen windows can cover an off-screen host as it starts to slide.
        // Commit the position and visible region before raising the host.
        if(!_shellPopupForeground&&_autoController.Progress>0)
        {
            if(enteringScreen)_dockBehavior?.YieldToShell(false);
            bool recoverCoveredHost=(_fullscreenForeground||_ordinaryForeground)&&_autoController.Progress==1&&
                (_dockInputHold||_passiveEdgeHold)&&!enteringScreen&&!completedReveal&&
                IsDockBehindFullscreenWindow();
            if(enteringScreen||completedReveal||recoverCoveredHost)
                CommitAutoHideRevealLayer(_fullscreenForeground || recoverCoveredHost);
        }
        _wasRevealing=_autoController.State==DockAutoHideState.Showing;
        _lastAppliedAutoProgress=_autoController.Progress;
        // The entire real window is outside the physical screen when hidden.
        // No opacity toggle is used to disguise an incomplete slide.
        double opacity=RevealBlocked&&!_edgeAvailable?0:1;
        if(Opacity!=opacity)Opacity=opacity;
        _glassSurface?.SetPresentationVisible(_autoController.Progress > 0);
        // Native thumbnails do not receive an Avalonia layout pass when only
        // the host's screen position or auto-hide state changes.
        UpdateMinimizedThumbnails();
    }
    protected virtual bool IsDockBehindFullscreenWindow()=>
        _dockBehavior?.IsBehindForegroundWindow()==true;
    protected virtual void CommitAutoHideRevealLayer(bool fullscreen)
    {
        _dockBehavior?.BringOverlayForward(fullscreen);
        if(fullscreen)InvalidateVisual();
    }
    private void ScheduleAutoHidePump()
    {
        if(!_autoConfigured||_dockClosed||_genieAutoHolds>0||RevealBlocked&&!_autoController.IsAnimating)return;
        if(_autoController.IsAnimating)
        {
            if(TryGetPlatformHandle()?.HandleDescriptor!="HWND")
            { _autoWake.Interval=TimeSpan.FromMilliseconds(16);_autoWake.Start();return; }
            // A render callback may be lost when Windows stops drawing an
            // off-screen surface. The same deadline timer provides a watchdog.
            _autoWake.Interval=TimeSpan.FromMilliseconds(100);_autoWake.Start();
            if(_autoFramePending)return;_autoFramePending=true;
            int generation=_autoFrameGeneration;
            RequestAnimationFrame(_=>{
                if(generation!=_autoFrameGeneration)return;
                _autoFramePending=false;
                if(!_autoConfigured||_dockClosed)return;
                RefreshAutoHide();
            });
            return;
        }
        double? delay=_autoController.NextDeadline is double deadline?Math.Max(1,deadline-AutoNow):null;
        // Hidden input must not depend on a hit-test window receiving events.
        // No window enumeration or pointer trajectory allocation in this pump.
        if(_autoController.Progress<1||_passiveEdgeHold)delay=Math.Min(delay??100,100);
        if(_dockInputHold)delay=Math.Min(delay??200,200);
        if(delay is double wait){_autoWake.Interval=TimeSpan.FromMilliseconds(wait);_autoWake.Start();}
    }
    // Existing menu/preview/drop callers now notify this one controller.
    private void StartSlide(bool show)
    {
        if(!_autoConfigured||_dockClosed||_genieAutoHolds>0||RevealBlocked&&show)return;
        _autoWake.Stop();double now=AutoNow;var input=ReadAutoHideInput();
        _dockInputHold=input.DockPointer&&!input.InteractionBusy&&input.OrdinaryForeground;
        _passiveEdgeHold=input.EdgePointer&&!input.DockPointer&&!input.InteractionBusy&&input.OrdinaryForeground;
        _autoController.Update(input,now);
        if(show)_autoController.Reveal(now);else _autoController.Hide(now);
        ApplyAutoHidePosition();ScheduleAutoHidePump();
    }
    private void ScheduleAutoHide()=>RefreshAutoHide();
    private bool ApplyMonitorClip()
    {
        if(TryGetPlatformHandle() is not {HandleDescriptor:"HWND"} handle)return true;
        // The stable native host is wider than the visible bar. Its drawing and
        // input region must follow actual content, never block the transparent sides.
        var presentation=DockPresentationBounds();
        var local=new ScreenBounds(Math.Floor(presentation.Left*RenderScaling),Math.Floor(presentation.Top*RenderScaling),Math.Ceiling(presentation.Right*RenderScaling)-Math.Floor(presentation.Left*RenderScaling),Math.Ceiling(presentation.Bottom*RenderScaling)-Math.Floor(presentation.Top*RenderScaling));
        if(_monitorClipping)
        {
            var clipped=DockAutoHideGeometry.Intersection(new(Position.X+local.MinX,Position.Y+local.MinY,local.Width,local.Height),_monitorBounds);
            local=new(clipped.MinX-Position.X,clipped.MinY-Position.Y,clipped.Width,clipped.Height);
        }
        if(_appliedMonitorClip==local)return true;
        if(!EdgeWindowRegion.Apply(handle.Handle,new[]{local}))return false;
        _appliedMonitorClip=local;return true;
    }
    private bool ClearMonitorClip()
    {
        // Release only the monitor constraint. The stable transparent host
        // still needs its content region, including while auto-hide is off.
        _monitorClipping=false;
        _appliedMonitorClip=null;
        return ApplyMonitorClip();
    }
    private void ReleaseMonitorClip(int retries=3)
    {
        // Old queued cleanup must never remove a region owned by a re-enabled Dock.
        if(_autoConfigured || _dockClosed)return;
        if(ClearMonitorClip())return;
        // A transient native failure must not leave a hidden empty region behind
        // when auto-hide is disabled. Bounded queued retries do not start a poll.
        if(retries>0)Dispatcher.UIThread.Post(()=>ReleaseMonitorClip(retries-1),DispatcherPriority.Background);
        else UpdateStatus("屏幕裁剪解除失败，请重新启动 Dock；保存的布局未更改。");
    }
    private void DisposeAutoHide()
    {
        _autoConfigured=false;_autoFrameGeneration++;_autoFramePending=false;ReleaseMonitorClip();_monitorClipping=false;_autoWake.Stop();_autoController.Reset();_edgeTrigger?.Close();_edgeTrigger=null;
        _sensorSignature=null;_triggerRegions=_revealRegions=Array.Empty<ScreenBounds>();_edgePointer=false;_edgeAvailable=true;_wasRevealing=false;_lastAppliedAutoProgress=1;
        if(!_dockClosed)_glassSurface?.SetPresentationVisible(true);
    }
}
