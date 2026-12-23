using CedroModernDock.Infrastructure.Windows.Native;
namespace CedroModernDock.Tests;
public class V5UnsignedLauncherTests
{
    [Fact]
    public void SameNameAndInstallationStructureAloneNeverCreateAnAlias()
    {
        string root=Path.Combine(Path.GetTempPath(),"cedro-unsigned-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root,"latest"));
        try
        {
            string launcher=Path.Combine(root,"same.exe"),payload=Path.Combine(root,"latest","same.exe");
            File.WriteAllText(launcher,"not a signed executable");File.WriteAllText(payload,"identical name and bytes");
            var resolver=new TrustedLauncherIdentity();
            Assert.Equal(launcher,resolver.Resolve(launcher));Assert.Equal(payload,resolver.Resolve(payload));
            File.AppendAllText(payload,"changed");
            Assert.Equal(payload,resolver.Resolve(payload));
        }
        finally{Directory.Delete(root,true);}
    }
    [Fact]
    public void NormalExecutableAndMissingPathRetainTheirExactIdentity()
    {
        var resolver=new TrustedLauncherIdentity();
        Assert.Null(resolver.Resolve(null));
        Assert.Equal(@"D:\different\same.exe",resolver.Resolve(@"D:\different\same.exe"));
    }
}