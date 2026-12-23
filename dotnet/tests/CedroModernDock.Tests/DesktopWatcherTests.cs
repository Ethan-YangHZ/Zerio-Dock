using System.Collections.Concurrent;
using CedroModernDock.Infrastructure.Windows.Adapters;
namespace CedroModernDock.Tests;
public class DesktopWatcherTests
{
    [Fact]
    public async Task RealWatcherMergesBatchCreatesAndTracksRenameAcrossTwoDesktopRoots()
    {
        string root = Path.Combine(Path.GetTempPath(),"CedroV2Tests",Guid.NewGuid().ToString("N"));
        var user = Directory.CreateDirectory(Path.Combine(root,"User")).FullName;
        var shared = Directory.CreateDirectory(Path.Combine(root,"Public")).FullName;
        var snapshots = new ConcurrentQueue<DesktopSnapshot>();
        using var watcher = new DesktopDirectoryWatcher(snapshots.Enqueue,user,shared);
        watcher.Start();
        for(int n=0;n<5;n++) File.WriteAllText(Path.Combine(user,$"note{n}.txt"),"read only desktop sync");
        Directory.CreateDirectory(Path.Combine(shared,"Study"));
        await WaitUntil(() => snapshots.Any(s => s.Entries.Count == 6));
        var latest = snapshots.Last(s => s.Entries.Count == 6);
        Assert.Equal(2,latest.ScannedRoots.Count);
        string old = Path.Combine(user,"note0.txt"), renamed = Path.Combine(user,"renamed.txt");
        File.Move(old,renamed);
        await WaitUntil(() => snapshots.Any(s => s.Renames.TryGetValue(old,out var path) && path == renamed && s.Entries.Any(e => e.Path == renamed)));
        Assert.Equal("read only desktop sync", File.ReadAllText(renamed));
    }
    [Fact]
    public void RealShortcutResolutionReadsTargetWithoutAlteringShortcut()
    {
        string root=Path.Combine(Path.GetTempPath(),"CedroV2Tests",Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        string shortcutPath=Path.Combine(root,"App.lnk");
        var shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        var shortcut=((dynamic)shell).CreateShortcut(shortcutPath);
        string target=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"notepad.exe");
        shortcut.TargetPath=target; shortcut.Arguments="/A"; shortcut.Save();
        System.Runtime.InteropServices.Marshal.ReleaseComObject(shortcut); System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
        var before=File.ReadAllBytes(shortcutPath);
        Assert.Equal(target,DesktopDirectoryWatcher.ResolveShortcutExecutable(shortcutPath),ignoreCase:true);
        Assert.Equal(before,File.ReadAllBytes(shortcutPath));
    }
    [Fact] public async Task SavingExistingFilePublishesContentChangeWithTheSamePath()
    {
        var property=typeof(DesktopSnapshot).GetProperty("ChangedPaths");Assert.NotNull(property);
        string root=Path.Combine(Path.GetTempPath(),"CedroV2Tests",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);var path=Path.Combine(root,"same.txt");File.WriteAllText(path,"before");
        var snapshots=new ConcurrentQueue<DesktopSnapshot>();using var watcher=new DesktopDirectoryWatcher(snapshots.Enqueue,root);watcher.Start();await WaitUntil(()=>snapshots.Any(s=>s.Entries.Any(e=>e.Path==path)));
        while(snapshots.TryDequeue(out _)){}File.WriteAllText(path,"saved contents");
        await WaitUntil(()=>snapshots.Any(s=>((IReadOnlyList<string>?)property.GetValue(s))?.Contains(path)==true));Assert.Equal("saved contents",File.ReadAllText(path));
    }
    private static async Task WaitUntil(Func<bool> condition)
    { var until=DateTime.UtcNow.AddSeconds(8); while(!condition() && DateTime.UtcNow<until) await Task.Delay(50); Assert.True(condition(),"Watcher event did not reach the expected real filesystem snapshot."); }
}
