using System.Reflection;
namespace CedroModernDock.Tests;
public class ProcessTerminationPolicyTests
{
    [Theory]
    [InlineData(@"D:\Apps\One\app.exe",@"D:\Apps\Two\app.exe",false)]
    [InlineData(@"D:\Apps\app.exe",@"d:\apps\APP.exe",true)]
    [InlineData(@"C:\Windows\System32\explorer.exe",@"C:\Windows\System32\explorer.exe",false)]
    [InlineData(@"D:\Apps\msedgewebview2.exe",@"D:\Apps\msedgewebview2.exe",false)]
    public void TerminationRequiresFullPathIdentityAndRejectsSystemAndSharedHosts(string requested,string actual,bool expected)
    {
        var type=typeof(CedroModernDock.Infrastructure.Windows.Adapters.WindowsProgramLauncher).Assembly.GetType("CedroModernDock.Infrastructure.Windows.Adapters.ApplicationProcessControl");
        Assert.NotNull(type);var method=type.GetMethod("CanTarget");Assert.NotNull(method);
        Assert.Equal(expected,method.Invoke(null,new object[]{requested,actual,12345,99999}));
        Assert.False((bool)method.Invoke(null,new object[]{requested,actual,99999,99999})!);
    }
}
