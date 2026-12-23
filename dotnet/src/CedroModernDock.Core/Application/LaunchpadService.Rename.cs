using CedroModernDock.Core.Models;
namespace CedroModernDock.Core.Application;

public sealed partial class LaunchpadService
{
    public bool Rename(DockFolderItemModel item,string label,string? newDesktopPath=null)
    {
        if(item.Path==SettingsPath)throw new InvalidOperationException("设置项目不能重命名。");
        if(!Model.Entries.Contains(item))throw new InvalidOperationException("项目已变化，请刷新后重试。");
        label=label.Trim();if(label.Length is 0 or >255)throw new ArgumentException("名称不能为空，且不能超过 255 个字符。");
        if(item.Label==label&&(newDesktopPath==null||item.Path==newDesktopPath))return false;
        var restore=CaptureRenameState();
        if(newDesktopPath!=null)UpdateRenamedReferences(item.Path,newDesktopPath,label);
        item.Label=label;
        try{service.SaveChangesChecked();}catch{restore();throw;}
        return true;
    }
    private Action CaptureRenameState()
    {
        var dock=service.GetDock();
        var metadata=Model.Entries.Concat(dock.Items.OfType<DockFolderItemModel>()).Distinct()
            .Select(i=>(Item:i,i.Path,i.Label,i.DesktopSourcePath,i.ApplicationPath)).ToArray();
        var excluded=Model.ExcludedPaths.ToArray();var dockExcluded=dock.DesktopExcludedPaths.ToArray();
        return ()=>{
            foreach(var m in metadata){m.Item.Path=m.Path;m.Item.Label=m.Label;m.Item.DesktopSourcePath=m.DesktopSourcePath;m.Item.ApplicationPath=m.ApplicationPath;}
            Model.ExcludedPaths=excluded.ToList();dock.DesktopExcludedPaths=dockExcluded.ToList();
        };
    }
    private void UpdateRenamedReferences(string oldPath,string newPath,string label)
    {
        var dock=service.GetDock();
        foreach(var related in Model.Entries.Concat(dock.Items.OfType<DockFolderItemModel>()).Distinct())
        {
            if(ApplicationIdentity.Matches(related.Path,oldPath)){related.Path=newPath;related.Label=label;}
            if(ApplicationIdentity.Matches(related.DesktopSourcePath,oldPath))related.DesktopSourcePath=newPath;
            if(ApplicationIdentity.Matches(related.ApplicationPath,oldPath))related.ApplicationPath=newPath;
        }
        foreach(var paths in new[]{Model.ExcludedPaths,dock.DesktopExcludedPaths})
            for(int i=0;i<paths.Count;i++)if(ApplicationIdentity.Matches(paths[i],oldPath))paths[i]=newPath;
    }
    private bool ApplyRenamedReferences(IReadOnlyList<DesktopEntry> entries,IReadOnlyDictionary<string,string>? renames)
    {
        if(renames==null||!service.GetDock().DesktopSyncEnabled)return false;
        bool changed=false;
        foreach(var pair in renames)
        {
            string path=pair.Value;
            for(int n=0;n<renames.Count&&renames.TryGetValue(path,out var next)&&next!=path;n++)path=next;
            var entry=entries.FirstOrDefault(e=>ApplicationIdentity.Matches(e.Path,path));if(entry==null)continue;
            bool exists=Model.Entries.Concat(service.GetDock().Items.OfType<DockFolderItemModel>()).Any(i=>ApplicationIdentity.Matches(i.Path,pair.Key)||ApplicationIdentity.Matches(i.DesktopSourcePath,pair.Key));
            if(exists||Model.ExcludedPaths.Concat(service.GetDock().DesktopExcludedPaths).Any(p=>ApplicationIdentity.Matches(p,pair.Key)))
            {UpdateRenamedReferences(pair.Key,entry.Path,entry.Label);changed=true;}
        }
        return changed;
    }
}
