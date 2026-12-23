using Avalonia.Headless.XUnit;
using CedroModernDock.Core.Domain;
using CedroModernDock.ViewModels;
namespace CedroModernDock.Tests;
public partial class DockSectionsTests
{
    [AvaloniaFact]
    public void AHistoricalAppWithOnlyAResidentHelperDoesNotAppearInTheMiddle()
    {
        const string path=@"D:\Apps\Preview\Preview.exe";
        var repo=new Memory();
        repo.Model.RecentApplications.Add(new(path,path,"Preview"));
        var vm=new MainWindowViewModel(Services(new(repo)));
        var window=new RunningWindowInfo((IntPtr)1510,"Preview",path);
        try
        {
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),runningProcessPaths:new[]{path});
            Assert.Empty(vm.RunningApps);
            vm.ApplyRunningWindows(new[]{window},runningProcessPaths:new[]{path});
            Assert.Single(vm.RunningApps);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),runningProcessPaths:new[]{path});
            Assert.Empty(vm.RunningApps);
            Assert.Single(repo.Model.RecentApplications);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact]
    public void AHiddenMainWindowKeepsOnlyItsOwnAppFromASharedExecutable()
    {
        const string path=@"D:\Apps\Browser\Host.exe";
        const string first="shell-app-id:Browser.App.One",second="shell-app-id:Browser.App.Two";
        var repo=new Memory();
        repo.Model.RecentApplications.Add(new(path,first,"First"));
        repo.Model.RecentApplications.Add(new(path,second,"Second"));
        var vm=new MainWindowViewModel(Services(new(repo)));
        var hidden=new RunningWindowInfo((IntPtr)1511,"Second",path,second);
        try
        {
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),runningProcessPaths:new[]{path},backgroundWindows:new[]{hidden});
            var app=Assert.Single(vm.RunningApps);
            Assert.Equal(second,app.WindowIdentity);
            Assert.True(app.IsRunning);
            Assert.Empty(vm.MinimizedWindows);
            vm.UpdateDockUI();
            Assert.Same(app,Assert.Single(vm.RunningApps));
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),runningProcessPaths:new[]{path});
            Assert.Empty(vm.RunningApps);
        }
        finally{vm.Shutdown();}
    }

    [AvaloniaFact]public void PinnedLauncherKeepsItsDotWhenOnlyTheVerifiedRuntimeRemains()
    {
        const string launcher=@"D:\Apps\pinned.exe",runtime=@"D:\Apps\runtime\pinned.exe",id="shell-app-id:Pinned.Background";
        var vm=new MainWindowViewModel(Services(new(new Memory())));vm.UpdateDockUI();
        try
        {
            vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)1500,"Pinned",runtime,id)},new Dictionary<string,string?>{{launcher,id},{runtime,id}});
            Assert.True(vm.Items.Single().IsRunning);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),new Dictionary<string,string?>{{launcher,launcher},{runtime,launcher}},new[]{launcher,runtime});
            Assert.True(vm.Items.Single().IsRunning);Assert.Empty(vm.RunningApps);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),runningProcessPaths:Array.Empty<string>());Assert.False(vm.Items.Single().IsRunning);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact]public void ClosingWindowKeepsItsShellIdentityAndRunningDotUntilItsProcessExits()
    {
        var vm=new MainWindowViewModel(Services(new(new Memory())));vm.UpdateDockUI();
        const string exe=@"D:\Apps\shell-background.exe",id="shell-app-id:Background.App";
        try
        {
            vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)1400,"Background",exe,id)});var app=Assert.Single(vm.RunningApps);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),runningProcessPaths:new[]{exe,@"D:\Apps\pinned.exe"},
                backgroundWindows:new[]{new RunningWindowInfo((IntPtr)1400,"Background",exe,id)});
            Assert.Same(app,Assert.Single(vm.RunningApps));Assert.True(app.IsRunning);Assert.True(vm.Items.Single().IsRunning);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),runningProcessPaths:Array.Empty<string>());
            Assert.Empty(vm.RunningApps);Assert.False(vm.Items.Single().IsRunning);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact]public void ClickingAndResolvingApplicationIdentityKeepsExistingSlotsAndOnlyAppendsNewApps()
    {
        var vm=new MainWindowViewModel(Services(new(new Memory())));
        var rows=Enumerable.Range(0,3).Select(i=>new RunningWindowInfo((IntPtr)(1200+i),"App"+i,$@"D:\Apps\order{i}.exe")).ToArray();
        try
        {
            vm.ApplyRunningWindows(rows);var original=vm.RunningApps.ToArray();
            var updated=rows.Reverse().Select(w=>w.Handle==rows[1].Handle?w with{ApplicationIdentity="shell-app-id:Order.App",IsForeground=true}:w).ToArray();
            vm.ApplyRunningWindows(updated);Assert.Equal(original,vm.RunningApps);
            vm.ApplyRunningWindows(updated.Append(new RunningWindowInfo((IntPtr)1204,"New",@"D:\Apps\new-order.exe")).ToArray());
            Assert.Equal(original,vm.RunningApps.Take(3));Assert.Equal(@"D:\Apps\new-order.exe",vm.RunningApps.Last().ExecutablePath);
            vm.ApplyRunningWindows(updated.Reverse().Append(new RunningWindowInfo((IntPtr)1204,"New",@"D:\Apps\new-order.exe",IsForeground:true)).ToArray());
            Assert.Equal(original,vm.RunningApps.Take(3));
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact]public void VerifiedExecutableAliasDoesNotMoveAnExistingMinimizedWindowToTheRight()
    {
        var vm=new MainWindowViewModel(Services(new(new Memory())));
        const string launcher=@"D:\Apps\order-launcher.exe",runtime=@"D:\Apps\runtime\order.exe";
        var rows=new[]{new RunningWindowInfo((IntPtr)1300,"First",launcher,IsMinimized:true),new RunningWindowInfo((IntPtr)1301,"Second",@"D:\Apps\other.exe",IsMinimized:true)};
        try
        {
            vm.ApplyRunningWindows(rows);var original=vm.MinimizedWindows.ToArray();
            vm.ApplyRunningWindows(new[]{rows[1],rows[0] with{ExecutablePath=runtime}},new Dictionary<string,string?>{{launcher,runtime},{runtime,runtime}});
            Assert.Equal(original,vm.MinimizedWindows);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact]public void BackgroundProcessesKeepIndicatorsAndMiddleMembershipUntilExit()
    {
        var repo=new Memory();var vm=new MainWindowViewModel(Services(new(repo)));vm.UpdateDockUI();
        var rows=Enumerable.Range(0,5).Select(i=>new RunningWindowInfo((IntPtr)(1100+i),"App"+i,$@"D:\Apps\background{i}.exe")).ToArray();
        try
        {
            vm.ApplyRunningWindows(rows);var ordered=vm.RunningApps.ToArray();
            var paths=rows.Select(w=>w.ExecutablePath).Append(@"D:\Apps\pinned.exe").ToArray();
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),runningProcessPaths:paths,backgroundWindows:rows);
            Assert.Equal(ordered,vm.RunningApps);Assert.All(vm.RunningApps,a=>Assert.True(a.IsRunning));Assert.True(vm.Items.Single().IsRunning);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>(),runningProcessPaths:Array.Empty<string>());
            Assert.Empty(vm.RunningApps);Assert.False(vm.Items.Single().IsRunning);
        }
        finally{vm.Shutdown();}
    }
    [Fact]public void NativeProcessPresenceRequiresTheExactExecutablePath()
    {
        var path=System.Diagnostics.Process.GetCurrentProcess().MainModule!.FileName;
        var other=Path.Combine(Path.GetPathRoot(path)!,"NoSuchAppInstallation",Path.GetFileName(path));
        var found=CedroModernDock.Infrastructure.Windows.Native.RuntimeProcessSnapshot.FindMatchingExecutables(new[]{path,other});
        Assert.Contains(path,found,StringComparer.OrdinalIgnoreCase);Assert.DoesNotContain(other,found);
    }
    [Fact]public void BackgroundPresenceRecognizesAnAlreadyVerifiedLauncherRuntimeAlias()
    {
        using var process=System.Diagnostics.Process.GetCurrentProcess();var runtime=process.MainModule!.FileName;
        var launcher=Path.Combine(Path.GetDirectoryName(runtime)!,"verified-launcher.exe");
        var gateway=new CedroModernDock.Infrastructure.Windows.Adapters.Win32WindowQueryGateway();
        typeof(CedroModernDock.Infrastructure.Windows.Adapters.Win32WindowQueryGateway).GetField("_runtimePaths",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.SetValue(gateway,new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){{runtime,launcher}});
        Assert.Contains(launcher,gateway.FindRunningExecutablePaths(new[]{launcher}));
    }
    [AvaloniaFact]public void MinimizingAddsWindowCardsWithoutRemovingOrReorderingApplicationIcons()
    {
        var vm=new MainWindowViewModel(Services(new(new Memory())));
        var rows=Enumerable.Range(0,4).Select(i=>new RunningWindowInfo((IntPtr)(1000+i),"App"+i,$@"D:\Apps\presence{i}.exe")).ToArray();
        try
        {
            vm.ApplyRunningWindows(rows);var old=vm.RunningApps.ToArray();
            vm.ApplyRunningWindows(rows.Reverse().Select(w=>w with{IsForeground=true}).ToArray());
            Assert.Equal(old,vm.RunningApps);
            vm.ApplyRunningWindows(rows.Select(w=>w with{IsMinimized=true}).ToArray());
            Assert.Equal(old,vm.RunningApps);Assert.Equal(4,vm.MinimizedWindows.Count);
            var right=vm.MinimizedWindows.ToArray();vm.ApplyRunningWindows(rows.Reverse().Select(w=>w with{IsMinimized=true}).ToArray());Assert.Equal(right,vm.MinimizedWindows);
            Assert.Equal(old,vm.RunningApps);
            vm.ApplyRunningWindows(rows);Assert.Equal(old,vm.RunningApps);Assert.Empty(vm.MinimizedWindows);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>());Assert.Empty(vm.RunningApps);
        }
        finally{vm.Shutdown();}
    }
}
