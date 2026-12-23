using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CedroModernDock.Core.Application;
using CedroModernDock.ViewModels;
using CedroModernDock.Core.Domain;
using CedroModernDock.Infrastructure.Windows.Native;
namespace CedroModernDock.Views;

public partial class MainWindow
{
    private static readonly CedroModernDock.Infrastructure.Windows.Diagnostics.GenieFailureLog GenieFailures=new(
        System.IO.Path.Combine(Environment.GetEnvironmentVariable("APPDATA")??Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"CedroModernDock","genie-failures.jsonl"));
    private bool MinimizeIntoAppIcon => _appServices?.DockService.GetDock().MinimizeIntoAppIcon == true;

    private Button? WindowOwnerButton(IntPtr handle)
    {
        if (DataContext is not MainWindowViewModel model || model.FindWindowIconOwner(handle) is not { } owner)
            return null;
        return this.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => b.IsEffectivelyVisible && ReferenceEquals(b.DataContext, owner));
    }

    private WindowMinimizeInterceptor? _minimizeInterceptor;
    private readonly Dictionary<IntPtr,WindowZoomSurface?> _windowZooms=new();
    private sealed class GenieRun(GenieTimeline timeline,Action apply)
    {
        public GenieTimeline Timeline=timeline;public Action Apply=apply;
        public int Revision;public bool Cancelled;
        public double Reveal;
        public WindowGeniePresentation? Native;
        public WindowGenieOcclusionCover? Cover;
    }
    private readonly Dictionary<IntPtr,GenieRun> _genieRuns=new();
    private GenieTimeline? _linkedGenieTimeline;
    private async Task StartWindowZoom(Button? button,WindowInfo window,bool minimize,Action apply,bool systemMinimize=false)
    {
        try{await AnimateWindowZoomAsync(button,window,minimize,apply,systemMinimize);}
        catch(Exception error){CrashLogger.Log($"WINDOW TRANSITION FAILED (minimize={minimize}): {error}");if(!_dockClosed)ShowDropFeedback(error.Message);}
    }
    private async Task AnimateWindowZoomAsync(Button? button,WindowInfo window,bool minimize,Action apply,bool systemMinimize)
    {
        void Skip(string reason,bool operate=true)
        {
            DockInteractionDiagnostics.Write("genie.skip",()=>new{handle=window.Handle.ToInt64(),minimize,reason});
            if(reason is not ("duplicate-inflight" or "animation-disabled" or "external-minimize-already-started" or "already-minimized" or "already-restored"))
                GenieFailures.Record(window.Handle,minimize,reason,minimize?0:1);
            if(operate)apply();
        }
        var model=DataContext as CedroModernDock.ViewModels.MainWindowViewModel;
        if(_genieRuns.ContainsKey(window.Handle))
        {
            // An in-flight native window owns its operation until handoff ends.
            Skip("duplicate-inflight",false);return;
        }
        if(_systemReduceMotion){Skip("animation-disabled");return;}
        // Out-of-context WinEvents arrive after Windows has started minimizing.
        // Never restore or flash a full cached window to replay that operation.
        if(systemMinimize){Skip("external-minimize-already-started",false);model?.MarkWindowMinimized(window.Handle);return;}
        // The owner of a grouped window is its fixed or running app, even
        // when the request came from a menu or the native title bar.
        bool intoIcon = MinimizeIntoAppIcon;
        if (intoIcon || !minimize) button = WindowOwnerButton(window.Handle) ?? button;
        if(button==null||TryGetPlatformHandle()?.HandleDescriptor!="HWND"){Skip(button==null?"missing-button":"non-native-host");return;}
        if(_dockClosed||!User32.IsWindow(window.Handle))return;
        if(minimize&&Win32WindowQuery.IsMinimized(window.Handle)){Skip("already-minimized",false);model?.MarkWindowMinimized(window.Handle);return;}
        DockInteractionDiagnostics.Write("genie.request",()=>new{handle=window.Handle.ToInt64(),minimize});
        if(!minimize&&!Win32WindowQuery.IsMinimized(window.Handle)){Skip("already-restored");return;}
        // Window placement can include invisible resize margins. Match the
        // restore endpoint to the same visible bounds as the cached pixels.
        var bounds=(minimize?null:WindowZoomSurface.ReadSnapshotBounds(window.Handle))??WindowZoomSurface.ReadBounds(window.Handle);
        if(bounds==null){Skip("missing-bounds");return;}
        var restoreTarget=minimize?null:AttachedGenieTarget(button);
        var restoreAnchor = minimize || intoIcon ? null : CaptureRestoreTarget(button);
        var timeline = new GenieTimeline(minimize ? 0 : 1, minimize, AuroraOptions.GenieMilliseconds);
        var bend = AuroraOptions.Bend / 100d;
        var run = new GenieRun(timeline, apply);
        WindowZoomSurface? surface=null;WindowGenieOcclusionCover? background=null;bool pause=false;int attemptedRevision=-1;
        Task<bool>? nativeRestore=null;
        void Fallback(string reason)
        {
            Skip(reason,false);
            if(attemptedRevision!=run.Revision){attemptedRevision=run.Revision;run.Apply();}
        }
        bool Current()=>!_dockClosed&&!run.Cancelled&&run.Native?.Alive==true&&_genieRuns.TryGetValue(window.Handle,out var current)&&ReferenceEquals(current,run);
        try
        {
            HidePreview();PauseAutoHideForGenie();pause=true;
            _genieRuns.Add(window.Handle,run);run.Native=new(window.Handle);
            if(!run.Native.SupportsTransitions){Fallback("native-transition-unavailable");return;}
            int preparationRevision=run.Revision;
            bool Preparing()=>Current()&&run.Revision==preparationRevision;
            void RestoreOnce(bool cold)
            {
                if(attemptedRevision==preparationRevision)return;
                attemptedRevision=preparationRevision;
                DockInteractionDiagnostics.Write("genie.apply",()=>new{handle=window.Handle.ToInt64(),minimize=false,revision=preparationRevision,cold});
                run.Apply();
            }
            async Task<bool> PrepareNativeRestore(bool cold)
            {
                bool ready=await WindowGenieHandoff.PrepareRestoredPresentationAsync(
                    ()=>{},CommitGenieFrame,()=>RestoreOnce(cold),()=>run.Native.IsRestoredAndVisible,
                    remaining=>WindowZoomSurface.PrepareSnapshotAsync(window.Handle,bounds.Value,false,requireFresh:true,waitMilliseconds:remaining,validateOnly:!cold),
                    NextGenieFrame,Preparing);
                DockInteractionDiagnostics.Write("genie.restore.prepared",()=>new{handle=window.Handle.ToInt64(),ready,cold});
                return ready;
            }
            if(minimize)
            {
                if(!await WindowZoomSurface.PrepareSnapshotAsync(window.Handle,bounds.Value,_genieRuns.Count==1))
                { if(Current()){run.Native.Dispose();Fallback("capture-unavailable");}return; }
            }
            else
            {
                bool cold=!WindowZoomSurface.HasUsableSnapshot(window.Handle);
                // A cached sheet can expand over the live desktop. Do not uncover
                // a restored maximized window under the still-narrow sheet.
                if(cold)
                {
                    background=run.Cover=CreateGenieRestoreCover(bounds.Value);
                    if(background==null){run.Native.Dispose();Fallback("cold-cover-unavailable");return;}
                    if (!intoIcon) model?.HoldMinimizedWindow(window.Handle,true);
                    nativeRestore=PrepareNativeRestore(true);
                    if(!await nativeRestore&&Preparing()){Skip("cold-prepare-unavailable",false);return;}
                    bounds=WindowZoomSurface.ReadBounds(window.Handle)??bounds;
                }
            }
            if(!Current())return;
            if(run.Revision!=preparationRevision)
            {
                // A click cancelled preparation before a first sheet was shown.
                // Apply only the newest intent, never the stale capture request.
                if(attemptedRevision!=run.Revision){attemptedRevision=run.Revision;run.Apply();}return;
            }
            if(!WindowZoomSurface.HasUsableSnapshot(window.Handle)){Fallback("capture-unavailable");return;}
            if (!intoIcon)
            {
                CaptureDockMorph();
                _linkedGenieTimeline = run.Timeline;
            }
            var layoutTarget = intoIcon ? AttachedGenieTarget(button) : PrepareWindowGenieLayout(button,window.Handle,minimize);
            var preparedTarget=restoreTarget??layoutTarget;
            if(preparedTarget==null){run.Native.Dispose();Fallback("target-detached");return;}
            var target=preparedTarget.Value;
            surface=WindowZoomSurface.Create(window.Handle,bounds.Value,target,_triggerEdge,minimize,showInitialFrame:false,refreshSnapshot:false);
            if(surface==null){run.Native.Dispose();Fallback("surface-unavailable");return;}
            _windowZooms[window.Handle]=surface;
            // Composite the sheet below the Dock and its acrylic, in front of
            // the source window. DWM now samples the moving sheet itself.
            if (!minimize) surface.SetDockLayer(GenieDockLayer());
            var targetButton = intoIcon ? button : this.GetVisualDescendants().OfType<Button>()
                .FirstOrDefault(b => b.DataContext is MinimizedWindowViewModel card && card.Handle == window.Handle) ?? button;
            void PresentSheet(double progress)
            {
                if (!intoIcon && _dockMorphActive) RenderDockMorphFrame(_dockMorphGeneration,false);
                // A persistent icon keeps its full area in both directions.
                // Follow hover/reflow each frame without removing its slot.
                var currentTarget = intoIcon || minimize
                    ? AttachedGenieTarget(targetButton) ?? target
                    : RestoreTargetAt(restoreAnchor,1-run.Timeline.LayoutProgress) ?? target;
                surface.Frame(progress, currentTarget, bend);
                if (!intoIcon)
                {
                    run.Reveal = surface.RevealProgress;
                    UpdateMinimizedThumbnails();
                }
            }
            int prepared=-1;
            var clock=Stopwatch.StartNew();
            while(Current())
            {
                if(!run.Timeline.Minimize&&attemptedRevision!=run.Revision&&!Win32WindowQuery.IsMinimized(window.Handle))break;
                if(prepared==run.Revision&&run.Timeline.Minimize&&!Win32WindowQuery.IsMinimized(window.Handle))
                {
                    // An external restore supersedes our minimize. Do not
                    // re-minimize that window to complete an obsolete request.
                    break;
                }
                if(prepared!=run.Revision)
                {
                    int revision=run.Revision;bool direction=run.Timeline.Minimize;
                    bool Same()=>Current()&&run.Revision==revision;
                    void ApplyNative()
                    {
                        if(Win32WindowQuery.IsMinimized(window.Handle)==direction)return;
                        attemptedRevision=revision;DockInteractionDiagnostics.Write("genie.apply",()=>new{handle=window.Handle.ToInt64(),minimize=direction,revision});run.Apply();
                    }
                    bool ready;
                    if(direction)
                        ready=await WindowGenieHandoff.CoverThenApplyAsync(()=>PresentSheet(run.Timeline.SheetProgress),CommitGenieFrame,
                            ApplyNative,()=>Win32WindowQuery.IsMinimized(window.Handle),NextGenieFrame,Same);
                    else ready=true; // Keep the source minimized until its full-size cover is ready.
                    if(!Current())break;
                    if(!Same())continue;
                    if(!ready)
                    {
                        GenieFailures.Record(window.Handle,direction,"native-minimize-not-ready",run.Timeline.Progress);
                        // Retire the copy and restore native policy before fallback.
                        surface.Dispose();run.Native.Dispose();
                        if(attemptedRevision!=run.Revision){attemptedRevision=run.Revision;run.Apply();}
                        break;
                    }
                    prepared=revision;clock.Restart();
                }
                double elapsed=clock.Elapsed.TotalMilliseconds;clock.Restart();run.Timeline.Advance(elapsed);
                PresentSheet(run.Timeline.SheetProgress);
                DockInteractionDiagnostics.Write("genie.frame",()=>new{handle=window.Handle.ToInt64(),phase=run.Timeline.Progress,minimize=run.Timeline.Minimize,target});
                if(run.Timeline.Complete)
                {
                    if(run.Timeline.Minimize)break;
                    int revision=run.Revision;
                    bool Same()=>Current()&&revision==run.Revision;
                    // The terminal frame is already drawn. Keep it on top
                    // until the restored native frame is valid.
                    surface.EnsureAboveSource();
                    bool ready=await (nativeRestore??PrepareNativeRestore(false));
                    if(!Same()){if(Current())continue;break;}
                    if(!ready)GenieFailures.Record(window.Handle,false,"native-restore-not-ready",run.Timeline.Progress);
                    ReconcileDockLayer();
                    surface.SetDockLayer(GenieDockLayer());
                    bool handed=await WindowGenieHandoff.RevealAsync(surface.EnsureAboveSource,CommitGenieFrame,Same);
                    if(handed)break;
                    if(Current())continue;
                    break;
                }
                await NextGenieFrame();
            }
        }
        catch(Exception error)
        {
            if(error is UnauthorizedAccessException)throw;
            CrashLogger.Log($"WINDOW ANIMATION FALLBACK: {error}");
            surface?.Dispose();run.Native?.Dispose();
            if(attemptedRevision!=run.Revision&&!run.Cancelled&&!_dockClosed&&User32.IsWindow(window.Handle)){attemptedRevision=run.Revision;run.Apply();}
        }
        finally
        {
            background?.Dispose();surface?.Dispose();run.Native?.Dispose();
            if(_genieRuns.TryGetValue(window.Handle,out var current)&&ReferenceEquals(current,run))
            {
                _genieRuns.Remove(window.Handle);_windowZooms.Remove(window.Handle);
                if (!_dockClosed && _genieRuns.Count == 0) ScheduleSnapshotExpiry();
                if(ReferenceEquals(_linkedGenieTimeline,run.Timeline))_linkedGenieTimeline=null;
                if(!_dockClosed)
                {
                    if (!run.Cancelled && !run.Timeline.Minimize && User32.IsWindow(window.Handle)
                        && !Win32WindowQuery.IsMinimized(window.Handle))
                        _minimizeInterceptor?.AfterRestore(window.Handle);
                    if (!intoIcon) CaptureDockMorph();
                    model?.CompleteMinimizedWindowFlight(window.Handle,User32.IsWindow(window.Handle)&&Win32WindowQuery.IsMinimized(window.Handle));
                    if (!intoIcon)
                    {
                        model?.SetGenieRestoring(window.Handle,false);
                        QueueDockPosition();
                    }
                }
            }
            if(pause)ResumeAutoHideAfterGenie();
            DockInteractionDiagnostics.Write("genie.end",()=>new{handle=window.Handle.ToInt64(),phase=run.Timeline.Progress,minimize=run.Timeline.Minimize,cancelled=run.Cancelled});
        }
    }
    private IntPtr GenieDockLayer()
    {
        if (!IsVisible || _shellPopupForeground || (_autoConfigured && _autoController.Progress <= 0))
            return IntPtr.Zero;
        var layer = _glassSurface?.BackdropHandle ?? IntPtr.Zero;
        return layer != IntPtr.Zero ? layer : TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
    }

    private WindowGenieOcclusionCover? CreateGenieRestoreCover(WindowZoomRect window)
    {
        var bar = this.FindControl<Border>("DockSurface");
        var layer = GenieDockLayer();
        var frame = new System.Drawing.Rectangle(window.X,window.Y,window.Width,window.Height);
        var area = System.Windows.Forms.Screen.FromRectangle(frame).Bounds;
        return WindowGenieOcclusionCover.Create(new(area.X,area.Y,area.Width,area.Height),
            layer != IntPtr.Zero && bar != null ? WindowGenieTargetBounds(bar) : null, layer);
    }

    private WindowZoomRect? PrepareWindowGenieLayout(Button? button,IntPtr handle,bool minimize)
    {
        // Restoring removes this visual from the collection. Freeze its current
        // screen rectangle before committing the shrinking Dock layout.
        var restoreTarget=minimize?null:AttachedGenieTarget(button);
        var model=DataContext as CedroModernDock.ViewModels.MainWindowViewModel;
        if(minimize)model?.MarkWindowMinimized(handle);
        if(!minimize)model?.SetGenieRestoring(handle,true);
        QueueDockPosition();CommitPendingGenieLayout();
        if(minimize)
            button=this.GetVisualDescendants().OfType<Button>().FirstOrDefault(b=>b.DataContext is CedroModernDock.ViewModels.MinimizedWindowViewModel card&&card.Handle==handle)??button;
        return restoreTarget??AttachedGenieTarget(button);
    }
    private sealed record RestoreTarget(Control Neighbor,WindowZoomRect NeighborFrom,WindowZoomRect IconFrom,bool Next,double Gap);
    private RestoreTarget? CaptureRestoreTarget(Button? button)
    {
        if(button==null||AttachedGenieTarget(button) is not {} rect)return null;
        int index=Array.FindIndex(_waveIcons,i=>ReferenceEquals(i.Control,button));if(index<0)return null;
        bool next=index+1<_waveIcons.Length;int neighbor=next?index+1:index-1;if(neighbor<0)return null;
        var control=_waveIcons[neighbor].Control;var from=WindowGenieTargetBounds(control);
        double gap=WaveVertical?(next?rect.Y+rect.Height-from.Y:rect.Y-from.Y-from.Height)
            :(next?rect.X+rect.Width-from.X:rect.X-from.X-from.Width);
        return new(control,from,rect,next,gap);
    }
    private WindowZoomRect? RestoreTargetAt(RestoreTarget? anchor,double slot)
    {
        if(anchor==null||!ReferenceEquals(anchor.Neighbor.GetVisualRoot(),this))return null;
        var now=WindowGenieTargetBounds(anchor.Neighbor);var icon=anchor.IconFrom;slot=Math.Clamp(slot,0,1);
        if(WaveVertical)
        {
            int height=Math.Max(1,(int)Math.Round(icon.Height*slot));
            int y=(int)Math.Round(anchor.Next?now.Y+anchor.Gap-height:now.Y+now.Height+anchor.Gap);
            return new(icon.X+now.X-anchor.NeighborFrom.X,y,icon.Width,height);
        }
        int width=Math.Max(1,(int)Math.Round(icon.Width*slot));
        int x=(int)Math.Round(anchor.Next?now.X+anchor.Gap-width:now.X+now.Width+anchor.Gap);
        return new(x,icon.Y+now.Y-anchor.NeighborFrom.Y,width,icon.Height);
    }
    private WindowZoomRect? AttachedGenieTarget(Button? button)
    {
        Control? image=button?.DataContext is CedroModernDock.ViewModels.MinimizedWindowViewModel
            ?button.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Name=="WindowThumbnail")
            :button?.GetVisualDescendants().OfType<Image>().FirstOrDefault();
        return image!=null&&ReferenceEquals(image.GetVisualRoot(),this)&&IsVisible?WindowGenieTargetBounds(image):null;
    }
    private WindowZoomRect WindowGenieTargetBounds(Control image)
    {
        var p=image.PointToScreen(default);var q=image.PointToScreen(new Point(image.Bounds.Width,image.Bounds.Height));
        return new(p.X,p.Y,Math.Max(1,q.X-p.X),Math.Max(1,q.Y-p.Y));
    }
    private WindowZoomRect GenieIconBounds(Control image)
    {
        var from=image.PointToScreen(default);var to=image.PointToScreen(new Point(image.Bounds.Width,image.Bounds.Height));var stable=StableDockPosition;
        return new(from.X+stable.X-Position.X,from.Y+stable.Y-Position.Y,Math.Max(1,to.X-from.X),Math.Max(1,to.Y-from.Y));
    }
    private static async Task CommitGenieFrame()
    {
        // DwmFlush acknowledges this process's submitted composition changes;
        // it is not RedrawWindow or a forced desktop repaint.
        await Task.Run(WindowZoomSurface.PresentFrame);
        DockInteractionDiagnostics.Write("genie.committed",()=>new{});
    }
    private async Task NextGenieFrame()
    {
        var frame=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);RequestAnimationFrame(_=>frame.TrySetResult());
        await Task.WhenAny(frame.Task,Task.Delay(25));
    }
    private readonly Avalonia.Threading.DispatcherTimer _preloadExpiry = new()
        { Interval = TimeSpan.FromSeconds(12) };
    private void ScheduleSnapshotExpiry()
    {
        _preloadExpiry.Stop();
        _preloadExpiry.Start();
    }

    private void InitializeGenieCapture()
    {
        DockInteractionDiagnostics.Write("genie.capture.initialize",()=>new{platform=TryGetPlatformHandle()?.HandleDescriptor,reduceMotion=_systemReduceMotion});
        _preloadExpiry.Tick += (_, _) =>
        {
            if (_genieRuns.Count != 0) return;
            _preloadExpiry.Stop();
            WindowZoomSurface.ReleaseIdlePreloads();
        };
        PointerEntered+=(_,_)=>PrepareForegroundGenie();
        if(TryGetPlatformHandle()?.HandleDescriptor!="HWND")return;
        _minimizeInterceptor=new(()=>!_dockClosed&&!_systemReduceMotion,
            hwnd=>Avalonia.Threading.Dispatcher.UIThread.Post(()=>
            {
                if(_dockClosed||!User32.IsWindow(hwnd))return;
                var button = WindowOwnerButton(hwnd);
                _=StartWindowZoom(button,new WindowInfo(hwnd,""),true,()=>Win32WindowQuery.MinimizeWindow(hwnd));
            }));
        if(DataContext is CedroModernDock.ViewModels.MainWindowViewModel initial)_minimizeInterceptor.UpdateTargets(initial.WindowIconHandles);
    }
    private void PrepareForegroundGenie()
    {
        if(_dockClosed)return;
        WindowZoomSurface.PruneSnapshots();
        if(DataContext is not CedroModernDock.ViewModels.MainWindowViewModel model)return;
        _minimizeInterceptor?.UpdateTargets(model.WindowIconHandles);
        if(_genieRuns.Count>0)return;
        var handle=Win32WindowQuery.GetForegroundTaskbarWindow();
        if(model.FindWindowIconOwner(handle)==null||Win32WindowQuery.IsMinimized(handle))return;
        var bounds=WindowZoomSurface.ReadBounds(handle);if(bounds==null)return;
        try
        {
            if (WindowZoomSurface.PreloadSnapshot(handle, bounds.Value))
            {
                ScheduleSnapshotExpiry();
            }
        }
        catch(Exception error){Debug.WriteLine(error);}
    }
    private void OnSystemWindowMinimized(IntPtr window)
    {
        if(_dockClosed||DataContext is not CedroModernDock.ViewModels.MainWindowViewModel model)return;
        if(_genieRuns.ContainsKey(window))return;
        model.MarkWindowMinimized(window);
        if(!_systemReduceMotion)
            GenieFailures.Record(window,true,"unintercepted-native-minimize",0);
    }
    private void CancelWindowZooms()
    {
        _preloadExpiry.Stop();
        _minimizeInterceptor?.Dispose();_minimizeInterceptor=null;
        foreach(var run in _genieRuns.Values){run.Cancelled=true;++run.Revision;run.Cover?.Dispose();run.Native?.Dispose();}
        foreach(var surface in _windowZooms.Values)surface?.Dispose();
        _windowZooms.Clear();_genieRuns.Clear();_linkedGenieTimeline=null;WindowZoomSurface.ClearSnapshots();
    }
}
