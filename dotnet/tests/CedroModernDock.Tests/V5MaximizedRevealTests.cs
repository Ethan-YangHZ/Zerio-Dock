using CedroModernDock.Infrastructure.Windows.Native;
namespace CedroModernDock.Tests;
public class V5MaximizedRevealTests
{
    [Theory][InlineData(0x91000000L)][InlineData(0x91C00000L)]
    public void OrdinaryMaximizedWindowMustNotBeClassifiedAsExclusiveFullscreen(long style)
    {
        bool actual=ForegroundWindowMonitor.IsExclusiveFullScreen(true,style,true);
        Assert.False(actual);
    }
    [Fact]public void UndecoratedNonMaximizedFullscreenRetainsSafeYield()=>Assert.True(ForegroundWindowMonitor.IsExclusiveFullScreen(false,0x91000000L,true));
}