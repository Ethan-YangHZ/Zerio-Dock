using System.Collections;
using System.Reflection;
using Avalonia.Headless.XUnit;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Adapters;
using CedroModernDock.Views;

namespace CedroModernDock.Tests;

public class GenieRequestLifecycleRegressionTests
{
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RepeatedDirectionRequestKeepsTheCurrentDestination(bool minimize)
    {
        var window = CreateWindow();
        var timeline = new GenieTimeline(.4, minimize, 500);
        SeedRun(window, timeline);
        int applied = 0;
        try
        {
            await Transition(window, minimize, () => applied++);
            Assert.Equal(minimize, timeline.Minimize);
            Assert.Equal(.4, timeline.Progress, 6);
            Assert.Equal(0, applied);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void CancellingAnimationsReleasesRunsSoTheNextRequestCanStart()
    {
        var window = CreateWindow();
        SeedRun(window, new GenieTimeline(.4, true, 500));
        try
        {
            Call(window, "CancelWindowZooms");
            Assert.Empty((IDictionary)Field("_genieRuns").GetValue(window)!);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void CancellingAnimationsDetachesTheDockFromTheAbandonedClock()
    {
        var window = CreateWindow();
        var timeline = new GenieTimeline(.4, true, 500);
        SeedRun(window, timeline);
        Field("_linkedGenieTimeline").SetValue(window, timeline);
        try
        {
            Call(window, "CancelWindowZooms");
            Assert.Null(Field("_linkedGenieTimeline").GetValue(window));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory][InlineData(true)][InlineData(false)]
    public async Task BusyWindowDoesNotReverseOrApplyAnOppositeRequest(bool minimizing)
    {
        var window=CreateWindow();var timeline=new GenieTimeline(.4,minimizing,500);SeedRun(window,timeline);int applied=0;
        try{await Transition(window,!minimizing,()=>applied++);Assert.Equal(minimizing,timeline.Minimize);Assert.Equal(.4,timeline.Progress,6);Assert.Equal(0,applied);}
        finally{window.Close();}
    }
    private static void SeedRun(MainWindow window, GenieTimeline timeline)
    {
        // Seed the animation's waiting state without capturing another application's pixels
        // or touching a real HWND. The actual request and cancellation paths run unchanged.
        var type = typeof(MainWindow).GetNestedType("GenieRun", BindingFlags.NonPublic)!;
        var run = Activator.CreateInstance(type, timeline, (Action)(() => { }))!;
        ((IDictionary)Field("_genieRuns").GetValue(window)!).Add((IntPtr)123, run);
    }

    private static FieldInfo Field(string name) => typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
    private static object? Call(MainWindow window, string name, params object?[] args) =>
        typeof(MainWindow).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, args);
    private static Task Transition(MainWindow window, bool minimize, Action apply) =>
        (Task)Call(window, "StartWindowZoom", null, new WindowInfo((IntPtr)123, "Test"), minimize, apply, false)!;

    private static MainWindow CreateWindow()
    {
        var dock = new DockService(new Repository(new DockModel()));
        var services = new AppServices(dock, new DockAppearanceService(dock), new DockPositioningService(dock),
            new DockItemActionService(new WindowsProgramLauncher(), new WindowsFolderLauncher(), new WindowsModuleLauncher()),
            new WindowPreviewService(new Win32WindowQueryGateway()), new EmptyIcons(), new LocalizationService(dock));
        var window = new MainWindow();
        window.SetAppServices(services);
        window.Show();
        return window;
    }

    private sealed class Repository(DockModel model) : IDockRepository
    {
        public DockModel Load() => model;
        public void Save(DockModel value) { }
    }
    private sealed class EmptyIcons : IIconGateway
    {
        public string? ResolveProgramIcon(string path) => null;
        public string? ResolveFolderIcon(string path) => null;
        public void CacheProgramIcon(string path) { }
        public void CacheFolderIcon(string path) { }
    }
}
