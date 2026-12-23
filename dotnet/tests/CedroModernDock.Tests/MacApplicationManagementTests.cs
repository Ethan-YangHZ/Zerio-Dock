using Avalonia.Headless.XUnit;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Views;
namespace CedroModernDock.Tests;
public partial class DockSectionsTests
{
    [AvaloniaFact]
    public void DraggingInsideTheRunningSectionCannotChangeItsManagedOrder()
    {
        var repo=new Memory();repo.Model.AutoHide=new(){Enabled=false,DisplayMode=DockDisplayMode.AlwaysVisible};repo.Model.AuroraOptions=new(){MagnificationEnabled=false};
        var snapshot = Enumerable.Range(0, 3)
            .Select(i => new RunningWindowInfo((IntPtr)(880 + i), "App" + i, $@"D:\Apps\running-drag{i}.exe"))
            .ToList();
        var services=Services(new(repo), new Windows { Snapshot = snapshot });var vm=new MainWindowViewModel(services);var window=new MainWindow{DataContext=vm};window.SetAppServices(services);window.Show();
        try
        {
            vm.ApplyRunningWindows(snapshot);
            Dispatcher.UIThread.RunJobs();window.UpdateLayout();var order=vm.RunningApps.ToArray();var history=repo.Model.RecentApplications.ToArray();
            var controls=window.FindControl<ItemsControl>("RecentItems")!.GetVisualDescendants().OfType<Button>().ToArray();
            var from=controls[0].TranslatePoint(new Point(12,12),window)!.Value;var to=controls[^1].TranslatePoint(new Point(12,12),window)!.Value;
            window.MouseDown(from,MouseButton.Left);window.MouseMove(to);window.MouseUp(to,MouseButton.Left);Dispatcher.UIThread.RunJobs();
            Assert.Equal(order,vm.RunningApps);Assert.Equal(history,repo.Model.RecentApplications);Assert.Single(repo.Model.Items);
        }
        finally{window.Close();vm.Shutdown();}
    }
    [AvaloniaFact]
    public void PinThenUnpinAnApplicationWithOnlyABackgroundProcessRetainsItsCandidate()
    {
        var dock=new CedroModernDock.Core.Application.DockService(new Memory());var vm=new MainWindowViewModel(Services(dock));const string path=@"D:\Apps\background-pin.exe";
        try
        {
            vm.UpdateDockUI();vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)870,"App",path)});
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),runningProcessPaths:new[]{path},
                backgroundWindows:new[]{new RunningWindowInfo((IntPtr)870,"App",path)});
            var pinning=new CedroModernDock.Core.Application.DockPinningService(dock);pinning.PinProgram(path,"App");vm.UpdateDockUI();
            var pin=dock.GetItems().Single(i=>i.Path==path);pinning.Unpin(pin);vm.UpdateDockUI();
            Assert.Equal(path,Assert.Single(vm.RunningApps).ExecutablePath);Assert.True(vm.RunningApps[0].IsRunning);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact]
    public void RelaunchingRecentAppAppendsItAfterExistingRuntimeSlots()
    {
        var vm=new MainWindowViewModel(Services(new(new Memory())));
        var first=new RunningWindowInfo((IntPtr)860,"First",@"D:\Apps\first.exe");var second=new RunningWindowInfo((IntPtr)861,"Second",@"D:\Apps\second.exe");
        try
        {
            vm.ApplyRunningWindows(new[]{first});vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>());
            vm.ApplyRunningWindows(new[]{second});var current=Assert.Single(vm.RunningApps);
            vm.ApplyRunningWindows(new[]{first,second});Assert.Same(current,vm.RunningApps[0]);Assert.Equal(first.ExecutablePath,vm.RunningApps[1].ExecutablePath);
            vm.ApplyRunningWindows(new[]{first with{IsForeground=true},second});Assert.Same(current,vm.RunningApps[0]);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact]
    public void RunningApplicationDragPinsAtTheChosenSlot()
    {
        var repo=new Memory();repo.Model.AutoHide=new(){Enabled=false,DisplayMode=DockDisplayMode.AlwaysVisible};repo.Model.AuroraOptions=new(){MagnificationEnabled=false};
        var gateway=new Windows{Snapshot=new(){new RunningWindowInfo((IntPtr)850,"Dragged",@"D:\Apps\drag.exe")}};
        var services=Services(new(repo),gateway);var vm=new MainWindowViewModel(services);var window=new MainWindow{DataContext=vm};window.SetAppServices(services);window.Show();
        try
        {
            vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)850,"Dragged",@"D:\Apps\drag.exe")});
            Dispatcher.UIThread.RunJobs();window.UpdateLayout();
            var app=Assert.Single(vm.RunningApps);
            var source=window.GetVisualDescendants().OfType<Button>().Single(b=>ReferenceEquals(b.DataContext,app));
            var pinned=window.FindControl<ItemsControl>("PinnedItems")!.GetVisualDescendants().OfType<Button>().First();
            var from=source.TranslatePoint(new Point(source.Bounds.Width/2,source.Bounds.Height/2),window)!.Value;
            var to=pinned.TranslatePoint(new Point(1,pinned.Bounds.Height/2),window)!.Value;
            window.MouseDown(from,MouseButton.Left);window.MouseMove(to);window.MouseUp(to,MouseButton.Left);Dispatcher.UIThread.RunJobs();window.UpdateLayout();
            Assert.Equal(@"D:\Apps\drag.exe",repo.Model.Items[0].Path);
            Assert.DoesNotContain(vm.RunningApps,a=>a.ExecutablePath==app.ExecutablePath);
            Assert.Single(repo.Model.Items.Where(i=>i.Path==app.ExecutablePath));
        }
        finally{window.Close();vm.Shutdown();}
    }
    [AvaloniaFact]
    public void PinUnpinAndRestartReconcileSectionsWithoutStartingOrClosingTheApp()
    {
        var repo=new Memory();var dock=new CedroModernDock.Core.Application.DockService(repo);var services=Services(dock);var vm=new MainWindowViewModel(services);
        var row=new RunningWindowInfo((IntPtr)840,"App",@"D:\Apps\pin-state.exe");
        try
        {
            vm.UpdateDockUI();vm.ApplyRunningWindows(new[]{row});Assert.Single(vm.RunningApps);
            new CedroModernDock.Core.Application.DockPinningService(dock).PinProgram(row.ExecutablePath,"App",0);vm.UpdateDockUI();
            Assert.Empty(vm.RunningApps);Assert.True(vm.AppItems[0].IsRunning);
            var saved=dock.GetItems().Select(i=>i.Path).ToArray();
            var restored=new MainWindowViewModel(Services(new(repo)));
            try{restored.UpdateDockUI();restored.ApplyRunningWindows(new[]{row});Assert.Equal(saved,restored.Items.Select(i=>i.Item.Path));Assert.Empty(restored.RunningApps);Assert.True(restored.AppItems[0].IsRunning);}finally{restored.Shutdown();}
            new CedroModernDock.Core.Application.DockPinningService(dock).Unpin(dock.GetItems()[0]);vm.UpdateDockUI();
            Assert.True(Assert.Single(vm.RunningApps).IsRunning);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact]
    public void ExitedAppsDisappearAndOnlyTheRelaunchedAppReturns()
    {
        var repo=new Memory();var vm=new MainWindowViewModel(Services(new(repo)));
        var rows=Enumerable.Range(0,5).Select(i=>new RunningWindowInfo((IntPtr)(810+i),"App"+i,$@"D:\Apps\mac{i}.exe",IsForeground:i==4)).ToArray();
        try
        {
            vm.ApplyRunningWindows(rows);Assert.Equal(5,vm.RunningApps.Count);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),runningProcessPaths:Array.Empty<string>());
            Assert.Empty(vm.RunningApps);
            vm.ApplyRunningWindows(new[]{rows[4]});
            Assert.Equal(rows[4].ExecutablePath,Assert.Single(vm.RunningApps).ExecutablePath);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact]
    public void BackgroundProcessRetainsTheApplicationButUnknownServicesAreNotAdmitted()
    {
        var vm=new MainWindowViewModel(Services(new(new Memory())));const string app=@"D:\Apps\background.exe";
        try
        {
            vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)820,"App",app)});
            var icon=Assert.Single(vm.RunningApps);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),runningProcessPaths:new[]{app,@"D:\Services\unseen.exe"},
                backgroundWindows:new[]{new RunningWindowInfo((IntPtr)820,"App",app)});
            Assert.Same(icon,Assert.Single(vm.RunningApps));Assert.True(icon.IsRunning);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),runningProcessPaths:Array.Empty<string>());
            Assert.Empty(vm.RunningApps);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact]
    public void RefreshKeepsRunningAppInTheMiddleAndPreservesIdentityHistory()
    {
        var repo=new Memory();var vm=new MainWindowViewModel(Services(new(repo)));
        var rows=Enumerable.Range(0,4).Select(i=>new RunningWindowInfo((IntPtr)(830+i),"App"+i,$@"D:\Apps\toggle{i}.exe")).ToArray();
        try
        {
            vm.ApplyRunningWindows(rows);vm.ApplyRunningWindows(new[]{rows[0]});var history=repo.Model.RecentApplications.ToArray();
            vm.ApplyRunningWindows(new[]{rows[0]});
            Assert.Equal(history,repo.Model.RecentApplications);
            Assert.Equal(rows[0].ExecutablePath,Assert.Single(vm.RunningApps).ExecutablePath);
        }
        finally{vm.Shutdown();}
    }
}
