using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.ViewModels;
using CedroModernDock.Views;
using System.Reflection;

namespace CedroModernDock.Tests;

public class ApplicationClickTests
{
    internal sealed class Gateway : IWindowQueryGateway, IWindowStateGateway
    {
        public string Path = "Editor.exe";
        public List<WindowInfo> Windows = [new(1,"A"), new(2,"B"), new(3,"C")];
        public HashSet<IntPtr> Minima = [];
        public List<int> Activated = [];
        public List<WindowInfo> FindOpenWindows(string? path) => Windows;
        public List<RunningWindowInfo> FindTaskbarWindows() => Windows.Select(w =>
            new RunningWindowInfo(w.Handle, w.Title, Path, IsMinimized:IsMinimized(w))).ToList();
        public IntPtr Foreground;
        public IntPtr GetForegroundWindow() => Foreground;
        public bool IsMinimized(WindowInfo window) => Minima.Contains(window.Handle);
        public void Minimize(WindowInfo window) => Minima.Add(window.Handle);
        public void Activate(WindowInfo window) { Minima.Remove(window.Handle); Activated.Add((int)window.Handle); }
        public void Close(WindowInfo window) => throw new InvalidOperationException();
    }

    [Fact]
    public void CoveredAppRaisesAllInStackingOrderWithoutOfferingAMenu()
    {
        var g = new Gateway();
        var service = new WindowPreviewService(g);
        Assert.True(service.ActivateApplication(g.Windows, 100, (_,_,_) => Assert.Fail("Unexpected transition")));
        Assert.Equal(new[] { 3, 2, 1 }, g.Activated);
        Assert.Empty(g.Minima);
        Assert.False(service.ActivateApplication([], 100));
    }

    [Fact]
    public void SingleWindowActivatesThenMinimizesAndRestores()
    {
        var g = new Gateway { Windows = [new(1, "A")] };
        var service = new WindowPreviewService(g);
        Assert.True(service.ActivateApplication(g.Windows, 99));
        Assert.Equal(1, Assert.Single(g.Activated));
        g.Activated.Clear();
        Assert.True(service.ActivateApplication(g.Windows, 1));
        Assert.Equal((IntPtr)1, Assert.Single(g.Minima));
        Assert.Empty(g.Activated);
        Assert.True(service.ActivateApplication(g.Windows, 1)); // Foreground can still be stale.
        Assert.Empty(g.Minima);
        Assert.Equal(1, Assert.Single(g.Activated));
    }

    [Fact]
    public void SingleWindowTransitionUsesBothDirectionsAndOnlyAppliesOnce()
    {
        var g = new Gateway { Windows = [new(1, "A")] };
        var service = new WindowPreviewService(g);
        var directions = new List<bool>();
        void Transition(WindowInfo window, bool minimize, Action apply)
        {
            Assert.Equal((IntPtr)1, window.Handle);
            directions.Add(minimize);
            apply();
            apply();
        }
        service.ActivateApplication(g.Windows, 1, Transition);
        Assert.Equal((IntPtr)1, Assert.Single(g.Minima));
        service.ActivateApplication(g.Windows, 0, Transition);
        Assert.Equal(new[] { true, false }, directions);
        Assert.Equal(1, Assert.Single(g.Activated));
    }

    [Fact]
    public void OnlyVisibleWindowOfMultiWindowAppStillUsesGroupBehavior()
    {
        var g = new Gateway { Minima = [2, 3] };
        new WindowPreviewService(g).ActivateApplication(g.Windows, 1);
        Assert.True(g.Minima.SetEquals([2, 3]));
        Assert.Empty(g.Activated);
    }

    [Fact]
    public void MultiWindowForegroundClickKeepsFocusAndNeverMinimizes()
    {
        var g = new Gateway();
        var service = new WindowPreviewService(g);
        service.ActivateApplication(g.Windows, 2);
        Assert.Equal(new[] { 3, 1, 2 }, g.Activated);
        Assert.Empty(g.Minima);
    }

    [Fact]
    public void PartialMinimaStayMinimizedEvenWithStaleFocus()
    {
        var g = new Gateway { Minima = [1, 2] };
        new WindowPreviewService(g).ActivateApplication(g.Windows, 1);
        Assert.Equal(3, Assert.Single(g.Activated));
        Assert.True(g.Minima.SetEquals([1, 2]));
    }

    [Fact]
    public void AllMinimizedUsesLastTransitionOnceInSpiteOfReordering()
    {
        var g = new Gateway();
        var service = new WindowPreviewService(g);
        foreach (int id in new[] { 3, 1, 2 })
        {
            g.Minima.Add(id);
            service.ObserveApplicationWindows(g.FindTaskbarWindows());
        }
        g.Windows.Reverse();
        service.ObserveApplicationWindows(g.FindTaskbarWindows());
        Action? apply = null;
        service.ActivateApplication(g.Windows, 3, (window, minimize, operation) => { Assert.False(minimize); Assert.Equal((IntPtr)2,window.Handle); apply = operation; });
        Assert.Empty(g.Activated);
        Assert.NotNull(apply);
        apply();
        apply();
        Assert.Equal(2, Assert.Single(g.Activated));
        Assert.True(g.Minima.SetEquals([1,3]));
    }

