using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
using CedroModernDock.Views;

namespace CedroModernDock.Tests;
public partial class DockSectionsTests
{
    [AvaloniaTheory][InlineData(false)][InlineData(true)]
    public void MiddleShowsOnlyRunningAppsAcrossMinimizeBackgroundExitAndRelaunch(bool vertical)
    {
        var repo=new Memory();repo.Model.VerticalDock=vertical;repo.Model.AutoHide=new(){Enabled=false};repo.Model.AuroraOptions=new(){MagnificationEnabled=false};
        var services=Services(new(repo));var vm=new MainWindowViewModel(services);var window=new MainWindow{DataContext=vm};window.SetAppServices(services);window.Show();vm.UpdateDockUI();
        ((CancellationTokenSource?)typeof(MainWindowViewModel).GetField("_indicatorCts",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(vm))?.Cancel();
        var rows=Enumerable.Range(0,5).Select(i=>new RunningWindowInfo((IntPtr)(9900+i),"App"+i,$@"D:\Apps\middle{i}.exe")).ToArray();
        void Settle(){Dispatcher.UIThread.RunJobs();window.UpdateLayout();}
        Rect Bounds(Visual c)=>new Rect(c.Bounds.Size).TransformToAABB(c.TransformToVisual(window)!.Value);
        try
        {
            vm.ApplyRunningWindows(rows);Settle();
            var middle=window.FindControl<ItemsControl>("RecentItems")!;
            Assert.Same(vm.RunningApps,middle.ItemsSource);
            Assert.Null(window.FindControl<ItemsControl>("ActiveItems"));
            Assert.Equal(5,middle.GetVisualDescendants().OfType<Button>().Count());
            var separator=window.FindControl<Image>(vertical?"WaveSeparatorVertical":"WaveSeparatorHorizontal")!;
            Assert.True(separator.IsVisible);
            foreach(var b in middle.GetVisualDescendants().OfType<Button>())
                Assert.True(vertical?Bounds(b).Top>=Bounds(separator).Bottom:Bounds(b).Left>=Bounds(separator).Right);
            var order=vm.RunningApps.ToArray();int changes=0;vm.RunningApps.CollectionChanged+=(_,_)=>changes++;
            vm.ApplyRunningWindows(rows.Reverse().ToArray());Settle();
            Assert.Equal(order,vm.RunningApps);Assert.Equal(0,changes);
            var icon=vm.RunningApps[0];
            vm.ApplyRunningWindows(rows.Select(w=>w with{IsMinimized=true}).ToArray());Settle();
            Assert.Equal(5,vm.RunningApps.Count);Assert.True(icon.IsRunning);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),runningProcessPaths:new[]{rows[0].ExecutablePath},backgroundWindows:new[]{rows[0]});Settle();
            Assert.Same(icon,Assert.Single(vm.RunningApps));Assert.True(icon.IsRunning);
            Assert.Single(middle.GetVisualDescendants().OfType<Button>());
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),runningProcessPaths:Array.Empty<string>());Settle();
            Assert.Empty(vm.RunningApps);
            Assert.False(separator.IsVisible);
            var restarted=rows[0];
            vm.ApplyRunningWindows(new[]{restarted});Settle();
            Assert.Equal(restarted.ExecutablePath,Assert.Single(vm.RunningApps).ExecutablePath);
            Assert.Single(middle.GetVisualDescendants().OfType<Button>());
            Assert.True(separator.IsVisible);
        }
        finally{window.Close();vm.Shutdown();}
    }
}
