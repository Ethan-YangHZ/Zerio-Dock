using CedroModernDock.Core.Application;
using CedroModernDock.Infrastructure.Windows.Native;
namespace CedroModernDock.Tests;
public class SignedHelperIdentityTests
{
    [Fact] public void LiveParentCanIdentifyItsSameInstallationSignedWebHelper()
    {
        Assert.True(LauncherIdentityPolicy.IsRelatedRuntimeProduct("Acme","Orion","Orion.exe","1.2.3","Acme","Orion Client WebHelper","OrionWebHelper.exe","1.2.3",sameInstallation:true));
    }
    [Theory]
    [InlineData("Acme","Orion Client WebHelper","OrionWebHelper.exe","1.2.3",false)]
    [InlineData("Other","Orion Client WebHelper","OrionWebHelper.exe","1.2.3",true)]
    [InlineData("Acme","Orion Client WebHelper","OrionWebHelper.exe","9.0",true)]
    [InlineData("Acme","Orion Editor","Editor.exe","1.2.3",true)]
    [InlineData("Acme","OrionExtra Helper","Extra.exe","1.2.3",true)]
    [InlineData("Acme","Another Client WebHelper","Helper.exe","1.2.3",true)]
    public void UnrelatedProductsAndInstallationsRemainSeparate(string company,string product,string original,string version,bool sameInstallation)
    { Assert.False(LauncherIdentityPolicy.IsRelatedRuntimeProduct("Acme","Orion","Orion.exe","1.2.3",company,product,original,version,sameInstallation)); }
    [Fact] public void GenericRuntimeNamesCannotClaimAllOfTheirChildren()
    {Assert.False(LauncherIdentityPolicy.IsRelatedRuntimeProduct("Acme","Electron","electron.exe","1.0","Acme","Electron Helper","helper.exe","1.0",sameInstallation:true));}
    [Fact] public void VerifiedHelperKeepsRootLauncherIdentityAcrossNestedParents()
    {
        var processes=new Dictionary<uint,RuntimeProcessInfo>{{1,new(1,0,@"C:\Orion\Orion.exe",1)},{2,new(2,1,@"C:\Orion\bin\OrionWebHelper.exe",2)},{3,new(3,2,@"C:\Orion\bin\OrionWebHelper.exe",3)}};
        Assert.Equal(@"C:\Orion\Orion.exe",RuntimeProcessIdentity.Resolve(3,processes,(_,_)=>true));
    }
    [Fact,Trait("Category","LocalIntegration")]
    public void InstalledSignedClientAndWebHelperAreVerifiedAsOneRuntimeFamily()
    {
        var identity=new TrustedLauncherIdentity();
        Assert.True(identity.IsVerifiedRuntimeParent(@"E:\A-Game\steam\Steam.exe",@"E:\A-Game\steam\bin\cef\cef.win64\steamwebhelper.exe"));
    }
}
