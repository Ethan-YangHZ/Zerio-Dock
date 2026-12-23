using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
namespace CedroModernDock.Tests;
public class LaunchpadTests
{
    [Fact] public void MigrationKeepsLegacyRecordsAndManualPinsAndIsIdempotent()
    {
        var repo=new Repo();var manual=new DockFolderItemModel("Manual",@"D:\manual");var desktop=new DockFolderItemModel("Desktop",@"D:\desktop\a.lnk"){DesktopSourcePath=@"D:\desktop\a.lnk",CustomIconPath="custom.png"};
        repo.Model.Items.AddRange(new DockItem[]{manual,desktop});
        var service=new LaunchpadService(new(repo));Assert.True(service.Migrate());Assert.False(service.Migrate());
        Assert.Equal(3,repo.Model.Items.Count);Assert.Same(manual,repo.Model.Items[1]);Assert.Equal("custom.png",Assert.Single(service.Model.Entries).CustomIconPath);
    }
    [Fact] public void DesktopUpdatesLaunchpadWithoutAddingToDock()
    {
        var repo=new Repo();repo.Model.DesktopSyncEnabled=true;var service=new LaunchpadService(new(repo));
        service.ApplyDesktop(new[]{new DesktopEntry(@"D:\desktop\a.txt","中文文件")},null,new[]{@"D:\desktop"});
        Assert.Single(repo.Model.Items);Assert.Single(service.Search("中文"));Assert.Empty(service.Search("missing"));
        service.ApplyDesktop(Array.Empty<DesktopEntry>(),null,new[]{@"D:\desktop"});
        Assert.Empty(service.Model.Entries);Assert.Single(repo.Model.Items);
    }
    [Fact] public void ManualEntryAndDesktopEntryDoNotDuplicateAndKeepOrder()
    {
        var repo=new Repo();repo.Model.DesktopSyncEnabled=true;var service=new LaunchpadService(new(repo));
        service.Add("A",@"D:\desktop\a.txt");service.Add("B","https://example.com");
        service.ApplyDesktop(new[]{new DesktopEntry(@"D:\desktop\a.txt","A"),new DesktopEntry(@"D:\desktop\new.txt","New")},null,new[]{@"D:\desktop"});
        Assert.Equal(3,service.Model.Entries.Count);Assert.Equal("B",service.Model.Entries[1].Label);
        service.Move(service.Model.Entries[2],service.Model.Entries[0]);Assert.Equal("New",service.Model.Entries[0].Label);
    }
    [Fact] public void FailedMigrationAndReorderRestoreData()
    {
        var repo=new Repo();var service=new LaunchpadService(new(repo));service.Add("A","a");service.Add("B","b");
        repo.Fail=true;Assert.Throws<IOException>(()=>service.Migrate());Assert.False(service.Model.Migrated);
        Assert.Throws<IOException>(()=>service.Move(service.Model.Entries[0],service.Model.Entries[1]));Assert.Equal("A",service.Model.Entries[0].Label);
    }
    [Fact] public void RemoveSyncedEntryOnlyChangesRelationshipAndDoesNotReappear()
    {
        var repo=new Repo();repo.Model.DesktopSyncEnabled=true;var service=new LaunchpadService(new(repo));
        var entries=new[]{new DesktopEntry(@"D:\desktop\a.txt","A")};
        service.ApplyDesktop(entries,null,new[]{@"D:\desktop"});service.Remove(service.Model.Entries[0]);
        service.ApplyDesktop(entries,null,new[]{@"D:\desktop"});Assert.Empty(service.Model.Entries);
    }
    [Fact] public void MigratedDesktopApplicationCanBePinnedVisibly()
    {
        var repo=new Repo();repo.Model.Items.Add(new DockFolderItemModel("Shortcut",@"D:\desktop\a.lnk"){DesktopSourcePath=@"D:\desktop\a.lnk",ApplicationPath=@"D:\app.exe"});
        var dock=new DockService(repo);new LaunchpadService(dock).Migrate();
        Assert.True(new DockPinningService(dock).PinProgram(@"D:\app.exe","App"));
        Assert.Contains(dock.GetItems(),item=>item is DockProgramItemModel program && program.ExecutablePath==@"D:\app.exe");
    }
    private sealed class Repo:IDockRepository
    {
        public DockModel Model=new(){Items=new(){new DockSettingsItemModel()}};public bool Fail;
        public DockModel Load()=>Model;public void Save(DockModel model){if(Fail)throw new IOException("Owned fixture");}
    }
}