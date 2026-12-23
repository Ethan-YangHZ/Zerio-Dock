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

public class V4RevealRegressionTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HiddenDockRecoversEdgeEntryWhenSensorPointerEventIsLost(bool animations)
    {
        using var fixture = new Fixture(animations);
        fixture.Slide(false);
        await Until(() => fixture.Window.VisibilityState == DockVisibilityState.Hidden, fixture);
        Assert.Equal(DockVisibilityState.Hidden, fixture.Window.VisibilityState);

        // Replace only the platform cursor input boundary in headless mode.
        // A transparent sensor covered by another surface can lose PointerEntered:
        // the cursor is now in the edge zone, but no routed event invokes Refresh.
        fixture.SetEdgePointer(true);
        await Until(() => fixture.Window.VisibilityState is DockVisibilityState.Showing or DockVisibilityState.Visible, fixture);

        Assert.True(fixture.Window.VisibilityState is DockVisibilityState.Showing or DockVisibilityState.Visible,
            $"Dock stayed {fixture.Window.VisibilityState} after edge entry without a sensor event; an idle hidden Dock must independently sample its reveal input.");
        await Until(() => fixture.Window.VisibilityState == DockVisibilityState.Visible, fixture);
        Assert.Equal(fixture.Window.StableDockPosition, fixture.Window.Position);
        Assert.Equal(1, fixture.Window.Opacity);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LeavingPassiveRevealZoneWithoutPointerExitEventHidesDockAgain(bool animations)
    {
        using var fixture = new Fixture(animations, hideDelay: 60);
        fixture.Slide(false);
        await Until(() => fixture.Window.VisibilityState == DockVisibilityState.Hidden, fixture);
        Assert.Equal(DockVisibilityState.Hidden, fixture.Window.VisibilityState);

        // The expanded passive reveal zone lies outside both the Dock and
        // narrow OLE sensor, so neither control delivers pointer enter/exit.
        fixture.SetEdgePointer(true);
        await Until(() => fixture.Window.VisibilityState == DockVisibilityState.Visible, fixture);
        Assert.Equal(DockVisibilityState.Visible, fixture.Window.VisibilityState);

        fixture.SetEdgePointer(false);
        await Until(() => fixture.Window.VisibilityState == DockVisibilityState.Hidden, fixture);
        Assert.True(fixture.Window.VisibilityState == DockVisibilityState.Hidden,
            $"Dock stayed {fixture.Window.VisibilityState} after leaving the passive reveal zone without a routed event; zone-held visibility must continue sampling until the pointer leaves.");
    }
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LeavingVisibleDockWithoutPointerExitEventHidesDockAgain(bool animations)
    {
        using var fixture = new Fixture(animations, hideDelay: 60);
        fixture.SetEdgePointer(false);
        fixture.SetDockPointer(true);
        fixture.Slide(true);
        await Until(() => fixture.Window.VisibilityState == DockVisibilityState.Visible, fixture);
        Assert.Equal(DockVisibilityState.Visible, fixture.Window.VisibilityState);

        await Task.Delay(180);fixture.Settle();Assert.Equal(DockVisibilityState.Visible,fixture.Window.VisibilityState);
        // Preview/menu dismissal or native input capture can lose Dock's
        // PointerExited. Only the platform input changes; no refresh is forced.
        fixture.SetDockPointer(false);
        await Until(() => fixture.Window.VisibilityState == DockVisibilityState.Hidden, fixture);
        Assert.True(fixture.Window.VisibilityState == DockVisibilityState.Hidden,
            $"Dock stayed {fixture.Window.VisibilityState} after pointer exit without a routed event; pointer-held visibility must continue sampling until the pointer leaves.");
    }
    private static async Task Until(Func<bool> completed, Fixture fixture)
    {
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        while (!completed() && timeout.Elapsed < TimeSpan.FromSeconds(2))
        {
            await Task.Delay(20);
            fixture.Settle();
        }
    }

    private sealed class Fixture : IDisposable
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "cedro-v4-reveal-" + Guid.NewGuid().ToString("N"));
        public AppServices Services { get; }
        public MainWindowViewModel Vm { get; }
        public MainWindow Window { get; }
        public Fixture(bool animations, int hideDelay = 5000)
        {
            var repository = new JsonDockRepository(Path.Combine(_directory, "config.json"));
            repository.Save(new DockModel
            {
                IconsSize = 32, SpacingBetweenIcons = 5,
                AutoHide = new DockAutoHideModel
                {
                    Enabled = true, DisplayMode = DockDisplayMode.AutoHide,
                    HideDelay = hideDelay, ShowDelay = 20,
                    ShowDuration = 40, HideDuration = 40, AnimationsEnabled = animations
                },
                Items = Enumerable.Range(0, 3).Select(i => (DockItem)new DockProgramItemModel($"App{i}", $@"D:\test\{i}.exe")).ToList()
            });
            var dock = new DockService(repository);
            var noLaunch = new NoLaunch();
            Services = new AppServices(dock, new DockAppearanceService(dock), new DockPositioningService(dock, new ScreenProvider()),
                new DockItemActionService(noLaunch, noLaunch, noLaunch), new WindowPreviewService(new NoWindows()), new NoIcons(), new LocalizationService(dock));
            Vm = new MainWindowViewModel(Services);
            Window = new MainWindow { DataContext = Vm };
            Window.SetAppServices(Services);
            // These motion tests run with a visible ordinary application on the target screen.
            typeof(MainWindow).GetField("_ordinaryForeground",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.SetValue(Window,true);
            Window.Show();
            Vm.UpdateDockUI();
            Settle();
        }
        public void Slide(bool show) => typeof(MainWindow).GetMethod("StartSlide", Flags)!.Invoke(Window, new object[] { show });
        public void SetDockPointer(bool value) => typeof(MainWindow).GetField("_dockPointer", Flags)!.SetValue(Window, value);
        public void SetEdgePointer(bool value) => typeof(MainWindow).GetField("_edgePointer", Flags)!.SetValue(Window, value);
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