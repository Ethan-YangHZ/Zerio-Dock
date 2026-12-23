using CedroModernDock.Core.Application;
using ApplicationIdentity = CedroModernDock.Core.Application.ApplicationIdentity;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
namespace CedroModernDock.Tests;
public class LaunchpadWindowsModuleTests
{
    [Fact]
    public void AddAllModulesKeepsExistingEntriesAndDockPinsAndDoesNotDuplicate()
    {
        var repo=new Repo();var dock=new DockService(repo);var service=new LaunchpadService(dock);service.Add("Existing","https://example.com");var first=service.Model.Entries[0];
        Assert.Equal((5,0),service.AddWindowsModules());Assert.Same(first,service.Model.Entries[0]);Assert.Single(dock.GetItems());Assert.Equal(6,service.Model.Entries.Count);
        Assert.Equal((0,5),service.AddWindowsModules());Assert.All(service.Model.Entries,entry=>Assert.False(string.IsNullOrWhiteSpace(entry.EntryId)));
        service.Model.Entries.RemoveAt(1);Assert.Equal((1,4),service.AddWindowsModules());
    }
    [Theory]
    [InlineData("start")][InlineData("mypc")][InlineData("trash")][InlineData("ctrlpnl")][InlineData("pconfig")]
    public void ModuleEntryUsesNativeLaunchRouteAndCanBePinnedWithoutDuplicates(string id)
    {
        var repo=new Repo();var dock=new DockService(repo);var service=new LaunchpadService(dock);service.AddWindowsModules(new[]{id});var entry=Assert.Single(service.Model.Entries);
        Assert.Equal(id,WindowsModuleCatalog.FromEntryPath(entry.Path));Assert.Null(entry.DesktopSourcePath);
        var recorder=new Recorder();Assert.True(new DockItemActionService(recorder,recorder,recorder).Execute(entry,()=>throw new Exception()));
        Assert.Equal(new[]{id},recorder.Modules);Assert.Equal(0,recorder.OtherCalls);
        var pins=new DockPinningService(dock);Assert.True(pins.PinLaunchpadEntry(entry,0));Assert.False(pins.PinLaunchpadEntry(entry,0));
        Assert.Equal(id,Assert.IsType<DockWindowsModuleItemModel>(dock.GetItems()[0]).Module);Assert.Equal(WindowsModuleIdentity.ForModule(id),ApplicationIdentity.Executable(entry));
    }
    [Fact]
    public void FailedModuleSaveRestoresLaunchpadList()
    {
        var repo=new Repo();var service=new LaunchpadService(new DockService(repo));service.Add("Keep","https://example.com");var before=service.Model.Entries.ToArray();repo.Fail=true;
        Assert.Throws<IOException>(()=>service.AddWindowsModules());Assert.Equal(before,service.Model.Entries);
    }
    [Fact]
    public void UnknownModuleDoesNotPartiallyAddOrTurnIntoAnExecutableCommand()
    {
        var service=new LaunchpadService(new DockService(new Repo()));Assert.Throws<ArgumentException>(()=>service.AddWindowsModules(new[]{"start","unknown"}));Assert.Empty(service.Model.Entries);
        Assert.Null(WindowsModuleCatalog.FromEntryPath("cedro://windows-module/unknown"));
    }
    private sealed class Repo:IDockRepository
    {
        public DockModel Model=new(){Items=new(){new DockSettingsItemModel()},Launchpad=new(){Migrated=true}};public bool Fail;
        public DockModel Load()=>Model;public void Save(DockModel model){if(Fail)throw new IOException("Owned fixture save failure");}
    }
    private sealed class Recorder:IProgramLauncher,IFolderLauncher,IWindowsModuleLauncher
    {
        public List<string> Modules=new();public int OtherCalls;
        bool IProgramLauncher.Launch(string path,string label){OtherCalls++;return true;}void IFolderLauncher.Launch(string path,string label)=>OtherCalls++;
        void IWindowsModuleLauncher.Launch(string module,string label)=>Modules.Add(module);
    }
}
