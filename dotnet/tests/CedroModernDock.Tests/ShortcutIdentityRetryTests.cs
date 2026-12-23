using CedroModernDock.Infrastructure.Windows.Adapters;
using CedroModernDock.Infrastructure.Windows.Native;
namespace CedroModernDock.Tests;
public class ShortcutIdentityRetryTests
{
    [Fact]
    public void TransientReadFailureIsRetriedWithoutChangingShortcutStamp()
    {
        string source=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".lnk");
        File.WriteAllText(source,"fixture");
        try
        {
            int calls=0;
            var gateway=new Win32WindowQueryGateway(_=>++calls==1?new(null,null,false):new(@"D:\apps\host.exe","Generic.App"));
            Assert.Equal(source,gateway.ResolveExecutableIdentity(source));
            Assert.Equal("shell-app-id:Generic.App",gateway.ResolveExecutableIdentity(source));
            Assert.Equal("shell-app-id:Generic.App",gateway.ResolveExecutableIdentity(source));
            Assert.Equal(2,calls);
        }
        finally {File.Delete(source);}
    }
    [Fact]
    public void ValidShortcutWithoutAppIdIsCached()
    {
        string source=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".lnk");File.WriteAllText(source,"fixture");
        try
        {
            int calls=0;var gateway=new Win32WindowQueryGateway(_=>{calls++;return new(@"D:\apps\plain.exe",null);});
            Assert.Equal(@"D:\apps\plain.exe",gateway.ResolveExecutableIdentity(source));
            Assert.Equal(@"D:\apps\plain.exe",gateway.ResolveExecutableIdentity(source));
            Assert.Equal(1,calls);
        }
        finally {File.Delete(source);}
    }
}
