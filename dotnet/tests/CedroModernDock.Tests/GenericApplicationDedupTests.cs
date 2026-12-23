using Avalonia.Headless.XUnit;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Adapters;
using CedroModernDock.ViewModels;

namespace CedroModernDock.Tests;

[Trait("Category", "LocalIntegration")]
public class GenericApplicationDedupTests
{
    private static readonly string Launcher = (Environment.GetEnvironmentVariable("ZERIO_DOUBAO_LAUNCHER") ?? string.Empty);
    private static readonly string Payload = (Environment.GetEnvironmentVariable("ZERIO_DOUBAO_PAYLOAD") ?? string.Empty);
    private static readonly string Shortcut = (Environment.GetEnvironmentVariable("ZERIO_DOUBAO_SHORTCUT") ?? string.Empty);

    [AvaloniaFact]
    public void ShortcutAndPayloadMatchWithoutApplicationNameOrLabelHardcoding()
    {
        Assert.True(File.Exists(Launcher));
        Assert.True(File.Exists(Payload));
        Assert.True(File.Exists(Shortcut));
        var item = new DockFolderItemModel("Arbitrary pinned label", Shortcut) { ApplicationPath = Launcher };
        using var fixture = new Fixture(item, new DockProgramItemModel("Other entry", @"D:\fixture\other.exe"));
        var originalVms = fixture.Vm.Items.ToArray();
        fixture.Vm.ApplyRunningWindows(new[] { Window(101, Payload, "Unrelated document title") });
        Assert.True(fixture.Vm.Items[0].IsRunning);
        Assert.Empty(fixture.Vm.RunningApps);
        Assert.Same(originalVms[0], fixture.Vm.Items[0]);
        Assert.Same(originalVms[1], fixture.Vm.Items[1]);
        Assert.Same(item, fixture.Vm.Items[0].Item);
        Assert.Equal(Shortcut, item.Path);
        Assert.Equal(Launcher, item.ApplicationPath);
        Assert.Equal(Launcher, fixture.Vm.Items[0].ExecutablePath, ignoreCase: true);
    }

    [Fact]
    public void SignedLauncherAndPayloadWithDifferentProductDisplayNamesShareIdentity()
    {
        var gateway = new Win32WindowQueryGateway();
        Assert.Equal(gateway.ResolveExecutableIdentity(Launcher), gateway.ResolveExecutableIdentity(Payload), ignoreCase: true);
    }

    [AvaloniaFact]
    public void SameFilenameAndLabelInDifferentInstallationsDoNotMatch()
    {
        const string otherInstallation = @"D:\Fixtures\DifferentInstallation\Doubao\app\Doubao.exe";
        using var fixture = new Fixture(new DockProgramItemModel("Identical label", Launcher));
        fixture.Vm.ApplyRunningWindows(new[] { Window(101, otherInstallation, "Identical label") });
        Assert.False(fixture.Vm.Items[0].IsRunning);
        Assert.Equal(otherInstallation, Assert.Single(fixture.Vm.RunningApps).ExecutablePath, ignoreCase: true);
    }

    [AvaloniaFact]
    public void MultiplePayloadWindowsAndLauncherWindowFormOneUnpinnedApplication()
    {
        using var fixture = new Fixture();
        fixture.Vm.ApplyRunningWindows(new[]
        {
            Window(101, Launcher, "First window"),
            Window(102, Payload, "Second window"),
            Window(103, Payload, "Third window")
        });
        Assert.Single(fixture.Vm.RunningApps);
        Assert.True(fixture.Vm.HasRunningApps);
        Assert.Empty(fixture.Vm.Items);
    }

