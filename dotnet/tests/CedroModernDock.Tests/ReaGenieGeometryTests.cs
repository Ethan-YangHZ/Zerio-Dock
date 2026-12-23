using CedroModernDock.Core.Application;
namespace CedroModernDock.Tests;
public class ReaGenieGeometryTests
{
    private static readonly WindowZoomRect Source=new(0,0,1000,500),Icon=new(200,700,400,60);
    [Theory][InlineData(.25,8)][InlineData(.5,221)][InlineData(.75,547)]
    public void AxialTravelUsesGeometryDependentOverlappingPhases(double progress,int leading)
        =>Assert.Equal(leading,WindowGenieGeometry.Frame(Source,Icon,progress,DockEdge.Bottom,96).Min(r=>r.Y));
}