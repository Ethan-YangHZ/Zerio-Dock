using Avalonia.Headless.XUnit;
using CedroModernDock.Core.Domain;
using CedroModernDock.ViewModels;
namespace CedroModernDock.Tests;
public partial class DockSectionsTests
{
    [AvaloniaFact]public void ReversingRestoreReusesTheSlotAndCompletionCannotReinsertAStaleThumbnail()
    {
        var vm=new MainWindowViewModel(Services(new(new Memory())));var row=new RunningWindowInfo((IntPtr)10803,"Document",@"D:\Apps\reverse.exe",IsMinimized:true);
        try{vm.ApplyRunningWindows(new[]{row});var card=Assert.Single(vm.MinimizedWindows);vm.SetGenieRestoring(row.Handle,true);Assert.Empty(vm.MinimizedWindows);vm.SetGenieRestoring(row.Handle,false);Assert.Same(card,Assert.Single(vm.MinimizedWindows));vm.SetGenieRestoring(row.Handle,true);vm.CompleteMinimizedWindowFlight(row.Handle,false);vm.SetGenieRestoring(row.Handle,false);Assert.Empty(vm.MinimizedWindows);}
        finally{vm.Shutdown();}
    }
    [AvaloniaFact]
    public void MinimizedWindowsHaveSeparateSlotsAndShareAProcessIcon()
    {
        var vm=new MainWindowViewModel(Services(new(new Memory())));
        var windows=new[]{new RunningWindowInfo((IntPtr)10801,"One",@"D:\Apps\mode.exe",IsMinimized:true),new RunningWindowInfo((IntPtr)10802,"Two",@"D:\Apps\mode.exe",IsMinimized:true)};
        try{vm.ApplyRunningWindows(windows);Assert.Single(vm.RunningApps);Assert.True(vm.RunningApps[0].IsRunning);Assert.Equal(2,vm.MinimizedWindows.Count);}
        finally{vm.Shutdown();}
    }
}
