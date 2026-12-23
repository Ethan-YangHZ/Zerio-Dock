using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Adapters;

namespace CedroModernDock.Tests;

// No test invokes the Windows recycle bin: each fixture moves only its own files.
public class DesktopEntryDeletionTests
{
    [Fact]
    public void ExistingRemoveOnlyHidesEntryAndLeavesDesktopFileUntouched()
    {
        var f = new Fixture();
        var item = f.AddDesktopFile("keep.txt");
        f.Launchpad.Remove(item);
        Assert.True(File.Exists(item.Path));
        Assert.DoesNotContain(item, f.Launchpad.Model.Entries);
        Assert.Contains(item.Path, f.Launchpad.Model.ExcludedPaths);
        f.Sync(item.Path);
        Assert.Empty(f.Launchpad.Model.Entries);
    }

    [Fact]
    public void ResolvesOnlyTheLiteralDesktopShortcutAndNeverItsApplicationTarget()
    {
        var f = new Fixture();
        var item = f.AddDesktopFile("application.lnk");
        string executable = f.Write(Path.Combine(f.Root, "application.exe"));
        item.ApplicationPath = executable;
        Assert.Equal(item.Path, f.Deletion.ResolvePath(item));
        Assert.True(File.Exists(executable));
        Assert.Null(f.Deletion.ResolvePath(new("Target", executable) { DesktopSourcePath = item.Path }));
    }

    [Fact]
    public async Task RecyclingShortcutLeavesItsTargetAndOtherDesktopFilesUntouched()
    {
        var f = new Fixture();
        var item = f.AddDesktopFile("application.lnk");
        string target = f.Write(Path.Combine(f.Root, "application.exe"));
        string neighbor = f.Write(Path.Combine(f.Desktop, "neighbor.txt"));
        item.ApplicationPath = target;
        await f.Deletion.DeleteAsync(f.Deletion.ResolvePath(item)!);
        f.Launchpad.RemoveDeletedDesktopPath(item.Path);
        Assert.False(File.Exists(item.Path));
        Assert.Equal("fixture", File.ReadAllText(f.Recycled(item.Path)));
        Assert.True(File.Exists(target));
        Assert.True(File.Exists(neighbor));
        Assert.Equal((item.Path, false), Assert.Single(f.RecycleCalls));
        Assert.Empty(f.Launchpad.Model.Entries);
        Assert.Empty(f.Launchpad.Model.ExcludedPaths);
    }

    [Fact]
    public async Task RecyclingDirectoryMovesOnlyTheDirectoryAndItsContents()
    {
        var f = new Fixture();
        string folder = Path.Combine(f.Desktop, "folder");
        Directory.CreateDirectory(folder);
        f.Write(Path.Combine(folder, "child.txt"));
        var item = new DockFolderItemModel("folder", folder) { DesktopSourcePath = folder };
        Assert.Equal(folder, f.Deletion.ResolvePath(item));
        await f.Deletion.DeleteAsync(folder);
        Assert.False(Directory.Exists(folder));
        Assert.Equal("fixture", File.ReadAllText(Path.Combine(f.Recycled(folder), "child.txt")));
        Assert.Equal((folder, true), Assert.Single(f.RecycleCalls));
    }

    [Fact]
    public void OnlyDirectChildrenOfConfiguredDesktopRootsAreEligible()
    {
        var f = new Fixture();
        string outside = f.Write(Path.Combine(f.Root, "outside.txt"));
        string nested = f.Write(Path.Combine(f.Desktop, "nested", "child.txt"));
        string prefixTrap = f.Write(Path.Combine(f.Desktop + "Other", "file.txt"));
        foreach (string path in new[] { outside, nested, prefixTrap, f.Desktop, "relative.txt", "https://example.com/file.txt", "cedro://settings" })
            Assert.Null(f.Deletion.ResolvePath(new("Unsafe", path)));
        var manual = f.AddDesktopFile("manual.txt");
        manual.DesktopSourcePath = null;
        Assert.Equal(manual.Path, f.Deletion.ResolvePath(manual));
        var publicDesktop = Path.Combine(f.Root, "PublicDesktop");
        string shared = f.Write(Path.Combine(publicDesktop, "shared.txt"));
        var deletion = new DesktopEntryDeletionService(new[] { f.Desktop, publicDesktop }, f.Recycle);
        Assert.Equal(shared, deletion.ResolvePath(new("Shared", shared)));
    }

