using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
using CedroModernDock.Views;
using System.Reflection;

namespace CedroModernDock.Tests;

public partial class DockSectionsTests
{
    [AvaloniaFact]
    public void MinimizeIntoAppIconRegroupsExistingWindowsWithoutLosingTheirOwners()
    {
        var repo = new Memory();
        var model = new MainWindowViewModel(Services(new(repo)));
        var pinned = new RunningWindowInfo((IntPtr)10901, "Pinned document", @"D:\Apps\pinned.exe", IsMinimized: true);
        var first = new RunningWindowInfo((IntPtr)10902, "One", @"D:\Apps\mode.exe", IsMinimized: true);
        var second = first with { Handle = (IntPtr)10903, Title = "Two" };
        try
        {
            model.UpdateDockUI();
            model.ApplyRunningWindows([pinned, first, second]);
            Assert.Equal(3, model.MinimizedWindows.Count);
            var running = Assert.Single(model.RunningApps);
            repo.Model.MinimizeIntoAppIcon = true;
            model.UpdateDockUI();
            Assert.Empty(model.MinimizedWindows);
            Assert.False(model.HasRightSection);
            Assert.Same(Assert.Single(model.AppItems), model.FindWindowIconOwner(pinned.Handle));
            Assert.Same(running, model.FindWindowIconOwner(first.Handle));
            Assert.Same(running, model.FindWindowIconOwner(second.Handle));
            Assert.True(running.IsRunning);
            model.CompleteMinimizedWindowFlight(first.Handle, false);
            Assert.Empty(model.MinimizedWindows);
            repo.Model.MinimizeIntoAppIcon = false;
            model.UpdateDockUI();
            Assert.Equal(2, model.MinimizedWindows.Count);
            Assert.Same(running, model.FindWindowIconOwner(first.Handle));
            Assert.IsType<MinimizedWindowViewModel>(model.FindWindowIconOwner(second.Handle));
            model.ApplyRunningWindows([]);
            Assert.Empty(model.MinimizedWindows);
            Assert.Empty(model.RunningApps);
            Assert.Null(model.FindWindowIconOwner(second.Handle));
        }
        finally { model.Shutdown(); }
    }

    [AvaloniaFact]
    public void MinimizeIntoAppIconSharesTheTargetButRestoresOnlyTheChosenWindow()
    {
        var repo = new Memory();
        repo.Model.AutoHide = new() { Enabled = false, DisplayMode = DockDisplayMode.AlwaysVisible };
        repo.Model.MinimizeIntoAppIcon = true;
        var gateway = new Windows();
        const string path = @"D:\Apps\mode.exe";
        gateway.Snapshot = [new((IntPtr)10911,"One",path,IsMinimized:true),new((IntPtr)10912,"Two",path,IsMinimized:true)];
        var services = Services(new(repo), gateway);
        var model = new MainWindowViewModel(services);
        var window = new MainWindow { DataContext = model };
        window.SetAppServices(services);
        window.Show();
        try
        {
            model.UpdateDockUI();
            model.ApplyRunningWindows(gateway.Snapshot);
            model.Shutdown();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var owner = typeof(MainWindow).GetMethod("WindowOwnerButton",flags)!;
            var windows = gateway.Snapshot.Select(w => new WindowInfo(w.Handle,w.Title)).ToList();
            var button = Assert.IsType<Button>(owner.Invoke(window,[windows[0].Handle]));
            Assert.Same(Assert.Single(model.RunningApps), button.DataContext);
            Assert.Same(button, owner.Invoke(window,[windows[1].Handle]));
            Assert.NotNull(typeof(MainWindow).GetMethod("AttachedGenieTarget",flags)!.Invoke(window,[button]));
            var menu = (ContextMenu)typeof(MainWindow).GetMethod("BuildAuroraMenu",flags)!.Invoke(window,[null,path,"Mode",null,windows])!;
            var entries = menu.Items.OfType<MenuItem>().ToArray();
            Assert.Contains(entries, i => Equals(i.Header,"恢复窗口"));
            Assert.Equal("Two", entries[1].Header);
            Assert.Equal("◇", Assert.IsType<TextBlock>(entries[1].Icon).Text);
            entries[1].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal(windows[1].Handle, Assert.Single(gateway.Activated));
        }
        finally { window.Close(); model.Shutdown(); }
    }
}
