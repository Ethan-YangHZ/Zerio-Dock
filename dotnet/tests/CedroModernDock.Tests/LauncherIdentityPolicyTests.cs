using CedroModernDock.Core.Application;
using CedroModernDock.Infrastructure.Windows.Native;
using ApplicationIdentity = CedroModernDock.Core.Application.ApplicationIdentity;
namespace CedroModernDock.Tests;
public class LauncherIdentityPolicyTests
{
    [Theory]
    [InlineData("Orchid Launcher","Orchid","arbitrary-engine",true)]
    [InlineData("Nebula Bootstrapper","Nebula","runtime/build",true)]
    [InlineData("应用甲启动器","应用甲","自定义子目录",true)]
    [InlineData("Orchid","Orchid","app",true)]
    [InlineData("Orchid","Orchid","current",true)]
    [InlineData("Orchid","Orchid","app-2.5.1",true)]
    [InlineData("Orchid","Orchid","versions/3.4.5",true)]
    [InlineData("Orchid","Orchid","portable-copy",false)]
    [InlineData("Orchid Launcher","Another application","app",false)]
    [InlineData("Electron Launcher","Electron","app",false)]
    public void PublisherAndProductEvidenceIsGenericAndDoesNotMergeUnrelatedPrograms(string launcher,string payload,string directory,bool expected)
    {
        Assert.Equal(expected,LauncherIdentityPolicy.IsRelatedProduct("Any Publisher",launcher,"arbitrary.exe","Any Publisher",payload,"arbitrary.exe",directory));
    }
    [Fact]
    public void SameProductFromAnotherPublisherIsNotRelated()=>Assert.False(LauncherIdentityPolicy.IsRelatedProduct("Publisher A","Nebula Launcher","launch.exe","Publisher B","Nebula","app.exe","app"));
    [Fact]
    public void ExtendedUncAndOrdinaryUncPathsReferToTheSameIdentity()=>Assert.True(ApplicationIdentity.Matches(@"\\?\UNC\server\apps\tool.exe",@"\\server\apps\tool.exe"));
}
[Trait("Category","LocalIntegration")]
public class GenericSignedDeploymentTests
{
    [Theory]
    [InlineData("app")][InlineData("current")][InlineData("latest")][InlineData("app-2.3.4")]
    [InlineData("engine/custom-runtime")]
    public void SignedApplicationsInSeveralDeploymentLayoutsShareIdentityWithoutNameBinding(string child)
    {
        using var fixture=new Fixture(child);
        var resolver=new TrustedLauncherIdentity();
        Assert.Equal(fixture.Launcher,resolver.Resolve(fixture.Payload),ignoreCase:true);
        Assert.Equal(fixture.Launcher,resolver.Resolve(fixture.Launcher),ignoreCase:true);
    }
    [Fact]
    public void DifferentLauncherFilenameStillMatchesVerifiedLauncherProduct()
    {
        using var fixture=new Fixture("app", "entry-launcher.exe");
        Assert.Equal(fixture.Launcher,new TrustedLauncherIdentity().Resolve(fixture.Payload),ignoreCase:true);
    }
    [Fact]
    public void UnsignedPayloadCannotBeAliasedEvenWithMatchingDeploymentStructure()
    {
        using var fixture=new Fixture("app");
        File.WriteAllText(fixture.Payload,"not signed");
        Assert.Equal(fixture.Payload,new TrustedLauncherIdentity().Resolve(fixture.Payload),ignoreCase:true);
    }
    [Fact]
    public void SeparateNestedPortableInstallationKeepsItsOwnIdentity()
    {
        using var fixture=new Fixture("portable-copy");
        File.Copy((Environment.GetEnvironmentVariable("ZERIO_DOUBAO_PAYLOAD") ?? string.Empty),fixture.Launcher,true);
        Assert.Equal(fixture.Payload,new TrustedLauncherIdentity().Resolve(fixture.Payload),ignoreCase:true);
    }
    private sealed class Fixture:IDisposable
    {
        private readonly string _root=Path.Combine(Path.GetTempPath(),"cedro-generic-signed-"+Guid.NewGuid().ToString("N"));
        public string Launcher{get;}public string Payload{get;}
        public Fixture(string child,string launcherName="arbitrary.exe")
        {
            Directory.CreateDirectory(Path.Combine(_root,child));
            Launcher=Path.Combine(_root,launcherName);Payload=Path.Combine(_root,child,"arbitrary.exe");
            File.Copy((Environment.GetEnvironmentVariable("ZERIO_DOUBAO_LAUNCHER") ?? string.Empty),Launcher);
            File.Copy((Environment.GetEnvironmentVariable("ZERIO_DOUBAO_PAYLOAD") ?? string.Empty),Payload);
        }
        public void Dispose()=>Directory.Delete(_root,true);
    }
}