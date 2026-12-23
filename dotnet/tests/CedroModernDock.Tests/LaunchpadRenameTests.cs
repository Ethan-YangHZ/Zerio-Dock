using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Adapters;

namespace CedroModernDock.Tests;

public class LaunchpadRenameTests
{
    [Theory]
    [InlineData("notes.txt", "新笔记", "新笔记.txt", "新笔记.txt")]
    [InlineData("program.lnk", "新程序", "新程序.lnk", "新程序")]
    [InlineData("website.url", "新网站", "新网站.url", "新网站")]
    [InlineData("notes.txt", "new.txt", "new.txt", "new.txt")]
    public void RenameMovesOnlyDesktopSourceAndPreservesIdentityOrderAndPinnedReference(string original,string name,string fileName,string label)
    {
        var f=new Fixture();var item=f.Add(original);string old=item.Path;string id=item.EntryId!;
        string target=Path.Combine(f.Root,"target.exe");File.WriteAllText(target,"target");item.ApplicationPath=target;item.CustomIconPath="custom.png";
        var pinned=new DockFolderItemModel(item.Label,old){DesktopSourcePath=old,ApplicationPath=target};f.Repository.Model.Items.Add(pinned);
        Assert.True(f.Renamer.Rename(item,name));string path=Path.Combine(f.Desktop,fileName);
        Assert.False(File.Exists(old));Assert.Equal("fixture",File.ReadAllText(path));Assert.Equal("target",File.ReadAllText(target));
        Assert.Equal(path,item.Path);Assert.Equal(path,item.DesktopSourcePath);Assert.Equal(label,item.Label);Assert.Equal(id,item.EntryId);Assert.Equal("custom.png",item.CustomIconPath);
        Assert.Same(item,f.Launchpad.Model.Entries[0]);Assert.Equal(path,pinned.Path);Assert.Equal(label,pinned.Label);Assert.Equal(target,pinned.ApplicationPath);
        f.Launchpad.ApplyDesktop(new[]{new DesktopEntry(path,label,target)},new Dictionary<string,string>{{old,path}},new[]{f.Desktop});
        Assert.Same(item,Assert.Single(f.Launchpad.Model.Entries));
    }
    [Fact]
    public void FolderRenamePreservesChildren()
    {
        var f=new Fixture();string source=Path.Combine(f.Desktop,"folder");Directory.CreateDirectory(source);File.WriteAllText(Path.Combine(source,"child.txt"),"child");
        var item=new DockFolderItemModel("folder",source){DesktopSourcePath=source};f.Launchpad.Model.Entries.Add(item);
        f.Renamer.Rename(item,"renamed");Assert.Equal("child",File.ReadAllText(Path.Combine(item.Path,"child.txt")));Assert.False(Directory.Exists(source));
    }
    [Theory]
    [InlineData("")][InlineData("../escape")][InlineData("bad:name")][InlineData("CON")][InlineData("NUL.txt")][InlineData("trailing.")]
    public void InvalidNamesNeverMoveTheFile(string name)
    {
        var f=new Fixture();var item=f.Add("stay.txt");string path=item.Path;
        Assert.ThrowsAny<ArgumentException>(()=>f.Renamer.Rename(item,name));Assert.True(File.Exists(path));Assert.Equal(path,item.Path);
    }
    [Fact]
    public void CollisionDoesNotOverwriteEitherFile()
    {
        var f=new Fixture();var item=f.Add("stay.txt");string other=Path.Combine(f.Desktop,"taken.txt");File.WriteAllText(other,"other");
        Assert.ThrowsAny<IOException>(()=>f.Renamer.Rename(item,"taken"));Assert.Equal("fixture",File.ReadAllText(item.Path));Assert.Equal("other",File.ReadAllText(other));
    }
    [Fact]
    public void FailedSaveRestoresFileAndAllReferences()
    {
        var f=new Fixture();var item=f.Add("stay.txt");string old=item.Path;
        var pin=new DockFolderItemModel("stay.txt",old){DesktopSourcePath=old};f.Repository.Model.Items.Add(pin);f.Repository.Fail=true;
        Assert.Throws<IOException>(()=>f.Renamer.Rename(item,"new"));Assert.True(File.Exists(old));Assert.False(File.Exists(Path.Combine(f.Desktop,"new.txt")));Assert.Equal(old,item.Path);Assert.Equal(old,pin.Path);Assert.Equal("stay.txt",pin.Label);
    }
    [Fact]
    public void NonDesktopEntriesRenameOnlyTheirDisplayLabel()
    {
        var f=new Fixture();string outside=Path.Combine(f.Root,"outside.txt");File.WriteAllText(outside,"keep");
        foreach(string path in new[]{outside,"https://example.com"}){var item=new DockFolderItemModel("Before",path);f.Launchpad.Model.Entries.Add(item);f.Renamer.Rename(item,"After");Assert.Equal("After",item.Label);Assert.Equal(path,item.Path);}
        Assert.True(File.Exists(outside));
    }
    [Fact]
    public void SettingsEntryCannotBeRenamed()
    {
        var f=new Fixture();var item=new DockFolderItemModel("设置",LaunchpadService.SettingsPath);f.Launchpad.Model.Entries.Add(item);
        Assert.Throws<InvalidOperationException>(()=>f.Renamer.Rename(item,"Other"));Assert.Equal("设置",item.Label);
    }
    [Fact]
    public void ExternalDesktopRenameUpdatesPinnedPathsWithoutReorderingOrDuplicating()
    {
        var f=new Fixture();var item=f.Add("old.txt");string old=item.Path,next=Path.Combine(f.Desktop,"new.txt");var pin=new DockFolderItemModel(item.Label,old){DesktopSourcePath=old};f.Repository.Model.Items.Add(pin);
        File.Move(old,next);f.Launchpad.ApplyDesktop(new[]{new DesktopEntry(next,"new.txt")},new Dictionary<string,string>{{old,next}},new[]{f.Desktop});
        Assert.Same(item,Assert.Single(f.Launchpad.Model.Entries));Assert.Equal(next,pin.Path);Assert.Equal("new.txt",pin.Label);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaseOnlyRenameWorksForFilesAndFolders(bool directory)
    {
        var f=new Fixture();string old=Path.Combine(f.Desktop,directory?"folder":"file.txt");if(directory)Directory.CreateDirectory(old);else File.WriteAllText(old,"fixture");
        var item=new DockFolderItemModel(Path.GetFileName(old),old){DesktopSourcePath=old};f.Launchpad.Model.Entries.Add(item);
        f.Renamer.Rename(item,directory?"FOLDER":"FILE");Assert.Equal(directory?"FOLDER":"FILE.txt",Path.GetFileName(item.Path));
        Assert.Contains(Path.GetFileName(item.Path),Directory.GetFileSystemEntries(f.Desktop).Select(Path.GetFileName));
    }
    [Fact]
    public void ExternalRenameKeepsExcludedDesktopEntryExcluded()
    {
        var f=new Fixture();string old=Path.Combine(f.Desktop,"excluded.txt"),next=Path.Combine(f.Desktop,"renamed.txt");
        f.Launchpad.Model.ExcludedPaths.Add(old);
        f.Launchpad.ApplyDesktop(new[]{new DesktopEntry(next,"renamed.txt")},new Dictionary<string,string>{{old,next}},new[]{f.Desktop});
        Assert.Empty(f.Launchpad.Model.Entries);Assert.Equal(next,Assert.Single(f.Launchpad.Model.ExcludedPaths));
    }
    [Fact]
    public async Task WatcherRoundTripKeepsRenamedEntryAndPinInSync()
    {
        var f=new Fixture();var item=f.Add("before.txt");string id=item.EntryId!;
        var pin=new DockFolderItemModel(item.Label,item.Path){DesktopSourcePath=item.Path};f.Repository.Model.Items.Add(pin);
        var snapshots=System.Threading.Channels.Channel.CreateUnbounded<DesktopSnapshot>();
        using var watcher=new DesktopDirectoryWatcher(s=>snapshots.Writer.TryWrite(s),f.Desktop);watcher.Start();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        async Task<DesktopSnapshot> WaitFor(string path)
        {
            while(true){var snapshot=await snapshots.Reader.ReadAsync(timeout.Token);if(snapshot.Entries.Any(e=>e.Path==path))return snapshot;}
        }
        await WaitFor(item.Path);f.Renamer.Rename(item,"from-launchpad");
        var first=await WaitFor(item.Path);f.Launchpad.ApplyDesktop(first.Entries,first.Renames,first.ScannedRoots);
        string old=item.Path,next=Path.Combine(f.Desktop,"from-desktop.txt");File.Move(old,next);
        var second=await WaitFor(next);f.Launchpad.ApplyDesktop(second.Entries,second.Renames,second.ScannedRoots);
        Assert.Same(item,Assert.Single(f.Launchpad.Model.Entries));Assert.Equal(id,item.EntryId);Assert.Equal(next,item.Path);Assert.Equal(next,pin.Path);Assert.Equal("from-desktop.txt",pin.Label);
        File.WriteAllText(next,"saved after rename");var saved=await WaitFor(next);
        Assert.Contains(next,saved.ChangedPaths);Assert.Equal("saved after rename",File.ReadAllText(item.Path));
    }
    private sealed class Fixture
    {
        public string Root {get;}=Path.Combine(Path.GetTempPath(),"LaunchpadRenameTests",Guid.NewGuid().ToString("N"));
        public string Desktop=>Path.Combine(Root,"Desktop");public Repo Repository {get;}=new();public LaunchpadService Launchpad {get;}public DesktopEntryRenameService Renamer {get;}
        public Fixture(){Directory.CreateDirectory(Desktop);Launchpad=new(new DockService(Repository));Renamer=new(Launchpad,new[]{Desktop});}
        public DockFolderItemModel Add(string name){string path=Path.Combine(Desktop,name);File.WriteAllText(path,"fixture");var item=new DockFolderItemModel(name,path){DesktopSourcePath=path,EntryId=Guid.NewGuid().ToString("N")};Launchpad.Model.Entries.Add(item);return item;}
    }
    private sealed class Repo:IDockRepository
    {
        public DockModel Model=new(){DesktopSyncEnabled=true,Launchpad=new(){Migrated=true}};public bool Fail;
        public DockModel Load()=>Model;public void Save(DockModel model){if(Fail)throw new IOException("Owned fixture save failure");}
    }
}
