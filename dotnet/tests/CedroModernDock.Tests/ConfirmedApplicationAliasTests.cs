using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
namespace CedroModernDock.Tests;
public class ConfirmedApplicationAliasTests
{
    private const string Package="shell-app-id:Host.Package!App", Window="shell-app-id:Independent.App";
    private sealed class Query:IWindowQueryGateway
    {
        public bool CanonicalUnavailable;
        public List<WindowInfo> FindOpenWindows(string? id)=>id==Window?new(){new((IntPtr)12002,"App")}:new();
        public List<RunningWindowInfo> FindTaskbarWindows()=>new(){new((IntPtr)12002,"App",@"D:\Host\host.exe",Window)};
        public string? FindLaunchShortcut(string id)=>id==Window?@"D:\Desktop\app.lnk":null;
        public BackgroundApplicationRestoreResult RestoreBackgroundApplication(string? id)=>id==Window?BackgroundApplicationRestoreResult.Restored:id==Package&&CanonicalUnavailable?BackgroundApplicationRestoreResult.Unavailable:BackgroundApplicationRestoreResult.NotRunning;
        public void Activate(WindowInfo window){}public void Close(WindowInfo window){}
    }
    [Fact]public async Task SharedHostAndOneIndependentWindowRemainDistinctWithoutConfirmedAlias()
    {
        var service=new WindowPreviewService(new Query());
        Assert.Equal(Package,service.ResolveExecutableIdentity(Package));
        Assert.Equal(Window,Assert.Single(service.FindTaskbarWindows()).ApplicationIdentity);
        Assert.Empty(await service.FindOpenWindowsAsync(Package));
    }
    [Fact]public async Task ConfirmedAliasAppliesToSnapshotsQueriesRestoreAndShortcuts()
    {
        var service=new WindowPreviewService(new Query());service.ConfigureApplicationAliases(new Dictionary<string,string>{{Window,Package}});
        Assert.Equal(Package,Assert.Single(service.FindTaskbarWindows()).ApplicationIdentity);
        Assert.Equal(Package,(await service.PrepareExecutableIdentitiesAsync(new[]{Window}))[Window]);
        Assert.Equal((IntPtr)12002,Assert.Single(await service.FindOpenWindowsAsync(Package)).Handle);
        Assert.Equal(BackgroundApplicationRestoreResult.Restored,await service.RestoreBackgroundApplicationAsync(Package));
        Assert.Equal(@"D:\Desktop\app.lnk",await service.FindLaunchShortcutAsync(Package));
    }
    [Fact]public async Task RestoreTriesConfirmedAliasAfterCanonicalIsUnavailable()
    {
        var service=new WindowPreviewService(new Query{CanonicalUnavailable=true});
        service.ConfigureApplicationAliases(new Dictionary<string,string>{{Window,Package}});
        Assert.Equal(BackgroundApplicationRestoreResult.Restored,await service.RestoreBackgroundApplicationAsync(Package));
    }
    [Fact]public void CyclesAndExecutablePathAliasesCannotRewriteApplicationIdentities()
    {
        var service=new WindowPreviewService(new Query());service.ConfigureApplicationAliases(new Dictionary<string,string>{{Window,Package},{Package,Window},{@"D:\Host\host.exe",Package}});
        Assert.Equal(Window,service.CanonicalApplicationIdentity(Window));Assert.Equal(Package,service.CanonicalApplicationIdentity(Package));
        Assert.Equal(@"D:\Host\host.exe",service.CanonicalApplicationIdentity(@"D:\Host\host.exe"));
    }
}
