using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Persistence;
namespace CedroModernDock.Tests;
public class V4LaunchpadBulkTests
{
    [Fact]public void SelectionSurvivesSearchPagesAndRenameButPrunesRemovedIds()
    {
        var entries=Enumerable.Range(0,40).Select(i=>new DockFolderItemModel($"Entry{i}",$"{i}.txt"){EntryId=$"id{i}"}).ToArray();
        var selection=new LaunchpadSelection();selection.Select("id2",entries,true,false);selection.Select("id5",entries,false,true);
        Assert.Equal(new[]{"id2","id3","id4","id5"},selection.Selected.Order());
        selection.Select("id30",entries,true,false);entries[30].Label="Renamed";selection.Reconcile(entries.Where(e=>e.EntryId!="id3"));
        Assert.Contains("id30",selection.Selected);Assert.DoesNotContain("id3",selection.Selected);Assert.Equal(4,selection.Selected.Count);
        selection.SelectAll(entries.Skip(35));Assert.Equal(9,selection.Selected.Count);
    }
    [Fact]public void BulkRemovePersistsExclusionsAndRestoresWithoutTouchingRealFile()
    {
        var root=Path.Combine(Path.GetTempPath(),"cedro-v4-bulk-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        var source=Path.Combine(root,"desktop.txt");File.WriteAllText(source,"Do not delete");
        var repository=new JsonDockRepository(Path.Combine(root,"config.json"));repository.SaveChecked(new DockModel{DesktopSyncEnabled=true,Items=new(){new DockSettingsItemModel()}});
        var service=new LaunchpadService(new(repository));service.ApplyDesktop(new[]{new DesktopEntry(source,"Desktop")},null,new[]{root});service.EnsureStableIds();service.Add("Manual","https://example.com");
        var ids=service.Model.Entries.Select(e=>e.EntryId!).ToHashSet();Assert.Equal(2,service.RemoveMany(ids));
        var reopened=new LaunchpadService(new(new JsonDockRepository(Path.Combine(root,"config.json"))));Assert.Empty(reopened.Model.Entries);Assert.Single(reopened.Model.ExcludedPaths);Assert.Equal("Do not delete",File.ReadAllText(source));
        reopened.ApplyDesktop(new[]{new DesktopEntry(source,"Desktop")},null,new[]{root});Assert.Empty(reopened.Model.Entries);
        Assert.Equal(1,reopened.RestoreExcluded());reopened.ApplyDesktop(new[]{new DesktopEntry(source,"Desktop")},null,new[]{root});Assert.Single(reopened.Model.Entries);
    }
    [Fact]public void GroupAcrossPagesKeepsRelativeOrderAndFailedSaveRestoresEverything()
    {
        var repository=new Repo();var service=new LaunchpadService(new(repository));for(int i=0;i<10;i++)service.Add($"{i}",$"{i}.txt");
        var ids=service.Model.Entries.Where(e=>e.Label is "1" or "7" or "9").Select(e=>e.EntryId!).ToHashSet();service.GroupSelected(ids,0);
        Assert.Equal(new[]{"1","7","9","0","2","3","4","5","6","8"},service.Model.Entries.Select(e=>e.Label));
        var before=service.Model.Entries.ToArray();repository.Fail=true;Assert.Throws<IOException>(()=>service.RemoveMany(ids));Assert.Equal(before,service.Model.Entries);Assert.Empty(service.Model.ExcludedPaths);
        Assert.Throws<IOException>(()=>service.GroupSelected(ids,10));Assert.Equal(before,service.Model.Entries);
    }
    [Fact]public void BulkAddDeduplicatesByIdentityPreservingInputOrderAndIdsAcrossRestart()
    {
        var path=Path.Combine(Path.GetTempPath(),"cedro-v4-bulk-add-"+Guid.NewGuid().ToString("N"),"config.json");var repo=new JsonDockRepository(path);repo.SaveChecked(new DockModel{Items=new(){new DockSettingsItemModel()}});var service=new LaunchpadService(new(repo));
        var result=service.AddMany(new[]{new LaunchpadAddition("A","a.lnk","a.exe"),new LaunchpadAddition("Alias","alias.lnk","a.exe"),new LaunchpadAddition("B","b.exe","b.exe")});
        Assert.Equal((2,1),result);Assert.Equal(new[]{"A","B"},service.Model.Entries.Select(e=>e.Label));
        Assert.Equal(service.Model.Entries.Select(e=>e.EntryId),repo.Load().Launchpad!.Entries.Select(e=>e.EntryId));
    }
    private sealed class Repo:IDockRepository
    {
        public DockModel Model=new(){Items=new(){new DockSettingsItemModel()}};public bool Fail;
        public DockModel Load()=>Model;public void Save(DockModel model){if(Fail)throw new IOException("Private save failure");}
    }
}