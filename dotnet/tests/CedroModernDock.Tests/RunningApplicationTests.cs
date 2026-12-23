using System.Reflection;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Native;
using CedroModernDock.ViewModels;

namespace CedroModernDock.Tests;

public class RunningApplicationTests
{
    [Theory]
    [InlineData(@"D:\other\app.exe", @"D:\pinned\app.exe", false)]
    [InlineData(@"D:\PINNED\APP.EXE", @"D:\pinned\app.exe", true)]
    [InlineData("", @"D:\pinned\app.exe", false)]
    public void NativeExecutableIdentityDoesNotConfuseDifferentInstallations(
        string runningPath, string pinnedPath, bool expected)
    {
        var match = typeof(Win32WindowQuery).GetMethod("IsSameExecutable", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.NotNull(match);
        Assert.Equal(expected, (bool)match.Invoke(null, new object[] { runningPath, pinnedPath })!);
    }

    [AvaloniaFact]
    public void DifferentInstallationWithTheSameFilenameRemainsUnpinned()
    {
        using var f = new Fixture(@"D:\pinned\app.exe");
        f.Gateway.Windows = new() { new(new IntPtr(101), "Other app", @"D:\other\app.exe") };
        f.Refresh();
        Assert.False(f.Vm.Items[0].IsRunning);
        Assert.Equal(@"D:\other\app.exe", Assert.Single(f.Vm.RunningApps).ExecutablePath);
    }

    [AvaloniaFact]
    public void PinnedIndicatorAndUnpinnedSectionAgreeOnTheSameWindowSnapshot()
    {
        using var f = new Fixture(@"D:\pinned\app.exe");
        // The legacy per-program query observes a different instant and reports no windows.
        // A running application must not disappear from both parts of the Dock.
        f.Gateway.Windows = new() { new(new IntPtr(101), "Pinned app", @"D:\pinned\app.exe") };
        f.Refresh();
        Assert.True(f.Vm.Items[0].IsRunning);
        Assert.Empty(f.Vm.RunningApps);
        Assert.False(f.Vm.HasRunningApps);
    }

    [AvaloniaFact]
    public void MultipleWindowsForOnePinnedAppKeepOneIndicatorWithoutDuplicates()
    {
        using var f = new Fixture(@"D:\pinned\app.exe");
        f.Gateway.Windows = new()
        {
            new(new IntPtr(101), "First window", @"D:\pinned\app.exe"),
            new(new IntPtr(102), "Second window", @"D:\PINNED\APP.EXE")
        };
        f.Refresh();
        Assert.True(Assert.Single(f.Vm.Items).IsRunning);
        Assert.Empty(f.Vm.RunningApps);
        f.Gateway.Windows.RemoveAt(0);
        f.Refresh();
        Assert.True(f.Vm.Items[0].IsRunning);
        f.Gateway.Windows.Clear();
        f.Refresh();
        Assert.False(f.Vm.Items[0].IsRunning);
    }

    [AvaloniaFact]
    public void MultiwindowAppKeepsItsIconUntilTheLastWindowAndProcessAreGone()
    {
        using var f = new Fixture(@"D:\pinned\app.exe");
        f.Gateway.Windows = new()
        {
            new(new IntPtr(201), "First document", @"D:\editor\editor.exe"),
            new(new IntPtr(202), "Second document", @"D:\EDITOR\EDITOR.EXE")
        };
        f.Refresh();
        var original = Assert.Single(f.Vm.RunningApps);
        Assert.True(f.Vm.HasRunningApps);
        f.Gateway.Windows.RemoveAt(0);
        f.Refresh();
        Assert.Same(original, Assert.Single(f.Vm.RunningApps));
        f.Gateway.Windows.Clear();
        f.Refresh();
        Assert.Empty(f.Vm.RunningApps);
        Assert.False(f.Vm.HasRunningApps);
    }

    [AvaloniaFact]
    public void UnpinnedAppsAndPinnedIndicatorsUpdateFromTheSameSnapshot()
    {
        using var f = new Fixture(@"D:\pinned\app.exe");
        f.Gateway.Windows = new()
        {
            new(new IntPtr(101), "Pinned app", @"D:\pinned\app.exe"),
            new(new IntPtr(201), "Other app", @"D:\other\other.exe")
        };
        f.Refresh();
        Assert.True(f.Vm.Items[0].IsRunning);
        Assert.Equal(@"D:\other\other.exe", Assert.Single(f.Vm.RunningApps).ExecutablePath);
    }

    private sealed class Fixture : IDisposable
    {
        public SnapshotGateway Gateway { get; } = new();
        public DockAppearanceService Appearance { get; }
        public MainWindowViewModel Vm { get; }
        public Fixture(string pinnedPath)
        {
            var repository = new MemoryRepository(new DockModel
            {
                Items = new() { new DockProgramItemModel("Pinned", pinnedPath) },

            });
            var dock = new DockService(repository);
            Appearance = new DockAppearanceService(dock);
            var services = new AppServices(dock, Appearance, new DockPositioningService(dock, new ScreenProvider()),
                new DockItemActionService(new NoLaunch(), new NoLaunch(), new NoLaunch()),
                new WindowPreviewService(Gateway), new CachedIcons(), new LocalizationService(dock));
            Vm = new MainWindowViewModel(services);
            // Do not start the periodic watcher or any native window; each refresh is deterministic.
            Vm.UpdateDockUI();
        }
        public void Refresh()
        {
            var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var unified = typeof(MainWindowViewModel).GetMethod("RefreshRunningApplications", flags,
                binder: null, types: Type.EmptyTypes, modifiers: null);
            if (unified != null) unified.Invoke(Vm, null);
            else
            {
                typeof(MainWindowViewModel).GetMethod("RefreshIndicators", flags)!.Invoke(Vm, null);
                typeof(MainWindowViewModel).GetMethod("RefreshRunningApps", flags)!.Invoke(Vm, null);
            }
            Dispatcher.UIThread.RunJobs();
        }
        public void Dispose() => Vm.Shutdown();
    }
    private sealed class SnapshotGateway : IWindowQueryGateway
    {
        public List<RunningWindowInfo> Windows { get; set; } = new();
        public List<WindowInfo> FindOpenWindows(string? path) => new();
        public List<RunningWindowInfo> FindTaskbarWindows() => Windows.ToList();
        public void Activate(WindowInfo window) { }
        public void Close(WindowInfo window) { }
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
    private sealed class CachedIcons : IIconGateway
    {
        private static readonly string IconPath = System.IO.Path.Combine(AppContext.BaseDirectory, "folder.png");
        public string? ResolveProgramIcon(string path) => IconPath;
        public string? ResolveFolderIcon(string path) => IconPath;
        public void CacheProgramIcon(string path) { }
        public void CacheFolderIcon(string path) { }
    }
    private sealed class NoLaunch : IProgramLauncher, IFolderLauncher, IWindowsModuleLauncher
    {
        public bool Launch(string path, string label) => throw new InvalidOperationException("A status refresh must not launch applications.");
        void IFolderLauncher.Launch(string path, string label) => throw new InvalidOperationException();
        void IWindowsModuleLauncher.Launch(string path, string label) => throw new InvalidOperationException();
    }
}
