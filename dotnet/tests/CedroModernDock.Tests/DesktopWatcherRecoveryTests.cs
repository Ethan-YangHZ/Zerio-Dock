using Avalonia.Headless.XUnit;
using CedroModernDock.Core.Domain;
using CedroModernDock.Infrastructure.Windows.Persistence;
using CedroModernDock.ViewModels;
using System.Reflection;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Adapters;

namespace CedroModernDock.Tests;

public class DesktopWatcherRecoveryTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task RenameSurvivesUnreadableRootAndPreservesModelIconAndOrder(int unavailableScans)
    {
        string fixture = Path.Combine(Path.GetTempPath(), "CedroV2Tests", "WatcherRecovery", Guid.NewGuid().ToString("N"));
        string root = Path.Combine(fixture, "Desktop");
        string offline = Path.Combine(fixture, "DesktopOffline");
        Directory.CreateDirectory(root);
        string oldPath = Path.Combine(root, "old.txt");
        string newPath = Path.Combine(root, "new.txt");
        string customIcon = Path.Combine(fixture, "custom-icon.png");
        File.WriteAllText(oldPath, "Preserve this test document.");
        File.WriteAllText(customIcon, "Custom icon metadata fixture.");
        var before = new DockFolderItemModel("Before", Path.Combine(fixture, "ManualBefore"));
        var renamed = new DockFolderItemModel("old.txt", oldPath)
        {
            DesktopSourcePath = oldPath,
            CustomIconPath = customIcon
        };
        var after = new DockFolderItemModel("After", Path.Combine(fixture, "ManualAfter"));
        var model = new DockModel
        {
            DesktopSyncEnabled = true,
            Items = new() { before, renamed, after }
        };
        var synchronizer = new DesktopSynchronizer(model);
        var snapshots = new List<DesktopSnapshot>();
        using var watcher = new DesktopDirectoryWatcher(snapshots.Add, root);
        // No native watcher or timer is started. Inject the already observed
        // rename, then make only this test-owned root temporarily unavailable.
        File.Move(oldPath, newPath);
        var pending = Assert.IsType<Dictionary<string, string>>(
            typeof(DesktopDirectoryWatcher).GetField("_renames", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(watcher));
        pending.Add(oldPath, newPath);
        Directory.Move(root, offline);
        try
        {
            for (int attempt = 0; attempt < unavailableScans; attempt++)
            {
                DesktopSnapshot unavailable = await ScanOnce(watcher, snapshots);
                Assert.Empty(unavailable.ScannedRoots);
                Assert.Empty(unavailable.Entries);
                Assert.False(synchronizer.Apply(unavailable.Entries, unavailable.Renames, unavailable.ScannedRoots));
                Assert.Equal(3, model.Items.Count);
                Assert.Same(renamed, model.Items[1]);
                Assert.Equal(customIcon, renamed.CustomIconPath);
            }
        }
        finally
        {
            // Retain fixtures for inspection; restore only our own moved root.
            if (Directory.Exists(offline) && !Directory.Exists(root)) Directory.Move(offline, root);
        }

        DesktopSnapshot recovered = await ScanOnce(watcher, snapshots);
        Assert.Contains(root, recovered.ScannedRoots);
        Assert.True(synchronizer.Apply(recovered.Entries, recovered.Renames, recovered.ScannedRoots));
        Assert.Equal(3, model.Items.Count);
        Assert.Same(before, model.Items[0]);
        Assert.Same(renamed, model.Items[1]);
        Assert.Same(after, model.Items[2]);
        Assert.Equal(newPath, renamed.Path);
        Assert.Equal(newPath, renamed.DesktopSourcePath);
        Assert.Equal("new.txt", renamed.Label);
        Assert.Equal(customIcon, renamed.CustomIconPath);
        Assert.Equal("Preserve this test document.", File.ReadAllText(newPath));
        Assert.Equal("Custom icon metadata fixture.", File.ReadAllText(customIcon));
    }

    [AvaloniaFact]
    public void FailedRenameSaveRetriesWithoutLosingIconOrManualOrder()
    {
        string root=Path.Combine(Path.GetTempPath(),"CedroV2Tests",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        string old=Path.Combine(root,"old.txt"), updated=Path.Combine(root,"new.txt");
        File.WriteAllText(old,"Owned fixture");File.Move(old,updated);
        var repository=new JsonDockRepository(Path.Combine(root,"config.json"));
        repository.SaveChecked(new DockModel{DesktopSyncEnabled=true,Items=new(){
            new DockSettingsItemModel(),new DockFolderItemModel("old.txt",old){DesktopSourcePath=old,CustomIconPath=Path.Combine(root,"custom.png")},
            new DockProgramItemModel("Tail",@"D:\private\app.exe")}});
        var dock=new DockService(repository);
        var services=new AppServices(dock,new DockAppearanceService(dock),new DockPositioningService(dock),
            new DockItemActionService(new NoLaunch(),new NoLaunch(),new NoLaunch()),new WindowPreviewService(new NoWindows()),new NoIcons(),new LocalizationService(dock));
        var vm=new MainWindowViewModel(services);
        // Reserve a private watcher without starting it; successful refresh must not scan the user's desktop.
        var watcher=new DesktopDirectoryWatcher(_=>{},root);
        typeof(MainWindowViewModel).GetField("_desktopWatcher",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(vm,watcher);
        var item=Assert.IsType<DockFolderItemModel>(dock.GetItems()[1]);var order=dock.GetItems().ToArray();
        var apply=typeof(MainWindowViewModel).GetMethod("ApplyDesktopSnapshot",BindingFlags.Instance|BindingFlags.NonPublic)!;
        var entries=new[]{new DesktopEntry(updated,"new.txt")};
        try
        {
            using(var locked=new FileStream(Path.Combine(root,"config.json"),FileMode.Open,FileAccess.Read,FileShare.None))
                apply.Invoke(vm,new object[]{new DesktopSnapshot(entries,new Dictionary<string,string>{{old,updated}},new[]{root})});
            Assert.Equal(old,item.Path);Assert.Equal(order,dock.GetItems());
            apply.Invoke(vm,new object[]{new DesktopSnapshot(entries,new Dictionary<string,string>(),new[]{root})});
            Assert.Equal(order,dock.GetItems());Assert.Same(item,dock.GetItems()[1]);
            Assert.Equal(updated,item.Path);var launchpadItem=Assert.Single(dock.GetDock().Launchpad!.Entries);Assert.Equal(updated,launchpadItem.Path);Assert.Equal(Path.Combine(root,"custom.png"),launchpadItem.CustomIconPath);
            Assert.Equal(updated,Assert.Single(repository.Load().Launchpad!.Entries).Path);
            Assert.Equal("Owned fixture",File.ReadAllText(updated));
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact]
    public void ContentOnlySaveRefreshesLaunchpadWithoutRewritingConfigOrChangingOrder()
    {
        string root=Path.Combine(Path.GetTempPath(),"CedroSaveTests",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        string path=Path.Combine(root,"document.txt"),config=Path.Combine(root,"config.json");File.WriteAllText(path,"before");
        var repo=new JsonDockRepository(config);repo.SaveChecked(new DockModel{DesktopSyncEnabled=true,Items=new(){new DockSettingsItemModel()},Launchpad=new(){Migrated=true,Entries=new(){new("document.txt",path){DesktopSourcePath=path,EntryId="stable"}}}});
        var dock=new DockService(repo);var services=new AppServices(dock,new DockAppearanceService(dock),new DockPositioningService(dock),new DockItemActionService(new NoLaunch(),new NoLaunch(),new NoLaunch()),new WindowPreviewService(new NoWindows()),new NoIcons(),new LocalizationService(dock));
        var vm=new MainWindowViewModel(services);int refreshes=0;vm.LaunchpadChangedAction=()=>refreshes++;
        var entry=Assert.Single(dock.GetDock().Launchpad!.Entries);var json=File.ReadAllBytes(config);File.WriteAllText(path,"saved new text");
        try{typeof(MainWindowViewModel).GetMethod("ApplyDesktopSnapshot",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(vm,new object[]{new DesktopSnapshot(new[]{new DesktopEntry(path,"document.txt")},new Dictionary<string,string>(),new[]{root}){ChangedPaths=new[]{path}}});
            Assert.Equal(1,refreshes);Assert.Same(entry,Assert.Single(dock.GetDock().Launchpad!.Entries));Assert.Equal(json,File.ReadAllBytes(config));Assert.Equal("saved new text",File.ReadAllText(entry.Path));}
        finally{vm.Shutdown();}
    }
    private sealed class NoLaunch:IProgramLauncher,IFolderLauncher,IWindowsModuleLauncher
    { public bool Launch(string path,string label)=>false;void IFolderLauncher.Launch(string path,string label){}void IWindowsModuleLauncher.Launch(string path,string label){} }
    private sealed class NoIcons:IIconGateway
    { public string? ResolveProgramIcon(string path)=>null;public string? ResolveFolderIcon(string path)=>null;public void CacheProgramIcon(string path){}public void CacheFolderIcon(string path){} }
    private sealed class NoWindows:IWindowQueryGateway
    {public List<WindowInfo> FindOpenWindows(string? path)=>new();public List<RunningWindowInfo> FindTaskbarWindows()=>new();public void Activate(WindowInfo window){}public void Close(WindowInfo window){}}
    private static async Task<DesktopSnapshot> ScanOnce(DesktopDirectoryWatcher watcher, List<DesktopSnapshot> snapshots)
    {
        int previousCount = snapshots.Count;
        var scan = typeof(DesktopDirectoryWatcher).GetMethod("ScanAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        await Assert.IsAssignableFrom<Task>(scan.Invoke(watcher, null));
        Assert.Equal(previousCount + 1, snapshots.Count);
        return snapshots[^1];
    }
}
