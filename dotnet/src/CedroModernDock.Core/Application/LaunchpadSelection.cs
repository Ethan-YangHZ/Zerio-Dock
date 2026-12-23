using CedroModernDock.Core.Models;
namespace CedroModernDock.Core.Application;
/// <summary>IDs remain meaningful across filtering, page changes and renames.</summary>
public sealed class LaunchpadSelection
{
    private readonly HashSet<string> _selected=new(StringComparer.Ordinal);
    private string? _anchor;
    public IReadOnlySet<string> Selected=>_selected;
    public void Clear(){_selected.Clear();_anchor=null;}
    public void Reconcile(IEnumerable<DockFolderItemModel> entries)=>_selected.IntersectWith(entries.Select(e=>e.EntryId!).Where(id=>id!=null));
    public void SelectAll(IEnumerable<DockFolderItemModel> scope){foreach(var entry in scope)if(entry.EntryId is {} id)_selected.Add(id);}
    public void Select(string id,IReadOnlyList<DockFolderItemModel> scope,bool control,bool shift)
    {
        int anchor=scope.ToList().FindIndex(e=>e.EntryId==_anchor),target=scope.ToList().FindIndex(e=>e.EntryId==id);
        if(shift&&anchor>=0&&target>=0){if(!control)_selected.Clear();for(int i=Math.Min(anchor,target);i<=Math.Max(anchor,target);i++)_selected.Add(scope[i].EntryId!);return;}
        if(!control)_selected.Clear();
        if(!_selected.Add(id))_selected.Remove(id);
        _anchor=id;
    }
}