using CedroModernDock.Core.Application;
namespace CedroModernDock.Tests;
public class GenieTimelineTests
{
    [Fact]public void SeparateWindowsKeepIndependentClocks(){var first=new GenieTimeline(0,true,400);var second=new GenieTimeline(1,false,800);first.Advance(200);second.Advance(200);Assert.Equal(.5,first.Progress);Assert.Equal(.75,second.Progress);}
    [Fact]public void ReversalContinuesFromTheCurrentSheetInsteadOfRestarting()
    {
        var clock=new GenieTimeline(0,true,500);clock.Advance(200);Assert.Equal(.4,clock.Progress,6);
        clock.Reverse(false);Assert.Equal(.4,clock.Progress,6);Assert.Equal(0,clock.LayoutProgress);
        clock.Advance(100);Assert.Equal(.2,clock.Progress,6);// Half the reversed travel uses the asymmetric Aurora slot curve.
        Assert.Equal(AuroraMotion.Slot(.5,false),clock.LayoutProgress,6);
        clock.Advance(100);Assert.True(clock.Complete);Assert.Equal(1,clock.LayoutProgress);
    }
}