    [Theory]
    [InlineData(FileAttributes.Hidden)]
    [InlineData(FileAttributes.System)]
    public void HiddenAndSystemDesktopEntriesCannotBeDeleted(FileAttributes attribute)
    {
        var f = new Fixture();
        var item = f.AddDesktopFile("protected.txt");
        File.SetAttributes(item.Path, attribute);
        Assert.Null(f.Deletion.ResolvePath(item));
    }

    [Fact]
    public async Task DeleteRevalidatesRangeAndExistenceBeforeCallingRecycler()
    {
        var f = new Fixture();
        string outside = f.Write(Path.Combine(f.Root, "outside.txt"));
        await Assert.ThrowsAnyAsync<Exception>(() => f.Deletion.DeleteAsync(outside));
        Assert.True(File.Exists(outside));
        var missing = f.AddDesktopFile("removed-externally.txt");
        Assert.Equal(missing.Path, f.Deletion.ResolvePath(missing));
        File.Move(missing.Path, Path.Combine(f.Root, "externally-moved.txt"));
        Assert.Null(f.Deletion.ResolvePath(missing));
        await Assert.ThrowsAnyAsync<Exception>(() => f.Deletion.DeleteAsync(missing.Path));
        Assert.Empty(f.RecycleCalls);
        Assert.Contains(missing, f.Launchpad.Model.Entries);
    }

