using System.Reflection;
using Avalonia.Headless.XUnit;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Adapters;
using CedroModernDock.ViewModels;

namespace CedroModernDock.Tests;

// Read-only integration with the locally installed application. No launches,
// native window mutations, shared configuration, or temporary executable copies.
[Xunit.Trait("Category","LocalIntegration")]
public class V5LauncherDedupTests
{
    private static readonly string Outer = (Environment.GetEnvironmentVariable("ZERIO_STUDY_LAUNCHER") ?? string.Empty);
    private static readonly string Inner = (Environment.GetEnvironmentVariable("ZERIO_STUDY_PAYLOAD") ?? string.Empty);
    private static readonly string Shortcut = (Environment.GetEnvironmentVariable("ZERIO_STUDY_SHORTCUT") ?? string.Empty);

    [AvaloniaFact]
    public void InstalledLearningShortcutKeepsOriginalPinnedEntryAndMatchesInnerExecutable()
    {
        Assert.True(File.Exists(Outer));
        Assert.True(File.Exists(Inner));
        Assert.True(File.Exists(Shortcut));
        var item = new DockFolderItemModel("学习通", Shortcut) { ApplicationPath = Outer };
        using var fixture = new Fixture(item);
        var before = fixture.Vm.Items.ToArray();
        fixture.Vm.ApplyRunningWindows(new[] { new RunningWindowInfo(new IntPtr(101), "学习通", Inner) });
        Assert.Same(before[0], fixture.Vm.Items[0]);
        Assert.Same(before[1], fixture.Vm.Items[1]);
        Assert.True(fixture.Vm.Items[0].IsRunning);
        Assert.Empty(fixture.Vm.RunningApps);
        Assert.Equal(Shortcut, item.Path);
        Assert.Equal(Outer, item.ApplicationPath);
        Assert.Equal(Outer, fixture.Vm.Items[0].ExecutablePath, ignoreCase: true);
    }

    [AvaloniaFact]
    public void RemovingAndRestoringThePinMigratesOneRunningApplicationBetweenSections()
    {
        var item = new DockFolderItemModel("学习通", Shortcut) { ApplicationPath = Outer };
        using var fixture = new Fixture(item);
        var windows = new[] { new RunningWindowInfo(new IntPtr(101), "学习通", Inner),
            new RunningWindowInfo(new IntPtr(102), "第二窗口", Inner) };
        fixture.Dock.RemoveItem(0);
        fixture.Vm.UpdateDockUI();
        fixture.Vm.ApplyRunningWindows(windows);
        Assert.Single(fixture.Vm.RunningApps);
        fixture.Dock.AddItem(item);
        fixture.Vm.UpdateDockUI();
        fixture.Vm.ApplyRunningWindows(windows);
        Assert.True(fixture.Vm.Items.Single(vm => ReferenceEquals(vm.Item, item)).IsRunning);
        Assert.Empty(fixture.Vm.RunningApps);
        Assert.Equal(Shortcut, item.Path);
        Assert.Equal(Outer, item.ApplicationPath);
    }

    [AvaloniaFact]
    public void ASeparateInstallationWithTheSameFilenameIsNotMerged()
    {
        using var fixture = new Fixture(new DockProgramItemModel("学习通", Outer));
        const string other = @"D:\Fixtures\DifferentInstallation\cxstudy\latest\cxstudy.exe";
        fixture.Vm.ApplyRunningWindows(new[] { new RunningWindowInfo(new IntPtr(101), "学习通", other) });
        Assert.False(fixture.Vm.Items[0].IsRunning);
        Assert.Equal(other, Assert.Single(fixture.Vm.RunningApps).ExecutablePath, ignoreCase: true);
    }

    [Fact]
    public void InstalledOuterLauncherAndVerifiedLatestExecutableShareIdentity()
    {
        var gateway = new Win32WindowQueryGateway();
        string? Resolve(string path)=>gateway.ResolveExecutableIdentity(path);
        Assert.Equal(Resolve(Outer), Resolve(Inner), ignoreCase: true);
    }

    [LiveLearningWindowFact]
    public void ActualLearningWindowCanBeQueriedThroughEitherExecutablePath()
    {
        var gateway = new Win32WindowQueryGateway();
        var innerWindows = gateway.FindOpenWindows(Inner);
        Assert.NotEmpty(innerWindows);
        var outerWindows = gateway.FindOpenWindows(Outer);
        Assert.Equal(innerWindows.Select(window => window.Handle.ToInt64()).Order().ToArray(),
            outerWindows.Select(window => window.Handle.ToInt64()).Order().ToArray());
    }

    [AvaloniaFact]
    public void PinningTheActualPayloadCannotDuplicateItsExistingLauncher()
    {
        var gateway=new Win32WindowQueryGateway();
        using var fixture=new Fixture(new DockFolderItemModel("学习通",Shortcut){ApplicationPath=Outer});
        Assert.False(new DockPinningService(fixture.Dock,gateway.ResolveExecutableIdentity).PinProgram(Inner,"学习通"));
        Assert.Equal(2,fixture.Dock.GetItems().Count);
    }
    private sealed class Fixture : IDisposable
    {
        public DockService Dock { get; }
        public MainWindowViewModel Vm { get; }
        public Fixture(DockItem item)
        {
            Dock = new DockService(new MemoryRepository(new DockModel
            {

                Items = new() { item, new DockProgramItemModel("Other pinned", @"D:\fixture\other.exe") }
            }));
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
// A live window is a GUI prerequisite, not test data to create or close silently.
public sealed class LiveLearningWindowFactAttribute : Xunit.FactAttribute
{
    public LiveLearningWindowFactAttribute()
    {
        if(Environment.GetEnvironmentVariable("CEDRO_LIVE_WINDOW_TESTS")!="1")
            Skip="Requires an existing visible Learning window and CEDRO_LIVE_WINDOW_TESTS=1; run during authorized native validation.";
    }
}