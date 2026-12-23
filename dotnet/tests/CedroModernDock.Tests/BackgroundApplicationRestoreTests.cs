using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;

namespace CedroModernDock.Tests;

public class BackgroundApplicationRestoreTests
{
    [AvaloniaFact]
    public async Task HiddenFrameworkPlaceholderIsNotActivatedAsATaskbarWindow()
    {
        using var fixture = new Fixture();
        fixture.Gateway.HiddenPlaceholder = new WindowInfo((IntPtr)74, "Chat");

        await Click(fixture);

        Assert.Equal(IntPtr.Zero, fixture.Gateway.Activated);
        Assert.Equal(new[] { Fixture.ApplicationPath }, fixture.Launcher.Started);
    }

    [AvaloniaTheory]
    [InlineData(BackgroundApplicationRestoreResult.Restored)]
    [InlineData(BackgroundApplicationRestoreResult.Unavailable)]
    public async Task ExistingBackgroundApplicationNeverLaunchesASecondInstance(BackgroundApplicationRestoreResult result)
    {
        using var fixture = new Fixture();
        fixture.Gateway.RestoreResult = result;

        await Click(fixture);

        Assert.Empty(fixture.Launcher.Started);
        Assert.Equal(result == BackgroundApplicationRestoreResult.Restored, fixture.Gateway.MainWindowRestored);
        Assert.Equal(IntPtr.Zero, fixture.Gateway.Activated);
    }

    [AvaloniaFact]
    public async Task NotRunningApplicationStillStartsNormally()
    {
        using var fixture = new Fixture();

        await Click(fixture);

        Assert.Equal(new[] { Fixture.ApplicationPath }, fixture.Launcher.Started);
        Assert.False(fixture.Gateway.MainWindowRestored);
    }

    [AvaloniaFact]
    public async Task SlowNativeBackgroundRestoreDoesNotBlockTheUiDispatcher()
    {
        using var fixture = new Fixture();
        using var gate = new ManualResetEventSlim();
        fixture.Gateway.RestoreResult = BackgroundApplicationRestoreResult.Restored;
        fixture.Gateway.RestoreGate = gate;
        Task clicked = Click(fixture);
        try
        {
            await fixture.Gateway.RestoreEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var heartbeat = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Dispatcher.UIThread.Post(() => heartbeat.SetResult());
            await heartbeat.Task.WaitAsync(TimeSpan.FromSeconds(1));
            Assert.False(clicked.IsCompleted);
            Assert.Empty(fixture.Launcher.Started);
        }
        finally
        {
            gate.Set();
            await clicked;
        }
        Assert.True(fixture.Gateway.MainWindowRestored);
    }

    [AvaloniaFact]
    public async Task RapidClicksShareOneBackgroundRestoreButTheNextClickCanRunAgain()
    {
        using var fixture = new Fixture();
        using var gate = new ManualResetEventSlim();
        fixture.Gateway.RestoreResult = BackgroundApplicationRestoreResult.Restored;
        fixture.Gateway.RestoreGate = gate;
        Task clicked = Click(fixture, count: 2);
        try
        {
            await fixture.Gateway.RestoreEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            gate.Set();
            await clicked;
        }
        Assert.Equal(1, fixture.Gateway.RestoreCount);
        Assert.True(fixture.Gateway.MainWindowRestored);
        Assert.Empty(fixture.Launcher.Started);

        await Click(fixture);

        Assert.Equal(2, fixture.Gateway.RestoreCount);
        Assert.Empty(fixture.Launcher.Started);
    }

    [AvaloniaFact]
    public async Task VisibleForegroundWindowStillMinimizesInsteadOfRestoringOrRelaunching()
    {
        using var fixture = new Fixture();
        fixture.Gateway.VisibleWindows.Add(new WindowInfo((IntPtr)42, "Chat"));
        fixture.Gateway.Foreground = (IntPtr)42;

        await Click(fixture);

        Assert.Equal((IntPtr)42, fixture.Gateway.Minimized);
        Assert.Equal(0, fixture.Gateway.RestoreCount);
        Assert.Empty(fixture.Launcher.Started);
    }

