using CedroModernDock.Core.Application;
namespace CedroModernDock.Tests;
public class AutoHideGeometryTests
{
    [Theory]
    [InlineData(DockEdge.Top)]
    [InlineData(DockEdge.Bottom)]
    [InlineData(DockEdge.Left)]
    [InlineData(DockEdge.Right)]
    public void HiddenEndpointIsOutsideTargetScreenWithoutChangingOtherAxis(DockEdge edge)
    {
        var area=new ScreenBounds(-1920,100,1920,1080);
        var point=DockAutoHideGeometry.Hidden(-1200,150,450,96,area,edge);
        switch(edge)
        {
            case DockEdge.Top:Assert.True(point.Y+96<100);Assert.Equal(-1200,point.X);break;
            case DockEdge.Bottom:Assert.True(point.Y>1180);Assert.Equal(-1200,point.X);break;
            case DockEdge.Left:Assert.True(point.X+450<-1920);Assert.Equal(150,point.Y);break;
            case DockEdge.Right:Assert.True(point.X>0);Assert.Equal(150,point.Y);break;
        }
    }
    [Theory]
    [InlineData(100,100,false,DockEdge.Top)]
    [InlineData(100,900,false,DockEdge.Bottom)]
    [InlineData(100,100,true,DockEdge.Left)]
    [InlineData(1500,100,true,DockEdge.Right)]
    public void EdgeMatchesOrientationAndAnchor(double x,double y,bool vertical,DockEdge edge)
        =>Assert.Equal(edge,DockAutoHideGeometry.Nearest(x,y,300,100,new ScreenBounds(0,0,1920,1080),vertical));
}