    [Fact]
    public void HiddenGroupExcludesEarlierMinimaAndDropsClosedHandles()
    {
        var g = new Gateway { Minima = [2] };
        var service = new WindowPreviewService(g);
        service.HideApplication(g.Windows);
        service.ObserveApplicationWindows(g.FindTaskbarWindows());
        Assert.True(g.Minima.SetEquals([1,2,3]));
        Assert.False(service.IsHiddenByDock(2));
        Assert.True(service.IsHiddenByDock(1));
        service.ActivateApplication(g.Windows, 0);
        Assert.Equal(new[] { 3,1 }, g.Activated);
        Assert.Equal((IntPtr)2, Assert.Single(g.Minima));
        service.HideApplication(g.Windows);
        service.ObserveApplicationWindows([]);
        Assert.False(service.IsHiddenByDock(1));
        Assert.False(service.IsHiddenByDock(3));
    }
}

public partial class DockSectionsTests
{
    [AvaloniaTheory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task ApplicationClickRoutesBothKindsOfTile(bool pinned, bool single)
    {
        var gateway = new ApplicationClickTests.Gateway { Path = pinned ? @"D:\Apps\pinned.exe" : @"D:\Apps\extra.exe", Minima = [2] };
        if (single)
        {
            gateway.Windows = [new(1, "A")];
            gateway.Minima.Clear();
            gateway.Foreground = 1;
        }
        var repo = new Memory();
        var services = Services(new(repo)) with { WindowPreviewService = new(gateway) };
        var model = new MainWindowViewModel(services);
        var dock = new MainWindow { DataContext = model };
        dock.SetAppServices(services);
        dock.Show();
        try
        {
            model.UpdateDockUI();
            model.ApplyRunningWindows(gateway.FindTaskbarWindows());
            Dispatcher.UIThread.RunJobs();
            dock.UpdateLayout();
            object target = pinned ? Assert.Single(model.AppItems) : Assert.Single(model.RunningApps);
            var button = dock.GetVisualDescendants().OfType<Button>().First(b => ReferenceEquals(b.DataContext,target));
            void Click()
            {
                if (pinned) button.Command!.Execute(button.CommandParameter);
                else button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            Click();
            if (single)
            {
                for (int i=0; i<100 && gateway.Minima.Count == 0; ++i) await Task.Delay(10);
                Assert.Equal((IntPtr)1, Assert.Single(gateway.Minima));
                Assert.Empty(gateway.Activated);
                gateway.Foreground = 0;
                Click();
                for (int i=0; i<100 && gateway.Activated.Count == 0; ++i) await Task.Delay(10);
                Assert.Equal(1, Assert.Single(gateway.Activated));
                Assert.Empty(gateway.Minima);
                return;
            }
            for (int i=0; i<100 && gateway.Activated.Count == 0; ++i) await Task.Delay(10);
            Assert.Equal(new[] { 3,1 }, gateway.Activated);
            Assert.True(gateway.Minima.SetEquals([2]));
            Assert.Single(model.MinimizedWindows);
        }
        finally { dock.Close(); model.Shutdown(); }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void ApplicationClickOverviewPagesAndSelectsExactlyOneDocument(bool pinned)
    {
        var repo = new Memory();
        var gateway = new Windows();
        var services = Services(new(repo),gateway);
        var model = new MainWindowViewModel(services);
        var dock = new MainWindow { DataContext = model };
        dock.SetAppServices(services);
        dock.Show();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        try
        {
            model.UpdateDockUI();
            var documents = Enumerable.Range(1,13).Select(i => new WindowInfo((IntPtr)(21000+i), "Document "+i)).ToList();
            var menu = (ContextMenu)typeof(MainWindow).GetMethod("BuildAuroraMenu",flags)!.Invoke(dock,
                [pinned ? repo.Model.Items[0] : null, "editor.exe", "Editor", null, documents])!;
            var entry = menu.Items.OfType<MenuItem>().Single(x => Equals(x.Header,"显示所有窗口"));
            entry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            var view = Assert.IsAssignableFrom<Window>(typeof(MainWindow).GetField("_overview",flags)!.GetValue(dock));
            view.UpdateLayout();
            Button[] Buttons() => view.GetVisualDescendants().OfType<Button>().ToArray();
            Assert.Equal(12, Buttons().Count(b => b.DataContext is WindowInfo));
            Buttons().Single(b => Equals(b.Content,"下一页")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            view.UpdateLayout();
            Assert.Empty(gateway.Activated);
            Buttons().Single(b => b.DataContext is WindowInfo).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(documents.Last().Handle,Assert.Single(gateway.Activated));
            Assert.False(view.IsVisible);
        }
        finally { dock.Close(); model.Shutdown(); }
    }
}
