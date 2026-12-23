using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
namespace CedroModernDock.Tests;
public class DockPinningTests
{
    [Fact] public void PinIsUniqueAndKeepsExistingOrder()
    {
        var repo=new Repo();var service=new DockService(repo);var pinning=new DockPinningService(service);
        Assert.True(pinning.PinProgram(@"D:\app.exe","App"));Assert.False(pinning.PinProgram(@"d:\APP.exe","Duplicate"));
        Assert.IsType<DockSettingsItemModel>(service.GetItems()[0]);Assert.Equal(2,service.GetItems().Count);
    }
    [Fact] public void FailedPinRestoresList()
    {
        var repo=new Repo{Fail=true};var service=new DockService(repo);
        Assert.Throws<IOException>(()=>new DockPinningService(service).PinProgram(@"D:\app.exe","App"));
        Assert.Single(service.GetItems());
    }
    [Fact] public void UnpinPreservesFileAndFailedSaveRestoresSlot()
    {
        var repo=new Repo();var folder=new DockFolderItemModel("Folder",@"D:\private");
        repo.Model.Items.Add(folder);repo.Fail=true;var service=new DockService(repo);
        Assert.Throws<IOException>(()=>new DockPinningService(service).Unpin(folder));Assert.Same(folder,service.GetItems()[1]);
        repo.Fail=false;Assert.True(new DockPinningService(service).Unpin(folder));Assert.Single(service.GetItems());
    }
    [Fact] public void SettingsAndSystemButtonsCannotBeUnpinned()
    {
        var service=new DockService(new Repo());Assert.False(new DockPinningService(service).Unpin(service.GetItems()[0]));
    }
    [Fact] public void WindowsModulesCanBeUnpinnedAndSaveFailuresRestoreOrder()
    {
        var repo=new Repo(); var module=new DockWindowsModuleItemModel("This PC","mypc"); repo.Model.Items.Add(module);
        var pinning=new DockPinningService(new(repo)); repo.Fail=true;
        Assert.Throws<IOException>(()=>pinning.Unpin(module)); Assert.Same(module,repo.Model.Items[1]);
        repo.Fail=false; Assert.True(pinning.Unpin(module)); Assert.IsType<DockSettingsItemModel>(Assert.Single(repo.Model.Items));
    }
    [Theory]
    [InlineData(@"D:\Desktop\App.lnk",@"D:\App.exe")]
    [InlineData(@"D:\Desktop\report.docx",null)]
    [InlineData(@"D:\Desktop\Folder",null)]
    [InlineData("https://example.com/page",null)]
    public void LaunchpadPinCopiesEntryWithoutDesktopOwnershipAndPersistsWithoutDuplicates(string path,string? executable)
    {
        var repo=new Repo(); var service=new DockService(repo);
        var entry=new DockFolderItemModel("Entry",path){ApplicationPath=executable,DesktopSourcePath=path,CustomIconPath=@"D:\icon.png",EntryId="source"};
        repo.Model.Launchpad=new(){Migrated=true,Entries=new(){entry}};
        var method=typeof(DockPinningService).GetMethod("PinLaunchpadEntry"); Assert.NotNull(method);
        var pinning=new DockPinningService(service);
        Assert.True((bool)method.Invoke(pinning,new object[]{entry,0})!);
        var pinned=Assert.IsType<DockFolderItemModel>(repo.Model.Items[0]);
        Assert.NotSame(entry,pinned); Assert.Null(pinned.DesktopSourcePath); Assert.Null(pinned.EntryId);
        Assert.Equal(path,pinned.Path); Assert.Equal(executable,pinned.ApplicationPath); Assert.Equal(entry.CustomIconPath,pinned.CustomIconPath);
        Assert.False((bool)method.Invoke(pinning,new object[]{entry,0})!);
        Assert.Same(entry,Assert.Single(repo.Model.Launchpad.Entries));
        Assert.Equal(2,repo.Model.Items.Count);
    }
    [Fact]
    public void FailedLaunchpadPinRestoresDockAndLeavesSourceUntouched()
    {
        var repo=new Repo{Fail=true}; var entry=new DockFolderItemModel("Entry",@"D:\file.txt");
        var method=typeof(DockPinningService).GetMethod("PinLaunchpadEntry"); Assert.NotNull(method);
        Assert.Throws<System.Reflection.TargetInvocationException>(()=>method.Invoke(new DockPinningService(new(repo)),new object[]{entry,0}));
        Assert.IsType<DockSettingsItemModel>(Assert.Single(repo.Model.Items)); Assert.Equal(@"D:\file.txt",entry.Path);
    }
    private sealed class Repo:IDockRepository
    {
        public DockModel Model=new(){Items=new(){new DockSettingsItemModel()}};public bool Fail;
        public DockModel Load()=>Model;public void Save(DockModel model){if(Fail)throw new IOException("Test write failure");}
    }
}
