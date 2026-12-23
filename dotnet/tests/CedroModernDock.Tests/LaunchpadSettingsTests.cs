using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
namespace CedroModernDock.Tests;
public class LaunchpadSettingsTests
{
    [Fact] public void RemovingSettingsEntriesPreservesOtherEntriesAndPinsAndIsIdempotent()
    {
        var repo=new Memory(); var dock=new DockService(repo);var service=new LaunchpadService(dock);
        var file=new DockFolderItemModel("File",@"D:\Desktop\a.txt");
        service.Model.Entries.AddRange(new[]{new DockFolderItemModel("设置",LaunchpadService.SettingsPath),file,new DockFolderItemModel("Settings",LaunchpadService.SettingsPath)});
        var method=typeof(LaunchpadService).GetMethod("RemoveSettingsEntries");Assert.NotNull(method);
        Assert.True((bool)method.Invoke(service,null)!);Assert.False((bool)method.Invoke(service,null)!);
        Assert.Same(file,Assert.Single(service.Model.Entries));
        Assert.IsType<DockSettingsItemModel>(Assert.Single(dock.GetItems()));
        service.Migrate();service.ApplyDesktop(Array.Empty<DesktopEntry>(),null,new[]{@"D:\Desktop"});
        Assert.DoesNotContain(service.Model.Entries,item=>item.Path==LaunchpadService.SettingsPath);
    }
    [Fact] public void FailedSettingsRemovalRestoresOriginalOrder()
    {
        var repo=new Memory();var service=new LaunchpadService(new(repo));
        service.Model.Entries.AddRange(new[]{new DockFolderItemModel("A","a"),new DockFolderItemModel("设置",LaunchpadService.SettingsPath),new DockFolderItemModel("B","b")});
        var original=service.Model.Entries.ToArray();repo.Fail=true;
        var method=typeof(LaunchpadService).GetMethod("RemoveSettingsEntries");Assert.NotNull(method);
        Assert.IsType<IOException>(Assert.Throws<System.Reflection.TargetInvocationException>(()=>method.Invoke(service,null)).InnerException);
        Assert.Equal(original,service.Model.Entries);
    }
    [Fact] public void DesktopAdditionsHaveStableIdsImmediatelyAndNeverAlterPins()
    {
        var repo=new Memory();repo.Model.DesktopSyncEnabled=true;var dock=new DockService(repo);var launchpad=new LaunchpadService(dock);
        Assert.True(launchpad.ApplyDesktop(new[]{new DesktopEntry(@"D:\Desktop\new.txt","new.txt")},null,new[]{@"D:\Desktop"}));
        var entry=Assert.Single(launchpad.Model.Entries);Assert.False(string.IsNullOrWhiteSpace(entry.EntryId));
        Assert.IsType<DockSettingsItemModel>(Assert.Single(dock.GetItems()));
        Assert.False(launchpad.ApplyDesktop(new[]{new DesktopEntry(entry.Path,entry.Label)},null,new[]{@"D:\Desktop"}));
        Assert.Same(entry,Assert.Single(launchpad.Model.Entries));
    }
    private sealed class Memory:IDockRepository
    {public DockModel Model=new(){Items=new(){new DockSettingsItemModel()},Launchpad=new(){Migrated=true}};public bool Fail;public DockModel Load()=>Model;public void Save(DockModel model){if(Fail)throw new IOException("Owned fixture");} }
}
