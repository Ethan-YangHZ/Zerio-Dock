using CedroModernDock.Core.Models;
namespace CedroModernDock.Core.Application;
public sealed record LaunchpadAddition(string Label,string Path,string? Application);
public sealed partial class LaunchpadService
{
    public bool EnsureStableIds()
    {
        var old=Model.Entries.Select(e=>(Entry:e,e.EntryId)).ToArray();var ids=new HashSet<string>();bool changed=false;
        foreach(var entry in Model.Entries)if(string.IsNullOrWhiteSpace(entry.EntryId)||!ids.Add(entry.EntryId)){entry.EntryId=Guid.NewGuid().ToString("N");ids.Add(entry.EntryId);changed=true;}
        if(!changed)return false;
        try{service.SaveChangesChecked();}catch{foreach(var before in old)before.Entry.EntryId=before.EntryId;throw;}return true;
    }
    public int RemoveMany(IReadOnlySet<string> ids)
    {
        var old=Model.Entries.ToArray();var excluded=Model.ExcludedPaths.ToArray();var targets=old.Where(e=>e.Path!=SettingsPath&&e.EntryId!=null&&ids.Contains(e.EntryId)).ToArray();
        if(targets.Length==0)return 0;
        foreach(var entry in targets){if(entry.DesktopSourcePath is {} source&&!Model.ExcludedPaths.Any(p=>ApplicationIdentity.Matches(p,source)))Model.ExcludedPaths.Add(source);Model.Entries.Remove(entry);}
        try{service.SaveChangesChecked();}catch{Model.Entries=old.ToList();Model.ExcludedPaths=excluded.ToList();throw;}return targets.Length;
    }
    public int RestoreExcluded()
    {
        var old=Model.ExcludedPaths.ToArray();if(old.Length==0)return 0;Model.ExcludedPaths.Clear();
        try{service.SaveChangesChecked();}catch{Model.ExcludedPaths=old.ToList();throw;}return old.Length;
    }
    public void GroupSelected(IReadOnlySet<string> ids,int insertionIndex)
    {
        var old=Model.Entries.ToArray();var selected=old.Where(e=>e.Path!=SettingsPath&&e.EntryId!=null&&ids.Contains(e.EntryId)).ToArray();if(selected.Length==0)return;
        int index=old.Take(Math.Clamp(insertionIndex,0,old.Length)).Count(e=>!selected.Contains(e));
        Model.Entries=old.Except(selected).ToList();Model.Entries.InsertRange(index,selected);
        try{service.SaveChangesChecked();}catch{Model.Entries=old.ToList();throw;}
    }
    public (int Added,int Duplicates) AddMany(IReadOnlyList<LaunchpadAddition> additions,int? insertionIndex=null)
    {
        var old=Model.Entries.ToArray();int added=0,duplicates=0,index=Math.Clamp(insertionIndex??old.Length,0,old.Length);
        foreach(var addition in additions){if(Model.Entries.Any(e=>ApplicationIdentity.Matches(e.Path,addition.Path)||ApplicationIdentity.Matches(ApplicationIdentity.Executable(e),addition.Application))){duplicates++;continue;}
            Model.Entries.Insert(index++,new(addition.Label,addition.Path){ApplicationPath=addition.Application,EntryId=Guid.NewGuid().ToString("N")});added++;}
        if(added>0)try{service.SaveChangesChecked();}catch{Model.Entries=old.ToList();throw;}return(added,duplicates);
    }
}
