using Avalonia.Headless.XUnit;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
namespace CedroModernDock.Tests;
public partial class DockSectionsTests
{
    [AvaloniaFact]
    public void ConfirmedConfigAliasDeduplicatesAtStartupAndAfterWindowIdentityChanges()
    {
        const string path=@"D:\Apps\Assistant\app.exe", package="shell-app-id:Package.Family!App", window="shell-app-id:Vendor.Assistant";
        var repo=new Memory();repo.Model.ApplicationIdentityAliases[window]=package;
        repo.Model.RecentApplications=new(){new(path,package,"Package"),new(path,window,"Assistant")};
        var vm=new MainWindowViewModel(Services(new(repo)));
        try
        {
            Assert.Empty(vm.RunningApps);vm.UpdateDockUI();
            foreach(var id in new[]{window,package,window})
            {
                vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)12003,"App",path,id)});
                Assert.Equal(package,Assert.Single(vm.RunningApps).WindowIdentity);
                Assert.True(vm.RunningApps[0].IsRunning);Assert.Single(repo.Model.RecentApplications);
            }
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaTheory][InlineData(false)][InlineData(true)]
    public void VerifiedPackageAndWindowAliasesHaveOneRecentEntry(bool live)
    {
        const string path=@"D:\Apps\Assistant\app.exe", package="shell-app-id:Package.Family!App", window="shell-app-id:Vendor.Assistant";
        var repo=new Memory();repo.Model.RecentApplications=new(){new(path,package,"Package"),new(path,window,"Assistant")};
        var vm=new MainWindowViewModel(Services(new(repo)));
        try
        {
            vm.UpdateDockUI();
            vm.ApplyRunningWindows(live?new[]{new RunningWindowInfo((IntPtr)12001,"Assistant",path,window)}:Array.Empty<RunningWindowInfo>(),
                new Dictionary<string,string?>{{package,window},{window,window},{path,window}});
            if(live) Assert.Equal(window,Assert.Single(vm.RunningApps).WindowIdentity);
            else Assert.Empty(vm.RunningApps);
            Assert.Single(repo.Model.RecentApplications);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact]
    public void PinningOneShellAppDoesNotRemoveDifferentAppOnSameHostFromRecent()
    {
        const string path=@"D:\Apps\Browser\host.exe", first="shell-app-id:WebApp.One", second="shell-app-id:WebApp.Two";
        var repo=new Memory();repo.Model.Items=new(){new DockProgramItemModel("One",@"D:\Desktop\one.lnk")};
        repo.Model.RecentApplications=new(){new(path,first,"One"),new(path,second,"Two")};
        var vm=new MainWindowViewModel(Services(new(repo)));
        try
        {
            vm.UpdateDockUI();vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),
                new Dictionary<string,string?>{{@"D:\Desktop\one.lnk",first},{path,first}});
            Assert.Single(vm.AppItems);Assert.Empty(vm.RunningApps);
            Assert.Equal(second,Assert.Single(repo.Model.RecentApplications).Identity);
        }
        finally{vm.Shutdown();}
    }
}
