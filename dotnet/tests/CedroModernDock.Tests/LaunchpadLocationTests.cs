using System.Runtime.InteropServices;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Adapters;

namespace CedroModernDock.Tests;

public class LaunchpadLocationTests
{
    [Fact]
    public void LocalFileAndFolderAreSelectedWithoutLaunchingThem()
    {
        var directory=Path.Combine(Path.GetTempPath(),"cedro-location-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var file=Path.Combine(directory,"中文 file.txt");File.WriteAllText(file,"");
            Assert.Equal(file,WindowsShellActions.ResolveLocationPath(new("file",file)));
            Assert.Equal(directory,WindowsShellActions.ResolveLocationPath(new("folder",directory)));
            Assert.Null(WindowsShellActions.ResolveLocationPath(new("missing",Path.Combine(directory,"missing.exe"))));
        }
        finally{Directory.Delete(directory,true);}
    }
    [Fact]
    public void ShortcutUsesItsCurrentTargetAndFallsBackToShortcutWhenTargetIsMissing()
    {
        var directory=Path.Combine(Path.GetTempPath(),"cedro-location-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);object? shell=null,shortcut=null;
        try
        {
            var target=Path.Combine(directory,"中文 app.exe");File.WriteAllText(target,"");
            var link=Path.Combine(directory,"app.lnk");
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
            shortcut=((dynamic)shell!).CreateShortcut(link);((dynamic)shortcut).TargetPath=target;((dynamic)shortcut).Save();
            var entry=new DockFolderItemModel("app",link){ApplicationPath=Path.Combine(directory,"stale.exe")};
            Assert.Equal(target,WindowsShellActions.ResolveLocationPath(entry));
            File.Delete(target);
            Assert.Equal(link,WindowsShellActions.ResolveLocationPath(entry));
        }
        finally
        {
            if(shortcut!=null&&Marshal.IsComObject(shortcut))Marshal.ReleaseComObject(shortcut);
            if(shell!=null&&Marshal.IsComObject(shell))Marshal.ReleaseComObject(shell);
            Directory.Delete(directory,true);
        }
    }
    [Theory]
    [InlineData("https://example.com")]
    [InlineData("shell:AppsFolder\\Example!App")]
    [InlineData("cedro://settings")]
    public void VirtualEntriesDoNotLocateTheAssociatedBrowserOrHost(string path)
    {
        Assert.Null(WindowsShellActions.ResolveLocationPath(new("virtual",path){ApplicationPath=Environment.ProcessPath}));
    }
}
