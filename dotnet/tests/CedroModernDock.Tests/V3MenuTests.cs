using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
using CedroModernDock.Views;
namespace CedroModernDock.Tests;
public class V3MenuTests
{
    [AvaloniaTheory]
    [InlineData("start")]
    [InlineData("mypc")]
    [InlineData("trash")]
    [InlineData("ctrlpnl")]
    [InlineData("pconfig")]
    [InlineData("settings")]
    public void SystemItemsHaveExecutableMenusWithoutFakePaths(string module)
    {
        var model=new DockModel { Language=SupportedLanguage.ZH_CN,Items=new(){module=="settings"?new DockSettingsItemModel():new DockWindowsModuleItemModel(module,module)}};
        var dock=new DockService(new Memory(model));var launch=new Launcher();
        var services=new AppServices(dock,new(dock),new(dock,new Screen()),new(launch,launch,launch),new(new Windows()),new Icons(),new(dock));
        var vm=new MainWindowViewModel(services);
        var window=new MainWindow {DataContext=vm};window.SetAppServices(services);window.Show();window.UpdateLayout();Dispatcher.UIThread.RunJobs();
        try
        {
            var button=window.GetVisualDescendants().OfType<Button>().Single(b=>b.DataContext is DockItemViewModel);
            var point=button.TranslatePoint(new Point(button.Bounds.Width/2,button.Bounds.Height/2),window)!.Value;
            window.MouseDown(point,MouseButton.Right);window.MouseUp(point,MouseButton.Right);Dispatcher.UIThread.RunJobs();
            var menu=(ContextMenu?)typeof(MainWindow).GetField("_activeMenu",BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(window);
            Assert.NotNull(menu);Assert.True(menu.IsOpen);
            Assert.Equal(PlacementMode.AnchorAndGravity,menu.Placement);
            Assert.Equal(Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.Top,menu.PlacementAnchor);
            Assert.Equal(Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.Top,menu.PlacementGravity);
            var labels=menu.Items.OfType<MenuItem>().Select(m=>m.Header?.ToString()).ToArray();
            Assert.Contains("打开",labels);
            Assert.DoesNotContain("打开文件所在位置",labels);
            if(module=="settings") Assert.DoesNotContain(services.LocalizationService.Text("dock.menu.unpin"),labels);
            else Assert.Contains(services.LocalizationService.Text("dock.menu.unpin"),labels);
        }
        finally {window.Close();vm.Shutdown();}
    }
    private class Memory(DockModel model):IDockRepository{public DockModel Load()=>model;public void Save(DockModel d){}}
    private class Screen:IScreenBoundsProvider{public ScreenBounds GetPrimaryScreenBounds()=>new(0,0,1920,1080);}
    private class Icons:IIconGateway{public string? ResolveProgramIcon(string p)=>null;public string? ResolveFolderIcon(string p)=>null;public void CacheProgramIcon(string p){}public void CacheFolderIcon(string p){}}
    private class Windows:IWindowQueryGateway{public List<WindowInfo> FindOpenWindows(string? p)=>new();public List<RunningWindowInfo> FindTaskbarWindows()=>new();public void Activate(WindowInfo w){}public void Close(WindowInfo w){}}
    private class Launcher:IProgramLauncher,IFolderLauncher,IWindowsModuleLauncher{public bool Launch(string p,string l)=>true;void IFolderLauncher.Launch(string p,string l){}void IWindowsModuleLauncher.Launch(string p,string l){}}
}
