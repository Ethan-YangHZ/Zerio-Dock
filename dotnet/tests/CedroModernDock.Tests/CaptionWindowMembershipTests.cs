using Avalonia.Headless.XUnit;
using CedroModernDock.Core.Domain;
using CedroModernDock.ViewModels;

namespace CedroModernDock.Tests;

public partial class DockSectionsTests
{
    [AvaloniaFact]
    public void AdditionalWindowsPublishCaptionMembershipWithoutRebuildingApplicationLayout()
    {
        var vm=new MainWindowViewModel(Services(new(new Memory())));
        var first=new RunningWindowInfo((IntPtr)7801,"First",@"D:\Apps\multi.exe");
        var second=new RunningWindowInfo((IntPtr)7802,"Second",@"D:\Apps\multi.exe");
        try
        {
            vm.ApplyRunningWindows(new[]{first});
            var icon=Assert.Single(vm.RunningApps);
            int membership=0,layouts=0;
            vm.PropertyChanged+=(_,e)=>{if(e.PropertyName==nameof(MainWindowViewModel.WindowIconHandles))membership++;};
            vm.RepositionAction=()=>layouts++;
            vm.ApplyRunningWindows(new[]{first,second});
            Assert.Equal(1,membership);Assert.Equal(0,layouts);
            Assert.Same(icon,Assert.Single(vm.RunningApps));
            Assert.Contains(second.Handle,vm.WindowIconHandles);
            vm.ApplyRunningWindows(new[]{second,first});
            Assert.Equal(1,membership);Assert.Equal(0,layouts);
            vm.ApplyRunningWindows(new[]{second});
            Assert.Equal(2,membership);Assert.Equal(0,layouts);
            Assert.Same(icon,Assert.Single(vm.RunningApps));
        }
        finally{vm.Shutdown();}
    }
}
