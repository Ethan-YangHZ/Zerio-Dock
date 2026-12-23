using CedroModernDock.Infrastructure.Windows.Adapters;

namespace CedroModernDock.Tests;

public class AutoStartCommandTests
{
    [Fact]
    public void LocalDeploymentUsesItsEnvironmentLauncherInsteadOfTheBareExecutable()
    {
        var root=Path.Combine(Path.GetTempPath(),"Zerio 自启 "+Guid.NewGuid().ToString("N"));
        var exe=Path.Combine(root,"dotnet","src","CedroModernDock","bin","Release","net9.0-windows","CedroModernDock.exe");
        var launcher=Path.Combine(root,"本地部署","Start-Cedro.ps1");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(exe)!);File.WriteAllText(exe,"");
            Directory.CreateDirectory(Path.GetDirectoryName(launcher)!);File.WriteAllText(launcher,"# deployment launcher");
            string command=AutoStartHelper.BuildAutoStartCommand(exe);
            Assert.Contains("-WindowStyle Hidden",command);
            Assert.Contains("-NoProfile",command);
            Assert.Contains("-File \""+launcher+"\"",command);
            Assert.DoesNotContain("\""+exe+"\"",command);
        }
        finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }

    [Fact]
    public void StandaloneInstallationWithoutALauncherKeepsItsExecutableEntry()
    {
        string exe=Path.Combine(Path.GetTempPath(),"Zerio standalone "+Guid.NewGuid().ToString("N"),"CedroModernDock.exe");
        Assert.Equal("\""+exe+"\"",AutoStartHelper.BuildAutoStartCommand(exe));
    }

    [Fact]
    public void ADeploymentLauncherForAnotherExecutableIsNotSelected()
    {
        var root=Path.Combine(Path.GetTempPath(),"Zerio other "+Guid.NewGuid().ToString("N"));
        var exe=Path.Combine(root,"another-app","CedroModernDock.exe");
        try
        {
            Directory.CreateDirectory(Path.Combine(root,"本地部署"));
            File.WriteAllText(Path.Combine(root,"本地部署","Start-Cedro.ps1"),"# unrelated launcher");
            Assert.Equal("\""+exe+"\"",AutoStartHelper.BuildAutoStartCommand(exe));
        }
        finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}
