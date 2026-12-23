using CedroModernDock.Core.Application;
namespace CedroModernDock.Tests;
public class AutoHideEdgeTests
{
    [Fact]public void PartiallySharedBottomEdgeNeverLeavesPixelsOnAdjacentMonitor()
    {
        var owner=new ScreenBounds(0,0,1200,800);var neighbor=new ScreenBounds(400,800,400,600);
        for(int i=0;i<=100;i++){
            var point=DockAutoHideGeometry.Interpolate(300,720,300,802,i/100d);
            var clipped=DockAutoHideGeometry.Intersection(new(point.X,point.Y,600,80),owner);
            var overlap=DockAutoHideGeometry.Intersection(clipped,neighbor);
            Assert.True(overlap.Width==0||overlap.Height==0);
            if(i==0)Assert.Equal(0,clipped.Height);
        }
    }
    [Fact]public void DisconnectedNegativeMonitorPositionMovesInsideSurvivingScreen()
    {
        var owner=new ScreenBounds(0,0,1920,1080);
        var point=DockAutoHideGeometry.ClampVisible(-1500,200,500,80,owner);
        Assert.Equal(0,point.X);Assert.Equal(200,point.Y);
    }
    [Theory][InlineData(1)][InlineData(1.25)][InlineData(1.5)][InlineData(2)]
    public void BottomSensorUsesThreePhysicalPixelsAtFullScreenEdge(double scale)
    {
        var area=new ScreenBounds(-1920,-100,1920,1080);
        var segments=DockAutoHideGeometry.TriggerSegments(area,new(-1500,850,500*scale,80*scale),DockEdge.Bottom,false,new[]{area});
        var strip=Assert.Single(segments);Assert.Equal(977,strip.MinY);Assert.Equal(3,strip.Height);
        Assert.True(DockAutoHideGeometry.Contains(segments,-1400,979));Assert.False(DockAutoHideGeometry.Contains(segments,-1400,976));
    }
    [Fact]public void AdjacentMonitorSplitsBottomTriggerInsteadOfWakingOnCrossScreenMotion()
    {
        var area=new ScreenBounds(0,0,1200,800);var neighbor=new ScreenBounds(400,800,400,600);
        var strips=DockAutoHideGeometry.TriggerSegments(area,new(0,700,1200,100),DockEdge.Bottom,true,new[]{area,neighbor});
        Assert.Equal(2,strips.Length);Assert.False(DockAutoHideGeometry.Contains(strips,600,799));
        Assert.True(DockAutoHideGeometry.Contains(strips,100,799));Assert.True(DockAutoHideGeometry.Contains(strips,1100,799));
    }
    [Theory][InlineData(DockEdge.Top)][InlineData(DockEdge.Bottom)][InlineData(DockEdge.Left)][InlineData(DockEdge.Right)]
    public void FullySharedEdgeHasNoSensor(DockEdge edge)
    {
        var area=new ScreenBounds(0,0,1000,1000);
        var neighbor=edge switch{DockEdge.Top=>new ScreenBounds(0,-1000,1000,1000),DockEdge.Bottom=>new(0,1000,1000,1000),DockEdge.Left=>new(-1000,0,1000,1000),_=>new(1000,0,1000,1000)};
        Assert.Empty(DockAutoHideGeometry.TriggerSegments(area,area,edge,true,new[]{area,neighbor}));
    }
    [Theory][InlineData(DockEdge.Top)][InlineData(DockEdge.Bottom)][InlineData(DockEdge.Left)][InlineData(DockEdge.Right)]
    public void CoordinateRebaseMapsCurrentPositionToNewGeometryWithoutJump(DockEdge edge)
    {
        var area=new ScreenBounds(-2000,-300,2000,1400);var visible=(-1300d,900d);
        var hidden=DockAutoHideGeometry.Hidden(visible.Item1,visible.Item2,400,80,area,edge);
        var point=DockAutoHideGeometry.Interpolate(visible.Item1,visible.Item2,hidden.X,hidden.Y,0.4);
        var newHidden=DockAutoHideGeometry.Hidden(visible.Item1,visible.Item2,420,100,area,edge);
        var progress=DockAutoHideGeometry.ProgressAt(point.X,point.Y,visible.Item1,visible.Item2,newHidden.X,newHidden.Y,edge);
        var newPoint=DockAutoHideGeometry.Interpolate(visible.Item1,visible.Item2,newHidden.X,newHidden.Y,progress);
        Assert.Equal(point.X,newPoint.X,8);Assert.Equal(point.Y,newPoint.Y,8);
    }
}