using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Persistence;
namespace CedroModernDock.Tests;
public class DesktopSynchronizationTests
{
    [Fact]
    public void NewDesktopEntriesAppendWithoutResettingManualOrderAndDeduplicateApplications()
    {
        var dock = new DockModel { DesktopSyncEnabled = true, Items = new() { new DockProgramItemModel("Pinned", @"D:\app.exe"), new DockFolderItemModel("Manual", @"D:\Manual") } };
        var sync = new DesktopSynchronizer(dock);
        Assert.True(sync.Apply(new[] { new DesktopEntry(@"D:\Desktop\App.lnk", "App", @"D:\app.exe"), new DesktopEntry(@"D:\Desktop\notes.txt", "notes.txt") }));
        Assert.Equal(new[] { "Pinned", "Manual", "notes.txt" }, dock.Items.Select(i => i.Label));
        Assert.False(sync.Apply(new[] { new DesktopEntry(@"D:\Desktop\App.lnk", "App", @"D:\app.exe"), new DesktopEntry(@"D:\Desktop\notes.txt", "notes.txt") }));
    }
    [Fact]
    public void RenamePreservesCustomIconAndUserOrder()
    {
        var entry = new DockFolderItemModel("old", @"D:\Desktop\old") { DesktopSourcePath = @"D:\Desktop\old", CustomIconPath = @"D:\private\icon.png" };
        var dock = new DockModel { DesktopSyncEnabled = true, Items = new() { entry, new DockFolderItemModel("Manual", @"D:\Manual") } };
        new DesktopSynchronizer(dock).Apply(new[] { new DesktopEntry(@"D:\Desktop\new", "new") }, new Dictionary<string,string> { [entry.Path] = @"D:\Desktop\new" });
        Assert.Same(entry, dock.Items[0]); Assert.Equal("new", entry.Label); Assert.Equal(@"D:\Desktop\new", entry.Path); Assert.Equal(@"D:\private\icon.png", entry.CustomIconPath);
    }
    [Fact]
    public void MissingDesktopEntryRemovesOnlyItsDockModel()
    {
        string source = Path.Combine(Path.GetTempPath(), "CedroV2Tests", Guid.NewGuid().ToString("N"), "document.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(source)!); File.WriteAllText(source,"Keep this real file");
        var manual = new DockFolderItemModel("Manual", @"D:\Manual");
        var dock = new DockModel { DesktopSyncEnabled = true, Items = new() { manual, new DockFolderItemModel("document", source) { DesktopSourcePath = source } } };
        new DesktopSynchronizer(dock).Apply(Array.Empty<DesktopEntry>());
        Assert.Same(manual, Assert.Single(dock.Items)); Assert.Equal("Keep this real file",File.ReadAllText(source));
    }
    [Fact]
    public void RemovingDockEntrySuppressesResyncWithoutDeletingDesktopFile()
    {
        var repository = new JsonDockRepository(Path.Combine(Path.GetTempPath(),"CedroV2Tests",Guid.NewGuid().ToString("N"),"config.json"));
        var entry = new DesktopEntry(@"D:\Desktop\entry.txt","entry.txt");
        var dock = new DockModel { DesktopSyncEnabled = true };
        new DesktopSynchronizer(dock).Apply(new[] { entry }); repository.SaveChecked(dock);
        var service = new DockService(repository); service.RemoveItem(0);
        new DesktopSynchronizer(service.GetDock()).Apply(new[] { entry });
        Assert.Empty(service.GetItems()); Assert.Contains(entry.Path, repository.Load().DesktopExcludedPaths);
    }
    [Fact]
    public void DisabledSyncLeavesExistingItemsAndConfigurationUntouched()
    {
        var dock = new DockModel(); Assert.False(new DesktopSynchronizer(dock).Apply(new[] { new DesktopEntry(@"D:\Desktop\file.txt","file.txt") })); Assert.Empty(dock.Items);
    }
}