using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Adapters;
using CedroModernDock.Views;

namespace CedroModernDock.Tests;

public class WindowTransitionFailureTests
{
    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task PermissionFailureIsReportedWithoutEscapingOrRetrying(bool reduceMotion, bool minimize)
    {
        var window = CreateWindow(reduceMotion);
        int attempts = 0;
        const string message = "test: administrator window cannot be activated";
        try
        {
            await Transition(window, minimize, () => { attempts++; throw new UnauthorizedAccessException(message); });
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, attempts);
            Assert.Null(ToolTip.GetTip(window));Assert.False(ToolTip.GetIsOpen(window));
            // A failed activation must not leave the Dock busy or block the next click.
            await Transition(window, minimize, () => attempts++);
            Assert.Equal(2, attempts);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DisappearingWindowFailureIsHandledAndTheNextClickStillWorks(bool reduceMotion)
    {
        var window = CreateWindow(reduceMotion);
        int attempts = 0;
        try
        {
            await Transition(window, false, () => { attempts++; throw new InvalidOperationException("window disappeared"); });
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, attempts);
            Assert.Null(ToolTip.GetTip(window));Assert.False(ToolTip.GetIsOpen(window));
            await Transition(window, false, () => attempts++);
            Assert.Equal(2, attempts);
        }
        finally { window.Close(); }
    }

    private static Task Transition(MainWindow window, bool minimize, Action apply)
    {
        var method = typeof(MainWindow).GetMethod("StartWindowZoom", BindingFlags.Instance | BindingFlags.NonPublic)!;
        // Reject async-void before invoking it: that signature posts failures outside the caller's catch.
        Assert.Equal(typeof(Task), method.ReturnType);
        return (Task)method.Invoke(window, new object?[] { null, new WindowInfo((IntPtr)123, "Test"), minimize, apply, false })!;
    }

    private static MainWindow CreateWindow(bool reduceMotion)
    {
        var dock = new DockService(new Repository(new DockModel()));
        var services = new AppServices(dock, new DockAppearanceService(dock), new DockPositioningService(dock),
            new DockItemActionService(new WindowsProgramLauncher(), new WindowsFolderLauncher(), new WindowsModuleLauncher()),
            new WindowPreviewService(new Win32WindowQueryGateway()), new EmptyIcons(), new LocalizationService(dock));
        var window = new MainWindow();
        window.SetAppServices(services);
        window.Show();
        typeof(MainWindow).GetField("_systemReduceMotion", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(window, reduceMotion);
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
