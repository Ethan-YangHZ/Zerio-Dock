using System.Runtime.InteropServices;
using Avalonia.Headless.XUnit;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Adapters;
using CedroModernDock.ViewModels;

namespace CedroModernDock.Tests;

public class V3ApplicationIdentityTests
{
    [AvaloniaFact]
    public void ExecutableAddedThroughFileEntryShowsPinnedIndicatorAndNoRunningDuplicate()
    {
        // Legacy file entries persisted an EXE path without ApplicationPath.
        const string executable = @"D:\Apps\Editor\Editor.exe";
        var entry = new DockFolderItemModel("Editor.exe", executable)
        { ApplicationPath = null };
        using var fixture = new Fixture(entry);
        fixture.Vm.ApplyRunningWindows(new[] { new RunningWindowInfo(new IntPtr(101), "Editor", executable) });

        Assert.Empty(fixture.Vm.RunningApps);
        Assert.True(Assert.Single(fixture.Vm.Items).IsRunning);
        Assert.Equal(executable, fixture.Vm.Items[0].ExecutablePath, ignoreCase: true);
    }

    [Fact]
    public void PinningRunningExecutableAlreadyAddedAsFileDoesNotCreateSecondPinnedEntry()
    {
        const string executable = @"D:\Apps\Editor\Editor.exe";
        var existing = new DockFolderItemModel("Editor.exe", executable)
        { ApplicationPath = null };
        var service = new DockService(new MemoryRepository(new DockModel { Items = new() { existing } }));

        Assert.False(new DockPinningService(service).PinProgram(executable, "Editor"));
        Assert.Same(existing, Assert.Single(service.GetItems()));
    }

    [AvaloniaFact]
    public void SquirrelShortcutKeepsItsLaunchPathButMatchesRealApplicationWindows()
    {
        // This is a genuine Windows shortcut, not a mock of shortcut resolution.
        string root = Path.Combine(
            Path.Combine(Path.GetTempPath(), "ZerioIdentityTests"),
            Guid.NewGuid().ToString("N"), "Editor");
        Directory.CreateDirectory(Path.Combine(root, "app-1.0.0"));
        string updater = Path.Combine(root, "Update.exe");
        string executable = Path.Combine(root, "app-1.0.0", "Editor.exe");
        string shortcutPath = Path.Combine(root, "Editor.lnk");
        File.WriteAllText(updater, "");
        File.WriteAllText(executable, "");
        object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        object? shortcut = null;
        try
        {
            shortcut = ((dynamic)shell).CreateShortcut(shortcutPath);
            ((dynamic)shortcut).TargetPath = updater;
            ((dynamic)shortcut).Arguments = "--processStart Editor.exe";
            ((dynamic)shortcut).WorkingDirectory = root;
            ((dynamic)shortcut).Save();
        }
        finally
        {
            if (shortcut != null) Marshal.ReleaseComObject(shortcut);
            Marshal.ReleaseComObject(shell);
        }
        var originalBytes = File.ReadAllBytes(shortcutPath);
        using(var legacy=new Fixture(new DockFolderItemModel("Legacy",shortcutPath){ApplicationPath=updater}))
        {
            legacy.Vm.ApplyRunningWindows(new[]{new RunningWindowInfo(new IntPtr(301),"Editor",executable)});
            Assert.Empty(legacy.Vm.RunningApps);
            Assert.True(Assert.Single(legacy.Vm.Items).IsRunning);
        }
        Assert.Equal(executable, ProgramSelectionResolver.Resolve(updater).ExecutablePath);
        var entry = new DockFolderItemModel("Editor", shortcutPath)
        { ApplicationPath = DesktopDirectoryWatcher.ResolveShortcutExecutable(shortcutPath) };
        using var fixture = new Fixture(entry);
        fixture.Vm.ApplyRunningWindows(new[] { new RunningWindowInfo(new IntPtr(202), "Editor", executable) });

        Assert.Empty(fixture.Vm.RunningApps);
        Assert.True(Assert.Single(fixture.Vm.Items).IsRunning);
        Assert.Equal(shortcutPath, entry.Path);
        Assert.Equal(originalBytes, File.ReadAllBytes(shortcutPath));
    }

    [AvaloniaFact]
    public void SameFilenameInDifferentDirectoriesRemainsDistinctAndMultiwindowAppIsGrouped()
    {
        using var fixture = new Fixture(new DockProgramItemModel("Editor", @"D:\A\Editor.exe"));
        fixture.Vm.ApplyRunningWindows(new[]
        {
            new RunningWindowInfo(new IntPtr(101), "Pinned document", @"D:\A\Editor.exe"),
            new RunningWindowInfo(new IntPtr(102), "Other document one", @"D:\B\Editor.exe"),
            new RunningWindowInfo(new IntPtr(103), "Other document two", @"D:\B\EDITOR.EXE")
        });

        Assert.True(Assert.Single(fixture.Vm.Items).IsRunning);
        Assert.Equal(@"D:\B\Editor.exe", Assert.Single(fixture.Vm.RunningApps).ExecutablePath, ignoreCase: true);
    }

    private sealed class Fixture : IDisposable
    {
        public MainWindowViewModel Vm { get; }
        public Fixture(DockItem item)
        {
            var service = new DockService(new MemoryRepository(new DockModel
            { Items = new() { item } }));
            var appearance = new DockAppearanceService(service);
            var noLaunch = new NoLaunch();
            Vm = new MainWindowViewModel(new AppServices(service, appearance,
                new DockPositioningService(service, new ScreenProvider()),
                new DockItemActionService(noLaunch, noLaunch, noLaunch),
                new WindowPreviewService(new WindowGateway()), new Icons(),
                new LocalizationService(service)), listenForLocalization: false);
            Vm.UpdateDockUI();
        }
        public void Dispose() => Vm.Shutdown();
    }
    private sealed class MemoryRepository(DockModel model) : IDockRepository
    {
        public DockModel Load() => model;
        public void Save(DockModel model) { }
    }
    private sealed class WindowGateway : IWindowQueryGateway
    {
        public List<WindowInfo> FindOpenWindows(string? path) => new();
        public List<RunningWindowInfo> FindTaskbarWindows() => new();
        public void Activate(WindowInfo window) => throw new InvalidOperationException("Identity refresh must not activate applications.");
        public void Close(WindowInfo window) => throw new InvalidOperationException();
    }
    private sealed class ScreenProvider : IScreenBoundsProvider
    {
        public ScreenBounds GetPrimaryScreenBounds() => new(0, 0, 1920, 1080);
    }
    private sealed class Icons : IIconGateway
    {
        private static readonly string IconPath = System.IO.Path.Combine(AppContext.BaseDirectory, "folder.png");
        public string? ResolveProgramIcon(string path) => IconPath;
        public string? ResolveFolderIcon(string path) => IconPath;
        public void CacheProgramIcon(string path) { }
        public void CacheFolderIcon(string path) { }
    }
    private sealed class NoLaunch : IProgramLauncher, IFolderLauncher, IWindowsModuleLauncher
    {
        public bool Launch(string path, string label) => throw new InvalidOperationException("Identity refresh must not launch applications.");
        void IFolderLauncher.Launch(string path, string label) => throw new InvalidOperationException();
        void IWindowsModuleLauncher.Launch(string path, string label) => throw new InvalidOperationException();
    }
}