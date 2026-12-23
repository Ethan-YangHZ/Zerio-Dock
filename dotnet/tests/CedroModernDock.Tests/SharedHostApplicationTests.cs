using System.Text.Json;
using Avalonia.Headless.XUnit;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;

namespace CedroModernDock.Tests;

public class SharedHostApplicationTests
{
    private const string Host = @"D:\applications\shared-host.exe";
    private const string FirstSource = @"D:\shortcuts\first.lnk";
    private const string SecondSource = @"D:\shortcuts\second.lnk";
    private const string FirstId = "shell-app-id:Vendor.One";
    private const string SecondId = "shell-app-id:Vendor.Two";

    [AvaloniaFact]
    public void TwoPinnedApplicationsSharingAHostKeepIndependentIndicatorsAndNoDuplicates()
    {
        var first = Entry(FirstSource);
        var second = Entry(SecondSource);
        using var fixture = new Fixture(first, second);
        var original = fixture.Vm.Items.ToArray();
        fixture.Vm.ApplyRunningWindows(Windows());
        Assert.All(fixture.Vm.Items, item => Assert.True(item.IsRunning));
        Assert.Empty(fixture.Vm.RunningApps);
        Assert.Equal(FirstId, fixture.Vm.Items[0].WindowIdentity);
        Assert.Equal(SecondId, fixture.Vm.Items[1].WindowIdentity);
        fixture.Vm.UpdateDockUI();
        Assert.Equal(FirstId, fixture.Vm.Items[0].WindowIdentity);
        Assert.Equal(SecondId, fixture.Vm.Items[1].WindowIdentity);
        Assert.Same(original[0], fixture.Vm.Items[0]);
        Assert.Same(original[1], fixture.Vm.Items[1]);
        Assert.All(fixture.Vm.Items, item => Assert.Equal(Host, item.ExecutablePath));
        fixture.Vm.ApplyRunningWindows(new[] { Windows()[1] });
        Assert.False(fixture.Vm.Items[0].IsRunning);
        Assert.True(fixture.Vm.Items[1].IsRunning);
        Assert.Empty(fixture.Vm.RunningApps);
        Assert.Equal(FirstSource, first.Path);
        Assert.Equal(SecondSource, second.Path);
    }

    [AvaloniaFact]
    public void PinningOnlyOneAppLeavesTheOtherSharedHostAppInTheRunningSection()
    {
        using var fixture = new Fixture(Entry(FirstSource));
        fixture.Vm.ApplyRunningWindows(Windows());
        Assert.True(Assert.Single(fixture.Vm.Items).IsRunning);
        var unpinned = Assert.Single(fixture.Vm.RunningApps);
        Assert.Equal(Host, unpinned.ExecutablePath);
        Assert.Equal(SecondId, unpinned.WindowIdentity);
        fixture.Vm.ApplyRunningWindows(Windows().Reverse().ToArray());
        Assert.Same(unpinned, Assert.Single(fixture.Vm.RunningApps));
    }

    [AvaloniaFact]
    public void TwoUnpinnedAppsSharingAHostHaveSeparateRunningIconsAndRealExecutablePaths()
    {
        using var fixture = new Fixture();
        fixture.Vm.ApplyRunningWindows(Windows());
        Assert.Equal(2, fixture.Vm.RunningApps.Count);
        Assert.All(fixture.Vm.RunningApps, item => Assert.Equal(Host, item.ExecutablePath));
        Assert.Equal(new[] { FirstId, SecondId }, fixture.Vm.RunningApps.Select(item => item.WindowIdentity).Order().ToArray());
    }

    [AvaloniaFact]
    public void PackagedShortcutWithoutExecutableUsesItsShellIdentityForTheIndicator()
    {
        var shortcut = new DockFolderItemModel("Arbitrary store label", FirstSource);
        using var fixture = new Fixture(shortcut);
        fixture.Vm.ApplyRunningWindows(new[] { Windows()[0] });
        var pinned = Assert.Single(fixture.Vm.Items);
        Assert.True(pinned.IsRunning);
        Assert.True(pinned.ShowIndicator);
        Assert.Equal(FirstId, pinned.WindowIdentity);
        Assert.Null(pinned.ExecutablePath);
        Assert.Empty(fixture.Vm.RunningApps);
        Assert.Null(shortcut.ApplicationPath);
        Assert.Equal(FirstSource, shortcut.Path);
    }

