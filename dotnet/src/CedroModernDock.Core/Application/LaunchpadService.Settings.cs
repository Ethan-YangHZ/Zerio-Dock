using CedroModernDock.Core.Models;
namespace CedroModernDock.Core.Application;
public sealed partial class LaunchpadService
{
    public const string SettingsPath="cedro://settings";
    public bool RemoveSettingsEntries()
    {
        var previous=Model.Entries.ToArray();
        if(Model.Entries.RemoveAll(item=>item.Path==SettingsPath)==0)return false;
        try{service.SaveChangesChecked();}catch{Model.Entries.Clear();Model.Entries.AddRange(previous);throw;}return true;
    }
}