    [Fact]
    public async Task DeleteRechecksNewlyHiddenFileAfterMenuWasOpened()
    {
        var f = new Fixture();
        var item = f.AddDesktopFile("changed.txt");
        string resolved = f.Deletion.ResolvePath(item)!;
        File.SetAttributes(resolved, FileAttributes.Hidden);
        await Assert.ThrowsAnyAsync<Exception>(() => f.Deletion.DeleteAsync(resolved));
        Assert.Empty(f.RecycleCalls);
        Assert.True(File.Exists(resolved));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedOrCancelledRecycleDoesNotRemoveOrExcludeLaunchpadEntry(bool cancelled)
    {
        var f = new Fixture();
        var item = f.AddDesktopFile("stay.txt");
        var service = new DesktopEntryDeletionService(new[] { f.Desktop }, (_, _) =>
        {
            if (cancelled) throw new OperationCanceledException("Owned fixture cancellation");
            throw new IOException("Owned fixture recycle failure");
        });
        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            await service.DeleteAsync(item.Path);
            f.Launchpad.RemoveDeletedDesktopPath(item.Path);
        });
        Assert.True(File.Exists(item.Path));
        Assert.Same(item, Assert.Single(f.Launchpad.Model.Entries));
        Assert.Empty(f.Launchpad.Model.ExcludedPaths);
    }

    [Fact]
    public async Task RestoringRecycledFileAllowsDesktopSynchronizationToAddItAgain()
    {
        var f = new Fixture();
        var item = f.AddDesktopFile("restore.txt");
        await f.Deletion.DeleteAsync(item.Path);
        f.Launchpad.RemoveDeletedDesktopPath(item.Path);
        Assert.Empty(f.Launchpad.Model.Entries);
        Assert.Empty(f.Launchpad.Model.ExcludedPaths);
        File.Move(f.Recycled(item.Path), item.Path);
        f.Sync(item.Path);
        Assert.Equal(item.Path, Assert.Single(f.Launchpad.Model.Entries).Path);
    }

    [Fact]
    public void RemovingDeletedPathMatchesSourceOrPathAndPreservesOtherEntriesAndExclusions()
    {
        var f = new Fixture();
        var first = f.AddDesktopFile("a.txt");
        var bySource = new DockFolderItemModel("Alias", Path.Combine(f.Root, "alias.txt")) { DesktopSourcePath = first.Path };
        var last = f.AddDesktopFile("b.txt");
        f.Launchpad.Model.Entries.Insert(1, bySource);
        f.Launchpad.Model.ExcludedPaths.Add("already-excluded");
        f.Launchpad.RemoveDeletedDesktopPath(first.Path.ToUpperInvariant());
        Assert.Same(last, Assert.Single(f.Launchpad.Model.Entries));
        Assert.Equal(new[] { "already-excluded" }, f.Launchpad.Model.ExcludedPaths);
        Assert.True(File.Exists(first.Path)); // Removing a model never performs physical deletion.
    }

    [Fact]
    public void SaveFailureRestoresEntryOrderIdentityAndExclusions()
    {
        var f = new Fixture();
        var first = f.AddDesktopFile("a.txt");
        var last = f.AddDesktopFile("b.txt");
        var before = f.Launchpad.Model.Entries.ToArray();
        f.Launchpad.Model.ExcludedPaths.Add("existing-exclusion");
        f.Repository.Fail = true;
        Assert.Throws<IOException>(() => f.Launchpad.RemoveDeletedDesktopPath(first.Path));
        Assert.Equal(before, f.Launchpad.Model.Entries);
        Assert.Same(first, f.Launchpad.Model.Entries[0]);
        Assert.Same(last, f.Launchpad.Model.Entries[1]);
        Assert.Equal(new[] { "existing-exclusion" }, f.Launchpad.Model.ExcludedPaths);
    }

    [Fact]
    public async Task RecyclerReturningWithoutMovingFileIsNotReportedAsSuccessfulDeletion()
    {
        var f = new Fixture();
        var item = f.AddDesktopFile("not-moved.txt");
        var deletion = new DesktopEntryDeletionService(new[] { f.Desktop }, (_, _) => { });
        await Assert.ThrowsAsync<IOException>(() => deletion.DeleteAsync(item.Path));
        Assert.True(File.Exists(item.Path));
        Assert.Same(item, Assert.Single(f.Launchpad.Model.Entries));
    }

    [Fact]
    public void DeletedSourceClearsOnlyItsOwnExistingExclusionSoItCanBeRestored()
    {
        var f = new Fixture();
        var item = f.AddDesktopFile("restore-excluded.txt");
        f.Launchpad.Model.ExcludedPaths.AddRange(new[] { item.Path, "unrelated-exclusion" });
        f.Launchpad.RemoveDeletedDesktopPath(item.Path);
        Assert.Equal(new[] { "unrelated-exclusion" }, f.Launchpad.Model.ExcludedPaths);
        f.Sync(item.Path);
        Assert.Equal(item.Path, Assert.Single(f.Launchpad.Model.Entries).Path);
    }
    private sealed class Fixture
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "DesktopEntryDeletionTests", Guid.NewGuid().ToString("N"));
        public string Desktop => Path.Combine(Root, "Desktop");
        public string RecycleRoot => Path.Combine(Root, "Recycle");
        public Repo Repository { get; } = new();
        public LaunchpadService Launchpad { get; }
        public DesktopEntryDeletionService Deletion { get; }
        public List<(string Path, bool IsDirectory)> RecycleCalls { get; } = new();
        public Fixture()
        {
            Directory.CreateDirectory(Desktop);
            Directory.CreateDirectory(RecycleRoot);
            Launchpad = new(new DockService(Repository));
            Deletion = new(new[] { Desktop }, Recycle);
        }
        public string Write(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "fixture");
            return path;
        }
        public DockFolderItemModel AddDesktopFile(string name)
        {
            string path = Write(Path.Combine(Desktop, name));
            var item = new DockFolderItemModel(name, path) { DesktopSourcePath = path, EntryId = Guid.NewGuid().ToString("N") };
            Launchpad.Model.Entries.Add(item);
            return item;
        }
        public string Recycled(string path) => Path.Combine(RecycleRoot, Path.GetFileName(path));
        public void Recycle(string path, bool directory)
        {
            RecycleCalls.Add((path, directory));
            if (directory) Directory.Move(path, Recycled(path));
            else File.Move(path, Recycled(path));
        }
        public void Sync(string path) => Launchpad.ApplyDesktop(new[] { new DesktopEntry(path, Path.GetFileName(path)) }, null, new[] { Desktop });
    }

    private sealed class Repo : IDockRepository
    {
        public DockModel Model = new() { DesktopSyncEnabled = true, Items = new() { new DockSettingsItemModel() }, Launchpad = new() { Migrated = true } };
        public bool Fail;
        public DockModel Load() => Model;
        public void Save(DockModel model)
        {
            if (Fail) throw new IOException("Owned fixture save failure");
        }
    }
}