    // ICommand.Execute uses async void. Track its completion through the standard
    // synchronization-context contract so assertions do not rely on sleeps or private fields.
    private static Task Click(Fixture fixture, int count = 1)
    {
        var previous = SynchronizationContext.Current!;
        var operations = new ClickOperations(previous);
        SynchronizationContext.SetSynchronizationContext(operations);
        try
        {
            for (int i = 0; i < count; i++)
                fixture.Vm.LaunchCommand.Execute(Assert.Single(fixture.Vm.Items));
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
            operations.Seal();
        }
        return operations.Completed.WaitAsync(TimeSpan.FromSeconds(6));
    }
    private sealed class ClickOperations(SynchronizationContext inner) : SynchronizationContext
    {
        private readonly TaskCompletionSource _completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _pending;
        private bool _sealed;
        public Task Completed => _completed.Task;
        public override void OperationStarted() => Interlocked.Increment(ref _pending);
        public override void OperationCompleted()
        {
            if (Interlocked.Decrement(ref _pending) == 0 && _sealed) _completed.TrySetResult();
        }
        public void Seal()
        {
            _sealed = true;
            if (Volatile.Read(ref _pending) == 0) _completed.TrySetResult();
        }
        public override void Post(SendOrPostCallback callback, object? state) => inner.Post(_ =>
        {
            var previous = Current;
            SetSynchronizationContext(this);
            try { callback(state); }
            finally { SetSynchronizationContext(previous); }
        }, null);
    }

    private sealed class Fixture : IDisposable
    {
        public const string ApplicationPath = @"D:\Apps\Chat\chat.exe";
        public Gateway Gateway { get; } = new();
        public Launcher Launcher { get; } = new();
        public MainWindowViewModel Vm { get; }
        public Fixture()
        {
            var dock = new DockService(new Memory(new DockModel
            {
                Items = new() { new DockProgramItemModel("Chat", ApplicationPath) }
            }));
            Vm = new MainWindowViewModel(new AppServices(dock, new DockAppearanceService(dock),
                new DockPositioningService(dock, new Screen()),
                new DockItemActionService(Launcher, Launcher, Launcher),
                new WindowPreviewService(Gateway), new Icons(), new LocalizationService(dock)),
                listenForLocalization: false);
            Vm.UpdateDockUI();
        }
        public void Dispose() => Vm.Shutdown();
    }
    private sealed class Gateway : IWindowQueryGateway, IWindowStateGateway
    {
        public List<WindowInfo> VisibleWindows { get; } = new();
        public WindowInfo? HiddenPlaceholder;
        public IntPtr Foreground, Activated, Minimized;
        public BackgroundApplicationRestoreResult RestoreResult;
        public int RestoreCount;
        public bool MainWindowRestored;
        public ManualResetEventSlim? RestoreGate;
        public TaskCompletionSource RestoreEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<WindowInfo> FindOpenWindows(string? path) => VisibleWindows.ToList();
        public List<WindowInfo> FindActivatableWindows(string? path) => HiddenPlaceholder is { } window ? new() { window } : FindOpenWindows(path);
        public BackgroundApplicationRestoreResult RestoreBackgroundApplication(string? identity)
        {
            Interlocked.Increment(ref RestoreCount);
            RestoreEntered.TrySetResult();
            if (RestoreGate != null && !RestoreGate.Wait(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Native restore was not released by the test.");
            MainWindowRestored = RestoreResult == BackgroundApplicationRestoreResult.Restored;
            return RestoreResult;
        }
        public List<RunningWindowInfo> FindTaskbarWindows() => new();
        public IntPtr GetForegroundWindow() => Foreground;
        public bool IsMinimized(WindowInfo window) => false;
        public void Minimize(WindowInfo window) => Minimized = window.Handle;
        public void Activate(WindowInfo window) => Activated = window.Handle;
        public void Close(WindowInfo window) => throw new InvalidOperationException();
    }
    private sealed class Launcher : IProgramLauncher, IFolderLauncher, IWindowsModuleLauncher
    {
        public List<string> Started { get; } = new();
        public bool Launch(string path, string label) { Started.Add(path); return true; }
        void IFolderLauncher.Launch(string path, string label) => throw new InvalidOperationException();
        void IWindowsModuleLauncher.Launch(string path, string label) => throw new InvalidOperationException();
    }
    private sealed class Memory(DockModel model) : IDockRepository
    {
        public DockModel Load() => model;
        public void Save(DockModel changed) { }
    }
    private sealed class Screen : IScreenBoundsProvider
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
}
