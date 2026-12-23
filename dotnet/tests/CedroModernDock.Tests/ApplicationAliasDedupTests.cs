using Avalonia.Headless.XUnit;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
namespace CedroModernDock.Tests;
public partial class DockSectionsTests
{
    [AvaloniaTheory][InlineData(false)][InlineData(true)]
    public void HistoricalExeAndShellAliasesShareOneIconAcrossWindowAndProcessStates(bool running)
    {
        const string path=@"D:\Apps\GenericApp\app.exe",key="shell-app-id:Generic.Package!App";
        var repo=new Memory();repo.Model.RecentApplications=new(){new(path,path,"Old"),new(path,key,"App")};
        var vm=new MainWindowViewModel(Services(new(repo)));
        try
        {
            vm.UpdateDockUI();Assert.Empty(vm.RunningApps);
            vm.ApplyRunningWindows(running?new[]{new RunningWindowInfo((IntPtr)10100,"App",path)}:Array.Empty<RunningWindowInfo>());
            if(running) Assert.Equal(key,Assert.Single(vm.RunningApps).WindowIdentity);
            else Assert.Empty(vm.RunningApps);
            Assert.Single(repo.Model.RecentApplications);
            vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)10100,"One",path,key),new RunningWindowInfo((IntPtr)10101,"Two",path)});
            var icon=Assert.Single(vm.RunningApps);Assert.Equal(key,icon.WindowIdentity);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),runningProcessPaths:new[]{path},
                backgroundWindows:new[]{new RunningWindowInfo((IntPtr)10100,"One",path,key)});Assert.Same(icon,Assert.Single(vm.RunningApps));Assert.True(icon.IsRunning);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),runningProcessPaths:Array.Empty<string>());Assert.Empty(vm.RunningApps);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact]
    public void DuplicatePinnedAliasesHaveOneDisplayIconAndNoDynamicCopy()
    {
        const string exe=@"D:\Apps\app.exe",alias=@"D:\Desktop\app.lnk",key="shell-app-id:Generic.App";
        var repo=new Memory();repo.Model.Items=new(){new DockProgramItemModel("App",exe),new DockProgramItemModel("Alias",alias)};
        var vm=new MainWindowViewModel(Services(new(repo)));
        try
        {
            vm.UpdateDockUI();vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)10102,"App",exe,key)},
                identities:new Dictionary<string,string?>{{exe,key},{alias,key}});
            Assert.Single(vm.AppItems);Assert.Empty(vm.RunningApps);Assert.True(vm.AppItems[0].IsRunning);Assert.Equal(2,repo.Model.Items.Count);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact]
    public void DistinctShellAppsSharingAnExecutableAreNeverMergedByHistory()
    {
        const string path=@"D:\Apps\Shared\host.exe";var repo=new Memory();
        repo.Model.RecentApplications=new(){new(path,"shell-app-id:App.One","One"),new(path,"shell-app-id:App.Two","Two")};
        var vm=new MainWindowViewModel(Services(new(repo)));
        try{vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>());Assert.Empty(vm.RunningApps);Assert.Equal(2,repo.Model.RecentApplications.Count);}
        finally{vm.Shutdown();}
    }
}
