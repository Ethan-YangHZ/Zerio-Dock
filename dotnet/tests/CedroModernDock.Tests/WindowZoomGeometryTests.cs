using CedroModernDock.Core.Application;
namespace CedroModernDock.Tests;
public class WindowZoomGeometryTests
{
    [Fact] public void ShrinkEndsExactlyAtTheClickedDockIcon()
    {
        var source=new WindowZoomRect(-1600,40,1200,800);var icon=new WindowZoomRect(-900,1000,56,56);
        Assert.Equal(source,WindowZoomGeometry.Frame(source,icon,0));
        Assert.Equal(icon,WindowZoomGeometry.Frame(source,icon,1));
        var middle=WindowZoomGeometry.Frame(source,icon,.5);
        Assert.InRange(middle.Width,57,1199);Assert.InRange(middle.Y,41,999);
    }
    [Fact] public void RestoreReversesTheSamePathForVerticalDockAndNegativeCoordinates()
    {
        var source=new WindowZoomRect(200,-900,900,600);var icon=new WindowZoomRect(0,-500,48,48);
        Assert.Equal(source,WindowZoomGeometry.Frame(icon,source,1));
        Assert.Equal(icon,WindowZoomGeometry.Frame(icon,source,0));
    }
    [Theory][InlineData(-10,0)][InlineData(10,1)]
    public void FrameClampsOutOfRangeProgress(double progress,int endpoint)
    {
        var from=new WindowZoomRect(20,30,400,300);var to=new WindowZoomRect(100,900,50,50);
        Assert.Equal(endpoint==0?from:to,WindowZoomGeometry.Frame(from,to,progress));
    }
}