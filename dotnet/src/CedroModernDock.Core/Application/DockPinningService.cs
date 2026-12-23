using CedroModernDock.Core.Models;
namespace CedroModernDock.Core.Application;

/// <summary>Changes only pin relationships; a failed save restores the previous in-memory list.</summary>
public sealed class DockPinningService(DockService service, Func<string?,string?>? resolveIdentity=null)
{
    private bool Matches(string? first,string? second)=>ApplicationIdentity.Matches(resolveIdentity?.Invoke(first)??first,resolveIdentity?.Invoke(second)??second);
    private string? ItemIdentity(DockItem item)=>resolveIdentity==null?ApplicationIdentity.Executable(item):ApplicationIdentity.Resolved(item,resolveIdentity);
    public bool PinProgram(string path, string label,int? insertionIndex=null)
    {
        var items = service.GetItems();
        if (items.Any(item => item is not DockFolderItemModel { DesktopSourcePath: not null } && Matches(ItemIdentity(item),path))) return false;
        var item = new DockProgramItemModel(label,path);
        items.Insert(Math.Clamp(insertionIndex??items.Count,0,items.Count),item);
        try { service.SaveChangesChecked(); }
        catch { items.Remove(item); throw; }
        return true;
    }
    public bool PinApplication(string launchPath,string executable,string label,int insertionIndex)
    {
        var items=service.GetItems();
        var item=new DockFolderItemModel(label,launchPath){ApplicationPath=executable};
        if(items.Any(existing=>existing is not DockFolderItemModel{DesktopSourcePath:not null}&&Matches(ItemIdentity(existing),ItemIdentity(item))))return false;
        items.Insert(Math.Clamp(insertionIndex,0,items.Count),item);
        try{service.SaveChangesChecked();}catch{items.Remove(item);throw;}
        return true;
    }
    public bool PinLaunchpadEntry(DockFolderItemModel source, int insertionIndex)
    {
        if(source.Path==LaunchpadService.SettingsPath)
        {
            var pins=service.GetItems();if(pins.Any(i=>i is DockSettingsItemModel))return false;
            var settings=new DockSettingsItemModel();pins.Insert(Math.Clamp(insertionIndex,0,pins.Count),settings);
            try{service.SaveChangesChecked();}catch{pins.Remove(settings);throw;}return true;
        }
        if(WindowsModuleCatalog.FromEntryPath(source.Path) is {} module)
        {
            var pins=service.GetItems();
            if(pins.Any(i=>i is DockWindowsModuleItemModel m&&m.Module==module||i is DockFolderItemModel f&&WindowsModuleCatalog.FromEntryPath(f.Path)==module))return false;
            var modulePin=new DockWindowsModuleItemModel(source.Label,module);pins.Insert(Math.Clamp(insertionIndex,0,pins.Count),modulePin);
            try{service.SaveChangesChecked();}catch{pins.Remove(modulePin);throw;}return true;
        }
        if (string.IsNullOrWhiteSpace(source.Path)) return false;
        var items = service.GetItems();
        if (items.Any(existing => existing is not DockFolderItemModel { DesktopSourcePath: not null } &&
            (Matches(ItemIdentity(existing), ItemIdentity(source)) || ApplicationIdentity.Matches(existing.Path, source.Path)))) return false;
        // A pin is an independent launcher. Desktop sync must not own or remove it.
        var copy = new DockFolderItemModel(source.Label, source.Path)
        {
            ApplicationPath = source.ApplicationPath, CustomIconPath = source.CustomIconPath
        };
        items.Insert(Math.Clamp(insertionIndex, 0, items.Count), copy);
        try { service.SaveChangesChecked(); }
        catch { items.Remove(copy); throw; }
        return true;
    }
    public bool Unpin(DockItem item)
    {
        if (item is DockSettingsItemModel && service.GetDock().Launchpad?.Entries.Any(e=>e.Path==LaunchpadService.SettingsPath)!=true) return false;
        var items = service.GetItems();
        int index = items.IndexOf(item);
        if (index < 0) return false;
        items.RemoveAt(index);
        try { service.SaveChangesChecked(); }
        catch { items.Insert(index,item); throw; }
        return true;
    }
}