    [Fact]
    public void PinningDistinctShortcutsSharingAHostPreservesBothRealLaunchModels()
    {
        var repository = new MemoryRepository(new DockModel());
        var dock = new DockService(repository);
        var gateway = new FakeWindows();
        var pinning = new DockPinningService(dock, gateway.ResolveExecutableIdentity);
        Assert.True(pinning.PinApplication(FirstSource, Host, "Same display label", 0));
        Assert.True(pinning.PinApplication(SecondSource, Host, "Same display label", 1));
        Assert.False(pinning.PinApplication(FirstSource, Host, "Changed display label", 2));
        Assert.Equal(2, repository.SaveCount);
        Assert.DoesNotContain("shell-app-id:", repository.SavedJson!);
        Assert.Equal(new[] { FirstSource, SecondSource }, dock.GetItems().Select(item => item.Path).ToArray());
        Assert.All(dock.GetItems(), item => Assert.Equal(Host, Assert.IsType<DockFolderItemModel>(item).ApplicationPath));
        var restarted = new DockService(repository);
        Assert.Equal(2, restarted.GetItems().Count);
        Assert.All(restarted.GetItems(), item => Assert.DoesNotContain("shell-app-id:", item.Path));
        Assert.All(restarted.GetItems(), item => Assert.DoesNotContain("shell-app-id:", Assert.IsType<DockFolderItemModel>(item).ApplicationPath!));
    }

    private static DockFolderItemModel Entry(string source) => new("Identical labels", source) { ApplicationPath = Host };
    private static RunningWindowInfo[] Windows() => new[]
    {
        new RunningWindowInfo(new IntPtr(101), "Same window title", Host, FirstId),
        new RunningWindowInfo(new IntPtr(102), "Same window title", Host, SecondId)
    };

    private sealed class Fixture : IDisposable
    {
        public MainWindowViewModel Vm { get; }
        public Fixture(params DockItem[] items)
        {
            var dock = new DockService(new MemoryRepository(new DockModel { Items = items.ToList() }));
            var noLaunch = new NoLaunch();
            Vm = new MainWindowViewModel(new AppServices(dock, new DockAppearanceService(dock),
                new DockPositioningService(dock, new Screens()), new DockItemActionService(noLaunch, noLaunch, noLaunch),
                new WindowPreviewService(new FakeWindows()), new Icons(), new LocalizationService(dock)), listenForLocalization: false);
            Vm.UpdateDockUI();
        }
        public void Dispose() => Vm.Shutdown();
    }
    private sealed class FakeWindows : IWindowQueryGateway
    {
        public string? ResolveExecutableIdentity(string? path) => path switch
        {
            FirstSource => FirstId,
            SecondSource => SecondId,
            _ => path
        };
        public List<WindowInfo> FindOpenWindows(string? path) => SharedHostApplicationTests.Windows()
            .Where(window => window.ApplicationIdentity == ResolveExecutableIdentity(path))
            .Select(window => new WindowInfo(window.Handle, window.Title)).ToList();
        public List<RunningWindowInfo> FindTaskbarWindows() => SharedHostApplicationTests.Windows().ToList();
        public void Activate(WindowInfo window) => throw new InvalidOperationException("Identity tests must not activate windows.");
        public void Close(WindowInfo window) => throw new InvalidOperationException("Identity tests must not close windows.");
    }
    private sealed class MemoryRepository(DockModel model) : IDockRepository
    {
        public int SaveCount { get; private set; }
        public string? SavedJson { get; private set; }
        public DockModel Load() => SavedJson == null ? model : JsonSerializer.Deserialize<DockModel>(SavedJson)!;
        public void Save(DockModel changed) { SaveCount++; SavedJson = JsonSerializer.Serialize(changed); }
    }
    private sealed class Screens : IScreenBoundsProvider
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
        public bool Launch(string path, string label) => throw new InvalidOperationException();
        void IFolderLauncher.Launch(string path, string label) => throw new InvalidOperationException();
        void IWindowsModuleLauncher.Launch(string path, string label) => throw new InvalidOperationException();
    }
}