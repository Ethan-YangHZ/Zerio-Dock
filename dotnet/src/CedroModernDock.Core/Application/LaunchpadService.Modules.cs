namespace CedroModernDock.Core.Application;
public sealed partial class LaunchpadService
{
    public (int Added,int Duplicates) AddWindowsModules(IEnumerable<string>? moduleIds=null,Func<string,string>? label=null)
    {
        var modules=(moduleIds??WindowsModuleCatalog.All.Select(m=>m.Id)).Select(WindowsModuleCatalog.Get).ToArray();
        return AddMany(modules.Select(m=>new LaunchpadAddition(label?.Invoke(m.Id)??m.Label,WindowsModuleCatalog.EntryPath(m.Id),null)).ToArray());
    }
}
