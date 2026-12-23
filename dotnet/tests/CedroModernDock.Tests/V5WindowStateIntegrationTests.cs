using System.Diagnostics;
using System.Reflection;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Native;
using CedroModernDock.Infrastructure.Windows.Persistence;
using CedroModernDock.ViewModels;
using CedroModernDock.Views;

namespace CedroModernDock.Tests;

public class V5WindowStateIntegrationTests
{
    [AvaloniaFact]
    public void ActivatingSmallWindowOutsideVisibleDockDoesNotScheduleHide()
    {
        using var fixture = new Fixture();
        var screen = fixture.Monitor;
        fixture.Window.CurrentWindow = Visible(new(screen.MinX + 10, screen.MinY + 10,
            Math.Max(20, screen.Width / 3), Math.Max(20, screen.Height / 3)));
        Assert.False(DesktopWindowPolicy.OccupiesMonitor(fixture.Window.CurrentWindow.Value, fixture.VisibleDock));
        fixture.ForegroundChanged(true);
        Assert.Equal(DockVisibilityState.Visible, fixture.Window.VisibilityState);
        Assert.Equal(fixture.Window.StableDockPosition, fixture.Window.Position);
    }

    [AvaloniaFact]
    public async Task HideDeadlineRechecksActualWindowsBeforeMovingVisibleDock()
    {
        using var fixture = new Fixture();
        fixture.Window.CurrentWindow = Visible(fixture.Monitor);
        fixture.ForegroundChanged(true);
        Assert.Equal(DockVisibilityState.WaitingToHide, fixture.Window.VisibilityState);
        var stable = fixture.Window.StableDockPosition;
        var moved = new List<PixelPoint>();
        fixture.Window.PositionChanged += (_, _) => moved.Add(fixture.Window.Position);
        // The last ordinary window disappears before the deadline, while its
        // close/foreground notification is still queued elsewhere. Change only
        // the platform snapshot; do not inject a refresh or fabricate an animation.
        fixture.Window.CurrentWindow = null;
        await PumpFor(TimeSpan.FromMilliseconds(700), fixture);
        Assert.True(moved.All(position => position == stable),
            $"Dock moved before rechecking current windows: {string.Join(" -> ", moved)}");
        Assert.Equal(stable, fixture.Window.Position);
        Assert.Equal(DockVisibilityState.Visible, fixture.Window.VisibilityState);
    }

    [AvaloniaFact]
    public async Task ClosingLastOccluderWhileHiddenShowsOnceAndStaysAtStableAnchor()
    {
        using var fixture = new Fixture();
        fixture.Window.CurrentWindow = Visible(fixture.Monitor);
        fixture.ForegroundChanged(true);
        await PumpFor(TimeSpan.FromMilliseconds(750), fixture);
        Assert.Equal(DockVisibilityState.Hidden, fixture.Window.VisibilityState);
        fixture.Window.CurrentWindow = null;
        fixture.ForegroundChanged(false);
        await PumpFor(TimeSpan.FromMilliseconds(450), fixture);
        Assert.Equal(DockVisibilityState.Visible, fixture.Window.VisibilityState);
        Assert.Equal(fixture.Window.StableDockPosition, fixture.Window.Position);
        var stable = fixture.Window.Position;
        var moved = new List<PixelPoint>();
        fixture.Window.PositionChanged += (_, _) => moved.Add(fixture.Window.Position);
        await PumpFor(TimeSpan.FromMilliseconds(450), fixture);
        Assert.True(moved.All(position => position == stable));
        Assert.Equal(DockVisibilityState.Visible, fixture.Window.VisibilityState);
    }

    [AvaloniaFact]
    public void DesktopFocusDoesNotOverrideAnotherVisibleOccluder()
    {
        using var fixture=new Fixture();
        fixture.Window.CurrentWindow=Visible(fixture.Monitor);
        fixture.ForegroundChanged(false);
        Assert.Equal(DockVisibilityState.WaitingToHide,fixture.Window.VisibilityState);
    }
    private static DesktopWindowFacts Visible(ScreenBounds bounds) => new(true, false, false, false, false, false, true, bounds);
    private static async Task PumpFor(TimeSpan duration, Fixture fixture)
    {
        var elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < duration)
        {
            await Task.Delay(20);
            fixture.Settle();
        }
    }

    private sealed class WindowSnapshotDock : MainWindow
    {
        public DesktopWindowFacts? CurrentWindow { get; set; }
        protected override bool ReadVisibleApplication(ScreenBounds bounds) =>
            CurrentWindow is {} window && DesktopWindowPolicy.OccupiesMonitor(window, bounds);
    }

    private sealed class Fixture : IDisposable
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "cedro-v5-window-state-" + Guid.NewGuid().ToString("N"));
        public MainWindowViewModel Vm { get; }
        public WindowSnapshotDock Window { get; }
        public ScreenBounds Monitor => (ScreenBounds)typeof(MainWindow).GetField("_monitorBounds", Flags)!.GetValue(Window)!;
        public ScreenBounds VisibleDock => new(Window.StableDockPosition.X, Window.StableDockPosition.Y,
            Window.ClientSize.Width * Window.RenderScaling, Window.ClientSize.Height * Window.RenderScaling);
        public Fixture()
        {
            var repository = new JsonDockRepository(Path.Combine(_directory, "config.json"));
            repository.Save(new DockModel
            {
                IconsSize = 32, SpacingBetweenIcons = 5, BottomFlush = true,
                AutoHide = DockAutoHideModel.CreateFixedProfile(enabled: true),
                Items = Enumerable.Range(0, 3).Select(i => (DockItem)new DockProgramItemModel($"App{i}", $@"D:\test\{i}.exe")).ToList()
            });
            var dock = new DockService(repository);
            var noLaunch = new NoLaunch();
            var services = new AppServices(dock, new DockAppearanceService(dock), new DockPositioningService(dock, new ScreenProvider()),
                new DockItemActionService(noLaunch, noLaunch, noLaunch), new WindowPreviewService(new NoWindows()), new NoIcons(), new LocalizationService(dock));
            Vm = new MainWindowViewModel(services);
            Window = new WindowSnapshotDock { DataContext = Vm };
            Window.SetAppServices(services);
            Window.Show();
            Vm.UpdateDockUI();
            Settle();
            Assert.True(Monitor.Width > 0 && Monitor.Height > 0);
            Assert.True(VisibleDock.Width > 0 && VisibleDock.Height > 0);
        }
        public void ForegroundChanged(bool ordinary) => typeof(MainWindow).GetMethod("OnForegroundContext", Flags)!
            .Invoke(Window, new object[] { new ForegroundContext(ordinary, false, false) });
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