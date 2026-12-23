using CedroModernDock.Core.Application;
namespace CedroModernDock.Tests;
public class WindowGenieTests
{
    private static readonly WindowZoomRect Source=new(100,50,1000,700),Icon=new(900,1000,60,60);
    [Theory][InlineData(DockEdge.Bottom)][InlineData(DockEdge.Top)][InlineData(DockEdge.Left)][InlineData(DockEdge.Right)]
    public void EndpointsExactlyTileSourceAndIcon(DockEdge edge)
    {
        foreach(var (t,bounds) in new[]{(0d,Source),(1d,Icon)})
        {
            var strips=WindowGenieGeometry.Frame(Source,Icon,t,edge,64);
            Assert.Equal(bounds.X,strips.Min(r=>r.X));Assert.Equal(bounds.Y,strips.Min(r=>r.Y));
            Assert.Equal(bounds.X+bounds.Width,strips.Max(r=>r.X+r.Width));Assert.Equal(bounds.Y+bounds.Height,strips.Max(r=>r.Y+r.Height));
        }
    }
    [Fact] public void MidpointBendsIntoAFunnelInsteadOfUniformScaling()
    {
        var strips=WindowGenieGeometry.Frame(Source,Icon,.4,DockEdge.Bottom,64);
        Assert.True(strips[0].Width>strips[^1].Width*3);
        Assert.NotEqual(strips[0].X,strips[32].X);
        for(int i=1;i<strips.Length;i++)Assert.Equal(strips[i-1].Y+strips[i-1].Height,strips[i].Y);
    }
    [Theory][InlineData(DockEdge.Top)][InlineData(DockEdge.Left)]
    public void OppositeEdgesNarrowTheLeadingEnd(DockEdge edge)
    {
        var strips=WindowGenieGeometry.Frame(Source,new(-200,-300,50,50),.4,edge,64);
        Assert.True(edge==DockEdge.Top?strips[0].Width<strips[^1].Width:strips[0].Height<strips[^1].Height);
    }
    [Theory][InlineData(64)][InlineData(96)][InlineData(192)]
    public void FineStripsStayOrderedAndNeverDevelopGaps(int count)
    {
        foreach(double progress in new[]{0d,.2,.45,.7,.95,1})
        {
            var rows=WindowGenieGeometry.Frame(Source,Icon,progress,DockEdge.Bottom,count);
            Assert.All(rows,row=>{Assert.True(row.Width>0);Assert.True(row.Height>=0);});
            for(int i=1;i<rows.Length;i++)Assert.Equal(rows[i-1].Y+rows[i-1].Height,rows[i].Y);
        }
    }
    [Fact] public void ProgressClampsAndReversePlaybackUsesTheSameGeometry()
    {
        Assert.Equal(WindowGenieGeometry.Frame(Source,Icon,0,DockEdge.Bottom),WindowGenieGeometry.Frame(Source,Icon,-1,DockEdge.Bottom));
        Assert.Equal(WindowGenieGeometry.Frame(Source,Icon,1,DockEdge.Bottom),WindowGenieGeometry.Frame(Source,Icon,2,DockEdge.Bottom));
    }
}