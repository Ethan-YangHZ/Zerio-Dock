using CedroModernDock.Infrastructure.Windows.Native;
namespace CedroModernDock.Tests;
public class TrayApplicationActivationTests
{
    [Theory]
    [InlineData(" 微信","微信",true)]
    [InlineData("ChatGPT","chatgpt",true)]
    [InlineData("Clash Verge 2.5.8\n系统代理: on","Clash Verge",true)]
    [InlineData("微信（2）","微信",true)]
    [InlineData("微信文件助手","微信",false)]
    [InlineData("ChatGPTWork","ChatGPT",false)]
    [InlineData("微信","",false)]
    public void MatchesOnlyTheApplicationNameOrDelimitedStatus(string trayName,string application,bool expected)
        =>Assert.Equal(expected,WindowsTrayActivation.NamesMatch(trayName,application));
}
