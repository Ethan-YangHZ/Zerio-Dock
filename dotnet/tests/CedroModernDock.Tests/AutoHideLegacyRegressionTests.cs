using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Persistence;
using CedroModernDock.ViewModels;
using CedroModernDock.Views;
using System.Reflection;

namespace CedroModernDock.Tests;

public class AutoHideLegacyRegressionTests
{
    [AvaloniaFact]
    public async Task HiddenDockAlsoHidesItsSeparateGlassWindow()
    {
        using var fixture = new Fixture();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var glass = (GlassSurface)typeof(MainWindow).GetField("_glassSurface", flags)!.GetValue(fixture.Window)!;
        glass.SetEnabled(true);
        // Headless has no compositor window. Supply the real Window lifecycle
        // object to prove the auto-hide controller also dismisses that layer.
        var backdrop = new Avalonia.Controls.Window();
        typeof(GlassSurface).GetField("_backdrop", flags)!.SetValue(glass, backdrop);
        backdrop.Show();
        fixture.Slide(false);
        await Task.Delay(450); fixture.Settle();
        Assert.Equal(DockVisibilityState.Hidden, fixture.Window.VisibilityState);
        Assert.False(backdrop.IsVisible);
        Assert.True(glass.IsEnabled); // Auto-hide must not turn the theme off.
        glass.Refresh(); fixture.Settle();
        Assert.False(backdrop.IsVisible);
        fixture.Slide(true);
        await Task.Delay(450); fixture.Settle();
        Assert.True(glass.IsPresentationVisible);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IconSizeRemeasureDuringSlidePreservesMotionInsteadOfSnappingToAnEndpoint(bool showing)
    {
        using var fixture = new Fixture();
        var window = fixture.Window;
        var visible = window.StableDockPosition;
        fixture.Slide(false);
        if (showing)
        {
            await Task.Delay(450);
            fixture.Settle();
            Assert.Equal(DockVisibilityState.Hidden, window.VisibilityState);
            fixture.Slide(true);
        }

        // Sample the real finite animation after at least one native dispatcher tick.
        // No fabricated progress, endpoints or timer events are injected.
        await Task.Delay(110);
        fixture.Settle();
        var before = window.Position;
        Assert.NotEqual(visible, before);
        Assert.Equal(showing ? DockVisibilityState.Showing : DockVisibilityState.Hiding, window.VisibilityState);
        var oldSize = window.ClientSize;

        var measured = System.Diagnostics.Stopwatch.StartNew();
        fixture.Services.AppearanceService.SetIconsSize(64);
        fixture.Vm.UpdateDockUI();
        fixture.Settle();
        Assert.NotEqual(oldSize, window.ClientSize);
        measured.Stop();
        // Layout takes real time while the animation continues. The maximum
        // cubic easing speed is 3 * distance / duration, rather than a fixed
        // pixel budget that fails on a slower dispatcher or loaded machine.
        var hidden = (PixelPoint)typeof(MainWindow).GetField("_hiddenAnchor", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        var distance = Math.Max(oldSize.Height, window.ClientSize.Height) * window.RenderScaling + Math.Abs(hidden.Y - window.StableDockPosition.Y);
        var movementBudget = 2 + 3 * distance / 320 * measured.Elapsed.TotalMilliseconds;
        Assert.True(Math.Abs(window.Position.Y - before.Y) <= movementBudget,
            $"Layout jumped from {before} to {window.Position} during {(showing ? "show" : "hide")} after icon-size change ({measured.Elapsed.TotalMilliseconds:F1} ms; budget {movementBudget:F1} px).");
        Assert.Equal(showing ? DockVisibilityState.Showing : DockVisibilityState.Hiding, window.VisibilityState);

        await Task.Delay(450);
        fixture.Settle();
        // The new explicit wait is fully visible while the pointer remains outside.
        Assert.Equal(showing ? DockVisibilityState.WaitingToHide : DockVisibilityState.Hidden, window.VisibilityState);
        if (showing) Assert.Equal(window.StableDockPosition, window.Position);
        else Assert.NotEqual(window.StableDockPosition, window.Position);
    }

    [AvaloniaFact]
    public void StaleMonitorClipReleaseDoesNotClearReenabledDockRegion()
    {
        using var fixture=new Fixture();
        var window=fixture.Window;
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        Assert.True((bool)typeof(MainWindow).GetField("_autoConfigured",flags)!.GetValue(window)!);
        var clip=typeof(MainWindow).GetField("_appliedMonitorClip",flags)!;
        var currentRegion=new ScreenBounds(0,0,12,12);
        clip.SetValue(window,currentRegion);
        // Execute the old queued cleanup after auto-hide has been re-enabled.
        // The current region belongs to the active configuration and must survive.
        typeof(MainWindow).GetMethod("ReleaseMonitorClip",flags)!.Invoke(window,new object[]{2});
        Assert.Equal(currentRegion,clip.GetValue(window));
    }
    [AvaloniaFact]
    public void GlassIsDismissedBeforeTheFinalHiddenWindowMove()
    {
        using var f=new Fixture();var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var glass=(GlassSurface)typeof(MainWindow).GetField("_glassSurface",flags)!.GetValue(f.Window)!;glass.SetEnabled(true);
        var backdrop=new Avalonia.Controls.Window();typeof(GlassSurface).GetField("_backdrop",flags)!.SetValue(glass,backdrop);backdrop.Show();
        f.Services.DockService.GetDock().AutoHide.AnimationsEnabled=false;f.Refresh();
        bool? glassVisibleDuringMove=null;
        f.Window.PositionChanged+=(_,_)=>{if(f.Window.VisibilityState==DockVisibilityState.Hidden)glassVisibleDuringMove=glass.IsPresentationVisible;};
        f.Slide(false);f.Settle();
        Assert.Equal(DockVisibilityState.Hidden,f.Window.VisibilityState);Assert.False(glassVisibleDuringMove??true);Assert.False(backdrop.IsVisible);
    }
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void EdgeWakeRefreshesStaleFullscreenOrShellPopupWithoutAnotherForegroundEvent(bool shell)
    {
        using var f=new Fixture();var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        f.Services.DockService.GetDock().AutoHide.AnimationsEnabled=false;f.Services.DockService.GetDock().AutoHide.ShowDelay=0;f.Refresh();f.Slide(false);
        typeof(MainWindow).GetField(shell?"_shellPopupForeground":"_fullscreenForeground",flags)!.SetValue(f.Window,true);
        typeof(MainWindow).GetField("_edgePointer",flags)!.SetValue(f.Window,true);
        f.Window.WakeContext=new(false,false,false);f.Refresh();
        Assert.Equal(1,f.Window.WakeReads);Assert.False((bool)typeof(MainWindow).GetField(shell?"_shellPopupForeground":"_fullscreenForeground",flags)!.GetValue(f.Window)!);
        Assert.Equal(DockVisibilityState.Visible,f.Window.VisibilityState);Assert.Equal(f.Window.StableDockPosition,f.Window.Position);
    }
    [AvaloniaFact]
    public void EdgeWakeCanRevealOverAnActuallyActiveFullscreenWindow()
    {
        using var f=new Fixture();var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        f.Services.DockService.GetDock().AutoHide.AnimationsEnabled=false;f.Refresh();f.Slide(false);
        typeof(MainWindow).GetField("_fullscreenForeground",flags)!.SetValue(f.Window,true);typeof(MainWindow).GetField("_edgePointer",flags)!.SetValue(f.Window,true);
        f.Services.DockService.GetDock().AutoHide.ShowDelay=0;
        f.Services.DockService.GetDock().AutoHide.FullscreenShowDelay=0;
        f.Window.WakeContext=new(true,false,true);f.Refresh();
        Assert.Equal(DockVisibilityState.Visible,f.Window.VisibilityState);
        Assert.True(f.Window.Topmost);
    }
    [AvaloniaFact]
    public void FullscreenWakePlacesTheDockBeforePublishingItsOverlay()
    {
        using var f=new Fixture();
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var settings=f.Services.DockService.GetDock().AutoHide;
        settings.AnimationsEnabled=false;
        settings.FullscreenShowDelay=0;
        f.Refresh();f.Slide(false);
        var hidden=f.Window.Position;
        Assert.NotEqual(f.Window.StableDockPosition,hidden);

        f.Window.LayerCommits.Clear();
        f.Window.WakeContext=new(true,false,true);
        typeof(MainWindow).GetField("_edgePointer",flags)!.SetValue(f.Window,true);
        f.Refresh();

        var commit=Assert.Single(f.Window.LayerCommits);
        Assert.True(commit.Fullscreen);
        Assert.Equal(f.Window.StableDockPosition,commit.Position);
        Assert.NotEqual(hidden,commit.Position);
        f.Refresh();
        Assert.Single(f.Window.LayerCommits);
    }
    [AvaloniaFact]
    public void ActiveFullscreenCanReclaimACoveredDockWithoutAnotherShowAnimation()
    {
        using var f=new Fixture();
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var settings=f.Services.DockService.GetDock().AutoHide;
        settings.AnimationsEnabled=false;
        settings.FullscreenShowDelay=0;
        f.Refresh();f.Slide(false);
        f.Window.WakeContext=new(true,false,true);
        typeof(MainWindow).GetField("_edgePointer",flags)!.SetValue(f.Window,true);
        f.Refresh();
        Assert.Equal(DockVisibilityState.Visible,f.Window.VisibilityState);
        Assert.True(f.Window.Topmost);

        f.Window.LayerCommits.Clear();
        f.Window.CoveredByFullscreen=true;
        f.Refresh();
        Assert.Equal(f.Window.StableDockPosition,Assert.Single(f.Window.LayerCommits).Position);
        Assert.Equal(DockVisibilityState.Visible,f.Window.VisibilityState);

        f.Window.CoveredByFullscreen=false;
        f.Refresh();
        Assert.Single(f.Window.LayerCommits);
    }
    [AvaloniaFact]public void FullscreenEdgeUsesTheFixedDelayBeforeRevealing()
    {
        using var f=new Fixture();var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var settings=f.Services.DockService.GetDock().AutoHide!;settings.ShowDelay=0;settings.AnimationsEnabled=false;
        f.Refresh();f.Slide(false);typeof(MainWindow).GetField("_edgePointer",flags)!.SetValue(f.Window,true);
        f.Window.WakeContext=new(true,false,true);f.Refresh();
        Assert.Equal(DockVisibilityState.WaitingToShow,f.Window.VisibilityState);
        var controller=(AutoHideController)typeof(MainWindow).GetField("_autoController",flags)!.GetValue(f.Window)!;
        double now=(double)typeof(MainWindow).GetProperty("AutoNow",flags)!.GetValue(f.Window)!;
        Assert.InRange(controller.NextDeadline!.Value-now,300,400);
        settings.FullscreenShowDelay=0;f.Refresh();Assert.Equal(DockVisibilityState.Visible,f.Window.VisibilityState);
    }
    [AvaloniaFact]
    public void DisablingAutoHideDuringFullscreenKeepsDockAboveTheApplication()
    {
        using var f=new Fixture();var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        typeof(MainWindow).GetMethod("OnForegroundContext",flags)!.Invoke(f.Window,
            new object[]{new CedroModernDock.Infrastructure.Windows.Native.ForegroundContext(true,false,true)});
        f.Services.DockService.GetDock().AutoHide.DisplayMode=DockDisplayMode.AlwaysVisible;
        typeof(MainWindow).GetMethod("ApplyDockPosition",flags)!.Invoke(f.Window,new object[]{true});
        Assert.True(f.Window.Topmost);
        Assert.Equal(DockVisibilityState.Visible,f.Window.VisibilityState);
        Assert.Equal(f.Window.StableDockPosition,f.Window.Position);
    }
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void EdgeWakeRepairsCoveredVisibleDockAfterMissedForegroundNotification(bool fullscreen)
    {
        using var f=new Fixture();var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        // A click/preview keeps progress at one while the shell temporarily
        // lowers the Dock. No new foreground event arrives after restoration.
        typeof(MainWindow).GetMethod("ApplyForegroundContext",flags)!.Invoke(f.Window,
            new object[]{new CedroModernDock.Infrastructure.Windows.Native.ForegroundContext(true,!fullscreen,fullscreen)});
        f.Window.Topmost=false; // Simulate a stale native layer after the restore.
        Assert.False(f.Window.Topmost);
        Assert.Equal(f.Window.StableDockPosition,f.Window.Position);
        typeof(MainWindow).GetField("_edgePointer",flags)!.SetValue(f.Window,true);
        f.Window.WakeContext=new(true,false,false);
        int reads=f.Window.WakeReads;
        f.Refresh();
        Assert.True(f.Window.WakeReads>reads);
        Assert.True(f.Window.Topmost);
        Assert.False((bool)typeof(MainWindow).GetField("_fullscreenForeground",flags)!.GetValue(f.Window)!);
    }
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void ForegroundHandoffReclaimsVisibleHostWithoutForcingHiddenDockOpen(bool fullscreen)
    {
        using var f = new Fixture();
        var settings = f.Services.DockService.GetDock().AutoHide!;
        settings.AnimationsEnabled = false;
        f.Refresh();
        f.Slide(true);
        var changed = typeof(MainWindow).GetMethod("OnForegroundContext",BindingFlags.Instance|BindingFlags.NonPublic)!;
        void Change(bool shell) => changed.Invoke(f.Window,[new CedroModernDock.Infrastructure.Windows.Native.ForegroundContext(true,shell,fullscreen)]);
        f.Window.CoveredByFullscreen = true;
        f.Window.LayerCommits.Clear();
        Change(false);
        Assert.NotEmpty(f.Window.LayerCommits);
        Assert.All(f.Window.LayerCommits, c=>Assert.Equal(f.Window.StableDockPosition,c.Position));
        f.Window.LayerCommits.Clear();
        Change(true);
        Assert.Empty(f.Window.LayerCommits);
        f.Slide(false);
        Assert.Equal(DockVisibilityState.Hidden, f.Window.VisibilityState);
        Change(false);
        Assert.Empty(f.Window.LayerCommits);
        Assert.Equal(DockVisibilityState.Hidden, f.Window.VisibilityState);
    }

    private sealed class RecoveryWindow:MainWindow
    {
        public CedroModernDock.Infrastructure.Windows.Native.ForegroundContext? WakeContext;
        public int WakeReads;
        public bool CoveredByFullscreen;
        protected override bool IsDockBehindFullscreenWindow()=>CoveredByFullscreen;
        public List<(bool Fullscreen,PixelPoint Position)> LayerCommits { get; }=new();
        protected override void CommitAutoHideRevealLayer(bool fullscreen)=>LayerCommits.Add((fullscreen,Position));
        protected override CedroModernDock.Infrastructure.Windows.Native.ForegroundContext? ReadWakeForegroundContext(){WakeReads++;return WakeContext;}
    }
    private sealed class Fixture : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "cedro-autohide-regression-" + Guid.NewGuid().ToString("N"));
        public AppServices Services { get; }
        public MainWindowViewModel Vm { get; }
        public RecoveryWindow Window { get; }
        public Fixture()
        {
            var repository = new JsonDockRepository(Path.Combine(_directory, "config.json"));
            repository.Save(new DockModel
            {
                IconsSize = 32, SpacingBetweenIcons = 5,
                AutoHide = DockAutoHideModel.CreateFixedProfile(enabled: true),
                Items = Enumerable.Range(0, 10).Select(i => (DockItem)new DockProgramItemModel($"App{i}", $@"D:\test\{i}.exe")).ToList()
            });
            var dock = new DockService(repository);
            dock.GetDock().AutoHide!.HideDelay = 5000;
            dock.GetDock().AutoHide!.ShowDuration = 320;
            dock.GetDock().AutoHide!.HideDuration = 320;
            var noLaunch = new NoLaunch();
            Services = new AppServices(dock, new DockAppearanceService(dock), new DockPositioningService(dock, new ScreenProvider()),
                new DockItemActionService(noLaunch, noLaunch, noLaunch), new WindowPreviewService(new NoWindows()), new NoIcons(), new LocalizationService(dock));
            Vm = new MainWindowViewModel(Services);
            Window = new RecoveryWindow { DataContext = Vm };
            Window.SetAppServices(Services);
            // These motion tests run with a visible ordinary application on the target screen.
            typeof(MainWindow).GetField("_ordinaryForeground",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.SetValue(Window,true);
            Window.Show();
            Vm.UpdateDockUI();
            Settle();
        }
        public void Slide(bool show) => typeof(MainWindow).GetMethod("StartSlide", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Window, new object[] { show });
        public void Refresh()=>typeof(MainWindow).GetMethod("RefreshAutoHide",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(Window,null);
        public void Settle() { Dispatcher.UIThread.RunJobs(); Window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); Window.UpdateLayout(); }
        public void Dispose() { Window.Close(); Vm.Shutdown(); Directory.Delete(_directory, true); }
    }
    private sealed class ScreenProvider : IScreenBoundsProvider
    {
        public ScreenBounds GetPrimaryScreenBounds() => new(0, 0, 1920, 1080);
    }
    private sealed class NoIcons : IIconGateway
    {
        public string? ResolveProgramIcon(string path) => null;
        public string? ResolveFolderIcon(string path) => null;
        public void CacheProgramIcon(string path) { }
        public void CacheFolderIcon(string path) { }
    }
    private sealed class NoWindows : IWindowQueryGateway
    {
        public List<WindowInfo> FindOpenWindows(string? path) => new();
        public List<RunningWindowInfo> FindTaskbarWindows() => new();
        public void Activate(WindowInfo info) { }
        public void Close(WindowInfo info) { }
    }
    private sealed class NoLaunch : IProgramLauncher, IFolderLauncher, IWindowsModuleLauncher
    {
        public bool Launch(string path, string label) => false;
        void IFolderLauncher.Launch(string path, string label) { }
        void IWindowsModuleLauncher.Launch(string module, string label) { }
    }
}