    [AvaloniaFact]
    public void MultiplePayloadWindowsStayAssociatedWithOnePinnedShortcut()
    {
        var item = new DockFolderItemModel("Renamed shortcut", Shortcut) { ApplicationPath = Launcher };
        using var fixture = new Fixture(item);
        fixture.Vm.ApplyRunningWindows(new[] { Window(101, Payload, "First"), Window(102, Payload, "Second") });
        Assert.True(Assert.Single(fixture.Vm.Items).IsRunning);
        Assert.Empty(fixture.Vm.RunningApps);
        fixture.Vm.ApplyRunningWindows(new[] { Window(102, Payload, "Second") });
        Assert.True(fixture.Vm.Items[0].IsRunning);
        fixture.Vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>());
        Assert.False(fixture.Vm.Items[0].IsRunning);
        Assert.Same(item, fixture.Vm.Items[0].Item);
        Assert.Empty(fixture.Vm.RunningApps);
    }

    [AvaloniaFact]
    public void PinAndUnpinMoveTheRunningApplicationBetweenSectionsWithoutDuplicatingIt()
    {
        var item = new DockFolderItemModel("Any label", Shortcut) { ApplicationPath = Launcher };
        using var fixture = new Fixture();
        var windows = new[] { Window(101, Payload, "Any document") };
        fixture.Vm.ApplyRunningWindows(windows);
        Assert.Single(fixture.Vm.RunningApps);
        fixture.Dock.AddItem(item);
        fixture.Vm.UpdateDockUI();
        fixture.Vm.ApplyRunningWindows(windows);
        Assert.True(Assert.Single(fixture.Vm.Items).IsRunning);
        Assert.Empty(fixture.Vm.RunningApps);
        fixture.Dock.RemoveItem(0);
        fixture.Vm.UpdateDockUI();
        fixture.Vm.ApplyRunningWindows(windows);
        Assert.Empty(fixture.Vm.Items);
        Assert.Single(fixture.Vm.RunningApps);
        Assert.Equal(Shortcut, item.Path);
        Assert.Equal(Launcher, item.ApplicationPath);
    }

    [Fact]
    public void NativeWindowQueryReturnsTheSameWindowSetForLauncherAndPayload()
    {
        var gateway = new Win32WindowQueryGateway();
        var launcherWindows = gateway.FindOpenWindows(Launcher);
        var payloadWindows = gateway.FindOpenWindows(Payload);
        // No live-window prerequisite: this is a read-only query, not permission
        // to start or unhide an application. Native validation records live HWNDs.
        Assert.Equal(launcherWindows.Select(window => window.Handle.ToInt64()).Order().ToArray(),
            payloadWindows.Select(window => window.Handle.ToInt64()).Order().ToArray());
    }

    private static RunningWindowInfo Window(long handle, string path, string title) => new(new IntPtr(handle), title, path);
    private sealed class Fixture : IDisposable
    {
        public DockService Dock { get; }
        public MainWindowViewModel Vm { get; }
        public Fixture(params DockItem[] items)
        {
            Dock = new DockService(new MemoryRepository(new DockModel { Items = items.ToList() }));
            var noLaunch = new NoLaunch();
            Vm = new MainWindowViewModel(new AppServices(Dock, new DockAppearanceService(Dock),
                new DockPositioningService(Dock, new ScreenProvider()),
                new DockItemActionService(noLaunch, noLaunch, noLaunch),
                new WindowPreviewService(new Win32WindowQueryGateway()), new Icons(),
                new LocalizationService(Dock)), listenForLocalization: false);
            Vm.UpdateDockUI();
        }
        public void Dispose() => Vm.Shutdown();
    }
    private sealed class MemoryRepository(DockModel model) : IDockRepository
    {
        public DockModel Load() => model;
        public void Save(DockModel changed) { }
    }
    private sealed class ScreenProvider : IScreenBoundsProvider
    {
        public ScreenBounds GetPrimaryScreenBounds() => new(0, 0, 1920, 1080);
    }
    private sealed class Icons : IIconGateway
    {
        private static readonly string Icon = System.IO.Path.Combine(AppContext.BaseDirectory, "folder.png");
        public string? ResolveProgramIcon(string path) => Icon;
        public string? ResolveFolderIcon(string path) => Icon;
        public void CacheProgramIcon(string path) { }
        public void CacheFolderIcon(string path) { }
    }
    private sealed class NoLaunch : IProgramLauncher, IFolderLauncher, IWindowsModuleLauncher
    {
        public bool Launch(string path, string label) => throw new InvalidOperationException("Identity tests must not launch applications.");
        void IFolderLauncher.Launch(string path, string label) => throw new InvalidOperationException();
        void IWindowsModuleLauncher.Launch(string path, string label) => throw new InvalidOperationException();
    }
}