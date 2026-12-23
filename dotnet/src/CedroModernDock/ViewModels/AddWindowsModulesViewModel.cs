using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
namespace CedroModernDock.ViewModels;

public sealed record WindowsModuleEntry(string Name,Bitmap? Icon);
public class AddWindowsModulesViewModel:ViewModelBase
{
    private readonly AppServices _appServices;
    private readonly Action _refresh;
    private readonly LaunchpadService? _launchpad;
    private int _selectedIndex=-1;
    private string _statusText="";
    public ObservableCollection<WindowsModuleEntry> ModuleNames {get;}=new();
    public int SelectedIndex {get=>_selectedIndex;set=>SetProperty(ref _selectedIndex,value);}
    public string StatusText {get=>_statusText;set{if(SetProperty(ref _statusText,value))OnPropertyChanged(nameof(HasStatus));}}
    public bool HasStatus=>StatusText.Length>0;
    public string Title=>_appServices.LocalizationService.Text("windowsModule.modal.title");
    public string Subtitle=>_launchpad!=null?"选择要添加到启动台的 Windows 模块，或一次添加全部。已有项目不会重复添加。":_appServices.LocalizationService.Text("windowsModule.modal.subtitle");
    public string AddButtonText=>_appServices.LocalizationService.Text("windowsModule.modal.addSelected");
    public AddWindowsModulesViewModel(AppServices services,Action refresh,LaunchpadService? launchpad=null)
    {_appServices=services;_refresh=refresh;_launchpad=launchpad;RefreshModuleNames();}
    public void AddSelectedModule()
    {
        if(SelectedIndex<0||SelectedIndex>=WindowsModuleCatalog.All.Count)return;
        AddModules(new[]{WindowsModuleCatalog.All[SelectedIndex].Id});
    }
    public void AddAllModules()=>AddModules(WindowsModuleCatalog.All.Select(m=>m.Id).ToArray());
    private void AddModules(IReadOnlyList<string> ids)
    {
        if(_launchpad!=null)_launchpad.AddWindowsModules(ids,id=>_appServices.LocalizationService.Text(WindowsModuleCatalog.Get(id).LocalizationKey));
        else
        {
            var items=_appServices.DockService.GetItems();var old=items.ToArray();
            foreach(var id in ids)
                if(!items.Any(i=>i is DockWindowsModuleItemModel module&&module.Module==id||i is DockFolderItemModel folder&&WindowsModuleCatalog.FromEntryPath(folder.Path)==id))
                    items.Add(new DockWindowsModuleItemModel(WindowsModuleCatalog.Get(id).Label,id));
            try{if(items.Count!=old.Length)_appServices.DockService.SaveChangesChecked();}
            catch{items.Clear();items.AddRange(old);throw;}
        }
        _refresh();
    }
    public void RefreshModuleNames()
    {
        ModuleNames.Clear();foreach(var module in WindowsModuleCatalog.All)
            ModuleNames.Add(new(_appServices.LocalizationService.Text(module.LocalizationKey),IconLoader.LoadWindowsModuleIcon(module.Id)));
    }
}
