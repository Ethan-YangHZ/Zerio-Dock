using CedroModernDock.Core.Application;
namespace CedroModernDock.Tests;
public class RuntimeProcessIdentityTests
{
    [Fact]
    public void VerifiedTemporaryChildUsesOlderLiveParent()
    {
        var data=new Dictionary<uint,RuntimeProcessInfo>{[2]=new(2,1,@"C:\temp\worker64.exe",20),[1]=new(1,0,@"D:\portable\entry.exe",10)};
        Assert.Equal(data[1].Path,RuntimeProcessIdentity.Resolve(2,data,(_,_)=>true));
    }
    [Theory]
    [InlineData(30,true)] [InlineData(0,true)] [InlineData(10,false)]
    public void ReusedPidMissingCreationOrUnverifiedProductCannotAlias(long parentCreated,bool verified)
    {
        var data=new Dictionary<uint,RuntimeProcessInfo>{[2]=new(2,1,@"C:\temp\worker.exe",20),[1]=new(1,0,@"D:\entry.exe",parentCreated)};
        Assert.Equal(data[2].Path,RuntimeProcessIdentity.Resolve(2,data,(_,_)=>verified));
    }
    [Theory]
    [InlineData("explorer.exe")][InlineData("Update.exe")][InlineData("cmd.exe")]
    public void SharedBrokerNeverBecomesApplicationIdentity(string name)
    {
        var data=new Dictionary<uint,RuntimeProcessInfo>{[2]=new(2,1,@"D:\app.exe",20),[1]=new(1,0,@"C:\Windows\"+name,10)};
        Assert.Equal(data[2].Path,RuntimeProcessIdentity.Resolve(2,data,(_,_)=>true));
    }
    [Theory]
    [InlineData("Product", "Product", "entry.exe", "entry.exe", "1", "1",true)]
    [InlineData("Product", "Other", "entry.exe", "entry.exe", "1", "1",false)]
    [InlineData("Electron", "Electron", "entry.exe", "entry.exe", "1", "1",false)]
    [InlineData("Product", "Product", "entry.exe", "tool.exe", "1", "1",false)]
    [InlineData("Product", "Product", "entry.exe", "entry.exe", "1", "2",false)]
    public void RuntimeProductRequiresStrongMetadata(string first,string second,string original,string childOriginal,string version,string childVersion,bool expected)
    {Assert.Equal(expected,LauncherIdentityPolicy.IsRelatedRuntimeProduct("Publisher",first,original,version,"Publisher",second,childOriginal,childVersion));}
}