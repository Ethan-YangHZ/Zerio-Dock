using ApplicationIdentity = CedroModernDock.Core.Application.ApplicationIdentity;
using Avalonia.Headless.XUnit;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
namespace CedroModernDock.Tests;
public class TemporaryPayloadIdentityTests
{
    [AvaloniaTheory]
    [InlineData(true)] [InlineData(false)]
    public void TemporaryRuntimeUsesVerifiedParentAcrossPinAndRunningSections(bool verified)
    {
        const string launcher=@"D:\fixture\arbitrary-entry.exe";
        const string payload=@"C:\fixture-temp\arbitrary-engine64.exe";
        var pin=new DockFolderItemModel("Renamed shortcut",@"D:\fixture\shortcut.lnk"){ApplicationPath=launcher};
        var dock=new DockService(new Memory(new DockModel{Items=new(){pin}}));
        var gateway=new Gateway(launcher,payload,verified);var noLaunch=new NoLaunch();
        var vm=new MainWindowViewModel(new AppServices(dock,new DockAppearanceService(dock),new DockPositioningService(dock,new Screen()),new DockItemActionService(noLaunch,noLaunch,noLaunch),new WindowPreviewService(gateway),new Icons(),new LocalizationService(dock)),listenForLocalization:false);
        try
        {
            vm.UpdateDockUI();vm.ApplyRunningWindows(gateway.FindTaskbarWindows());
            Assert.Equal(verified,vm.Items.Single().IsRunning);
            if(verified)Assert.Empty(vm.RunningApps);
            else Assert.Equal(payload,Assert.Single(vm.RunningApps).ExecutablePath);
            Assert.Equal(launcher,pin.ApplicationPath);Assert.Equal(@"D:\fixture\shortcut.lnk",pin.Path);
        }
        finally{vm.Shutdown();}
    }
    private sealed class Gateway(string launcher,string payload,bool verified):IWindowQueryGateway
    {
        public string? ResolveExecutableIdentity(string? path)
        {
            if(!ApplicationIdentity.Matches(path,payload))return path;
            var processes=new Dictionary<uint,RuntimeProcessInfo>{[20]=new(20,10,payload,200),[10]=new(10,0,launcher,100)};
            return RuntimeProcessIdentity.Resolve(20,processes,(_,_)=>verified);
        }
        public List<RunningWindowInfo> FindTaskbarWindows()=>new(){new(new IntPtr(31),"First document",payload),new(new IntPtr(32),"Second document",payload)};
        public List<WindowInfo> FindOpenWindows(string? path)=>new();public void Activate(WindowInfo window){}public void Close(WindowInfo window){}
    }
    private sealed class Memory(DockModel model):IDockRepository{public DockModel Load()=>model;public void Save(DockModel changed){}}
    private sealed class Screen:IScreenBoundsProvider{public ScreenBounds GetPrimaryScreenBounds()=>new(0,0,1920,1080);}
    private sealed class Icons:IIconGateway{public string? ResolveProgramIcon(string path)=>null;public string? ResolveFolderIcon(string path)=>null;public void CacheProgramIcon(string path){}public void CacheFolderIcon(string path){}}
    private sealed class NoLaunch:IProgramLauncher,IFolderLauncher,IWindowsModuleLauncher{public bool Launch(string path,string label)=>throw new InvalidOperationException("No application may be launched by an identity test.");void IFolderLauncher.Launch(string path,string label)=>throw new InvalidOperationException();void IWindowsModuleLauncher.Launch(string path,string label)=>throw new InvalidOperationException();}
}