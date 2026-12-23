using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
namespace CedroModernDock.Tests;
public class TaskbarIconBindingTests
{
    [AvaloniaFact]
    public async Task BothSectionsRequestTheirActualWindowIconAndClosingRestoresPinnedIcon()
    {
        var folder=new DockFolderItemModel("Unrelated label",@"D:\test\entry.lnk"){ApplicationPath=@"D:\test\entry.exe"};
        var repository=new Memory(new DockModel{Items=new(){folder}});var dock=new DockService(repository);var icons=new Icons();var none=new NoLaunch();
        var vm=new MainWindowViewModel(new AppServices(dock,new DockAppearanceService(dock),new DockPositioningService(dock,new Screen()),new DockItemActionService(none,none,none),new WindowPreviewService(new Windows()),icons,new LocalizationService(dock)),listenForLocalization:false);
        try
        {
            vm.UpdateDockUI();var pinned=vm.Items.Single();var original=pinned.OriginalIcon;
            vm.ApplyRunningWindows(new[]{new RunningWindowInfo(new IntPtr(10),"window",folder.ApplicationPath),new RunningWindowInfo(new IntPtr(20),"different",@"D:\test\other.exe")});
            for(int i=0;i<30&&(icons.Calls.Count<2||ReferenceEquals(pinned.Icon,original));i++){await Task.Delay(20);Dispatcher.UIThread.RunJobs();}
            Assert.Contains(icons.Calls,c=>c.Window==new IntPtr(10)&&c.Path==folder.ApplicationPath);
            Assert.Contains(icons.Calls,c=>c.Window==new IntPtr(20)&&c.Path==@"D:\test\other.exe");
            Assert.NotNull(pinned.Icon);Assert.NotSame(original,pinned.Icon);Assert.NotNull(vm.RunningApps.Single().Icon);
            var runtime=pinned.Icon;vm.UpdateDockUI();Assert.Same(runtime,pinned.Icon);
            Assert.Same(original,pinned.OriginalIcon);Assert.Equal(folder.Path,pinned.Item.Path);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>());Dispatcher.UIThread.RunJobs();
            Assert.Same(original,pinned.Icon);Assert.Empty(vm.RunningApps);
        }
        finally{vm.Shutdown();}
    }
    private sealed class Memory(DockModel model):IDockRepository{public DockModel Load()=>model;public void Save(DockModel changed){}}
    private sealed class Screen:IScreenBoundsProvider{public ScreenBounds GetPrimaryScreenBounds()=>new(0,0,1920,1080);}
    private sealed class Windows:IWindowQueryGateway{public List<WindowInfo> FindOpenWindows(string? path)=>new();public List<RunningWindowInfo> FindTaskbarWindows()=>new();public void Activate(WindowInfo window){}public void Close(WindowInfo window){}}
    private sealed class Icons:IIconGateway
    {
        public List<(string Path,IntPtr Window)> Calls{get;}=new();
        public string? ResolveProgramIcon(string path)=>null;public string? ResolveFolderIcon(string path)=>System.IO.Path.Combine(AppContext.BaseDirectory, "folder.png");public void CacheProgramIcon(string path){}public void CacheFolderIcon(string path){}
        public Task<string?> ResolveTaskbarIconAsync(string path,IntPtr window,string identity,int pixels=256){Calls.Add((path,window));return Task.FromResult<string?>(System.IO.Path.Combine(AppContext.BaseDirectory, "logo_256.png"));}
    }
    private sealed class NoLaunch:IProgramLauncher,IFolderLauncher,IWindowsModuleLauncher{public bool Launch(string path,string label)=>false;void IFolderLauncher.Launch(string path,string label){}void IWindowsModuleLauncher.Launch(string path,string label){}}
}
