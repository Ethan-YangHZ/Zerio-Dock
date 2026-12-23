using CedroModernDock.Core.Models;
namespace CedroModernDock.Core.Application;
public sealed partial class LaunchpadService(DockService service)
{
    public LaunchpadModel Model => service.GetDock().Launchpad ??= new();
    public bool Migrate()
    {
        if (Model.Migrated) return EnsureStableIds();
        var old = Model.Entries.ToArray();
        foreach(var item in service.GetItems().OfType<DockFolderItemModel>().Where(i=>i.DesktopSourcePath!=null))
            if(!Model.Entries.Any(i=>ApplicationIdentity.Matches(i.Path,item.Path)))
                Model.Entries.Add(new(item.Label,item.Path){DesktopSourcePath=item.DesktopSourcePath,ApplicationPath=item.ApplicationPath,CustomIconPath=item.CustomIconPath});
        foreach(var entry in Model.Entries)entry.EntryId??=Guid.NewGuid().ToString("N");Model.Migrated=true;
        try { service.SaveChangesChecked(); }
        catch { Model.Migrated=false;Model.Entries.Clear();Model.Entries.AddRange(old);throw; }
        return true;
    }
    public IReadOnlyList<DockFolderItemModel> Search(string text) => Model.Entries
        .Where(item=>item.Label.Contains(text.Trim(),StringComparison.OrdinalIgnoreCase)).ToArray();
    public bool Add(string label,string path,string? application=null,int? insertionIndex=null,string? customIconPath=null)
    {
        if(Model.Entries.Any(i=>ApplicationIdentity.Matches(i.Path,path) || ApplicationIdentity.Matches(ApplicationIdentity.Executable(i),application))) return false;
        var item=new DockFolderItemModel(label,path){ApplicationPath=application,CustomIconPath=customIconPath,EntryId=Guid.NewGuid().ToString("N")};
        Model.Entries.Insert(Math.Clamp(insertionIndex??Model.Entries.Count,0,Model.Entries.Count),item);
        try{service.SaveChangesChecked();}catch{Model.Entries.Remove(item);throw;} return true;
    }
    public void Move(DockFolderItemModel item,DockFolderItemModel target)
    {
        if(ReferenceEquals(item,target))return;
        var old=Model.Entries.ToArray();int from=Model.Entries.IndexOf(item),to=Model.Entries.IndexOf(target);
        if(from<0||to<0)return;
        Model.Entries.RemoveAt(from);Model.Entries.Insert(to,item);
        try{service.SaveChangesChecked();}catch{Model.Entries.Clear();Model.Entries.AddRange(old);throw;}
    }
    public void Remove(DockFolderItemModel item)
    {
        if(item.Path==SettingsPath)return;
        int index=Model.Entries.IndexOf(item);if(index<0)return;
        var excluded=Model.ExcludedPaths.ToArray();
        if(item.DesktopSourcePath!=null)Model.ExcludedPaths.Add(item.DesktopSourcePath);
        Model.Entries.RemoveAt(index);
        try{service.SaveChangesChecked();}catch{Model.Entries.Insert(index,item);Model.ExcludedPaths=excluded.ToList();throw;}
    }
    /// <summary>Call only after successful file recycling. Restored desktop files may sync back.</summary>
    public bool RemoveDeletedDesktopPath(string path)
    {
        var previous=Model.Entries.ToArray();var exclusions=Model.ExcludedPaths.ToArray();
        int removed=Model.Entries.RemoveAll(item=>ApplicationIdentity.Matches(item.Path,path)||ApplicationIdentity.Matches(item.DesktopSourcePath,path));
        int cleared=Model.ExcludedPaths.RemoveAll(excluded=>ApplicationIdentity.Matches(excluded,path));
        if(removed==0&&cleared==0)return false;
        try{service.SaveChangesChecked();}
        catch{Model.Entries.Clear();Model.Entries.AddRange(previous);Model.ExcludedPaths=exclusions.ToList();throw;}
        return true;
    }
    public bool ApplyDesktop(IReadOnlyList<DesktopEntry> entries,IReadOnlyDictionary<string,string>? renames,IReadOnlyList<string> scannedRoots)
    {
        Migrate();
        var proxy=new DockModel{DesktopSyncEnabled=service.GetDock().DesktopSyncEnabled,Items=Model.Entries.Cast<DockItem>().ToList(),DesktopExcludedPaths=Model.ExcludedPaths};
        var original=Model.Entries.ToArray();
        var restore=CaptureRenameState();
        bool renamed=ApplyRenamedReferences(entries,renames);
        if(!new DesktopSynchronizer(proxy).Apply(entries,renames,scannedRoots)&&!renamed)return false;
        Model.Entries=proxy.Items.OfType<DockFolderItemModel>().ToList();
        foreach(var added in Model.Entries.Where(e=>!original.Contains(e)))added.EntryId??=Guid.NewGuid().ToString("N");
        try{service.SaveChangesChecked();}
        catch{Model.Entries=original.ToList();restore();throw;}
        return true;
    }
}
