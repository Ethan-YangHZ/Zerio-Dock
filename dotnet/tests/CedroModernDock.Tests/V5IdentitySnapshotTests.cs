using System.Reflection;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;

namespace CedroModernDock.Tests;

public class V5IdentitySnapshotTests
{
    [AvaloniaFact]
    public void PreparedPinIdentityPreventsDuplicatesBeforeTheNextBackgroundRefresh()
    {
        using var fixture=new Fixture();fixture.Vm.UpdateDockUI();
        fixture.Vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)111,"App",Launcher)},new Dictionary<string,string?>{{Launcher,Launcher}});
        Assert.Single(fixture.Vm.RunningApps);
        fixture.Dock.AddItem(new DockProgramItemModel("Pinned",Payload));
        fixture.Vm.UpdateDockUI(new Dictionary<string,string?>{{Payload,Launcher},{Launcher,Launcher}});
        Assert.Empty(fixture.Vm.RunningApps);Assert.True(fixture.Vm.Items[0].IsRunning);
    }
    private const string Launcher = @"D:\fixture\app.exe";
    private const string Payload = @"D:\fixture\latest\app.exe";

    [AvaloniaFact]
    public void PinAddedBetweenBackgroundIdentitySnapshotAndUiDeliveryIsAlreadyDeduplicated()
    {
        using var fixture = new Fixture();
        fixture.Vm.UpdateDockUI();
        var refresh = typeof(MainWindowViewModel).GetMethod("RefreshRunningApplications",
            BindingFlags.Instance | BindingFlags.NonPublic, binder: null, types: Type.EmptyTypes, modifiers: null)!;
        // Wait for background lookup to finish without pumping the UI. Its
        // posted apply callback therefore still has the original empty pin map.
        Task.Run(() => refresh.Invoke(fixture.Vm, null)).GetAwaiter().GetResult();

        var pin = new DockProgramItemModel("Pinned application", Payload);
        fixture.Dock.AddItem(pin);
        fixture.Vm.UpdateDockUI();
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(fixture.Vm.RunningApps);
        Assert.True(Assert.Single(fixture.Vm.Items).IsRunning);
        Assert.Same(pin, fixture.Vm.Items[0].Item);
        Assert.Equal(Payload, pin.ExecutablePath);

        // A later periodic snapshot must agree, not repair a transient duplicate.
        Task.Run(() => refresh.Invoke(fixture.Vm, null)).GetAwaiter().GetResult();
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(fixture.Vm.RunningApps);
        Assert.True(Assert.Single(fixture.Vm.Items).IsRunning);
    }

    private sealed class Fixture : IDisposable
    {
        public DockService Dock { get; }
        public MainWindowViewModel Vm { get; }
        public Fixture()
        {
            Dock = new DockService(new MemoryRepository(new DockModel
            { Items = new() }));
            var noLaunch = new NoLaunch();
            Vm = new MainWindowViewModel(new AppServices(Dock, new DockAppearanceService(Dock),
                new DockPositioningService(Dock, new ScreenProvider()),
                new DockItemActionService(noLaunch, noLaunch, noLaunch),
                new WindowPreviewService(new SnapshotGateway()), new NoIcons(),
                new LocalizationService(Dock)), listenForLocalization: false);
        }
        public void Dispose() => Vm.Shutdown();
    }
    private sealed class SnapshotGateway : IWindowQueryGateway
    {
        public string? ResolveExecutableIdentity(string? path) =>
            string.Equals(path, Payload, StringComparison.OrdinalIgnoreCase) ? Launcher : path;
        public List<RunningWindowInfo> FindTaskbarWindows() =>
            new() { new(new IntPtr(101), "Running application", Launcher) };
        public List<WindowInfo> FindOpenWindows(string? path) => new();
        public void Activate(WindowInfo window) => throw new InvalidOperationException("Snapshot tests must not activate windows.");
        public void Close(WindowInfo window) => throw new InvalidOperationException("Snapshot tests must not close windows.");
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
    private sealed class NoIcons : IIconGateway
    {
        public string? ResolveProgramIcon(string path) => null;
        public string? ResolveFolderIcon(string path) => null;
        public void CacheProgramIcon(string path) { }
        public void CacheFolderIcon(string path) { }
    }
    private sealed class NoLaunch : IProgramLauncher, IFolderLauncher, IWindowsModuleLauncher
    {
        public bool Launch(string path, string label) => throw new InvalidOperationException("Snapshot tests must not launch applications.");
        void IFolderLauncher.Launch(string path, string label) => throw new InvalidOperationException();
        void IWindowsModuleLauncher.Launch(string path, string label) => throw new InvalidOperationException();
    }
}
