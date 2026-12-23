using ApplicationIdentity = CedroModernDock.Core.Application.ApplicationIdentity;
using Avalonia.Headless.XUnit;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
namespace CedroModernDock.Tests;
public class WindowsModuleIdentityTests
{
    [Theory]
    [InlineData("pconfig","shell-app-id:windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel")]
    [InlineData("mypc","shell-folder:::{20D04FE0-3AEA-1069-A2D8-08002B30309D}")]
    [InlineData("trash","shell-folder:::{645FF040-5081-101B-9F08-00AA002F954E}")]
    [InlineData("ctrlpnl","shell-folder:::{26EE0668-A00A-44D7-9371-BEB064C98683}")]
    public void ModulesUseSurfaceIdentityInsteadOfIconPaths(string module,string identity)
    {
        var item=new DockWindowsModuleItemModel("Renamed",module);
        Assert.Equal(identity,ApplicationIdentity.Executable(item),ignoreCase:true);
        Assert.Contains(identity,ApplicationIdentity.Inputs(item));
    }
    [Theory][InlineData("start")][InlineData("unknown")]
    public void NonWindowModulesDoNotInheritExplorerOrBrokerIdentity(string module)=>Assert.Null(ApplicationIdentity.Executable(new DockWindowsModuleItemModel("Module",module)));
    [AvaloniaTheory]
    [InlineData("pconfig","shell-app-id:windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel")]
    [InlineData("mypc","shell-folder:::{20D04FE0-3AEA-1069-A2D8-08002B30309D}")]
    [InlineData("trash","shell-folder:::{645FF040-5081-101B-9F08-00AA002F954E}")]
    [InlineData("ctrlpnl","shell-folder:::{26EE0668-A00A-44D7-9371-BEB064C98683}")]
    public async Task PinnedModuleMergesOnlyItsOwnSurfaceAndUsesToggle(string module,string identity)
    {
        var item=new DockWindowsModuleItemModel("Module",module);
        var dock=new DockService(new Memory(new DockModel{Items=new(){item}}));
        var gateway=new Gateway(identity);var launch=new NoLaunch();
        var vm=new MainWindowViewModel(new AppServices(dock,new DockAppearanceService(dock),new DockPositioningService(dock,new Screen()),new DockItemActionService(launch,launch,launch),new WindowPreviewService(gateway),new Icons(),new LocalizationService(dock)),listenForLocalization:false);
        try
        {
            vm.UpdateDockUI();vm.ApplyRunningWindows(gateway.FindTaskbarWindows());
            Assert.True(vm.Items.Single().IsRunning);
            Assert.Same(vm.Items.Single(),vm.FindWindowIconOwner((IntPtr)31));
            Assert.Same(vm.RunningApps.Single(),vm.FindWindowIconOwner((IntPtr)32));
            Assert.Null(vm.FindWindowIconOwner((IntPtr)999));
            Assert.Equal(@"C:\Windows\explorer.exe",Assert.Single(vm.RunningApps).ExecutablePath);
            vm.LaunchCommand.Execute(vm.Items.Single());
            for(int i=0;i<100&&!gateway.Minimized;i++)await Task.Delay(10);
            Assert.True(gateway.Minimized);
            Assert.Equal(module,item.Module);Assert.Equal("Module",item.Label);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>());
            Assert.Null(vm.FindWindowIconOwner((IntPtr)31));
        }
        finally{vm.Shutdown();}
    }
    private sealed class Gateway(string identity):IWindowQueryGateway,IWindowStateGateway
    {
        public bool Minimized;
        public List<RunningWindowInfo> FindTaskbarWindows()=>new(){new((IntPtr)31,"Module",@"C:\Windows\System32\ApplicationFrameHost.exe",identity),new((IntPtr)32,"Unrelated folder",@"C:\Windows\explorer.exe","shell-app-id:Microsoft.Windows.Explorer")};
        public List<WindowInfo> FindOpenWindows(string? path)=>ApplicationIdentity.Matches(identity,path)?new(){new((IntPtr)31,"Module")}:new();
        public IntPtr GetForegroundWindow()=>(IntPtr)31;public bool IsMinimized(WindowInfo w)=>false;
        public void Minimize(WindowInfo w)=>Minimized=true;
        public void Activate(WindowInfo w)=>throw new Exception("Foreground module must minimize");public void Close(WindowInfo w)=>throw new Exception();
    }
    private sealed class Memory(DockModel model):IDockRepository{public DockModel Load()=>model;public void Save(DockModel m){}}
    private sealed class Screen:IScreenBoundsProvider{public ScreenBounds GetPrimaryScreenBounds()=>new(0,0,1920,1080);}
    private sealed class Icons:IIconGateway{public string? ResolveProgramIcon(string p)=>null;public string? ResolveFolderIcon(string p)=>null;public void CacheProgramIcon(string p){}public void CacheFolderIcon(string p){}}
    private sealed class NoLaunch:IProgramLauncher,IFolderLauncher,IWindowsModuleLauncher{public bool Launch(string p,string l)=>throw new Exception("Existing windows must not relaunch");void IFolderLauncher.Launch(string p,string l)=>throw new Exception();void IWindowsModuleLauncher.Launch(string p,string l)=>throw new Exception();}
}
