using CedroModernDock.Core.Application;
namespace CedroModernDock.Tests;
public class ReaGenieMeshTests
{
    private static readonly WindowZoomRect Source=new(0,0,1000,500),Icon=new(200,700,400,60);
    [Theory][InlineData(.25,.526810423,.011790312,0)][InlineData(.5,1,.315220139,0)][InlineData(.75,1,.780722345,.232528206)]
    public void PhasesMatchTheStaticReference(double p,double bend,double pull,double reveal)
    {
        var stage=WindowGenieGeometry.Phases(Source,Icon,p,DockEdge.Bottom);
        Assert.Equal(bend,stage.Bend,6);Assert.Equal(pull,stage.Pull,6);Assert.Equal(reveal,stage.Reveal,6);
    }
    [Theory][InlineData(DockEdge.Bottom)][InlineData(DockEdge.Top)][InlineData(DockEdge.Left)][InlineData(DockEdge.Right)]
    public void AdaptiveMeshKeepsOrderedCoordinatesAndCompleteTexture(DockEdge edge)
    {
        var target=edge switch{DockEdge.Top=>new WindowZoomRect(200,-300,60,60),DockEdge.Left=>new(-300,100,60,60),DockEdge.Right=>new(1300,200,60,60),_=>Icon};
        foreach(double p in new[]{0d,.1,.25,.5,.75,.9,1})
        {
            var mesh=WindowGenieGeometry.CreateMesh(Source,target,p,edge);
            Assert.InRange(mesh.Rows.Length,2,66);Assert.Equal(0,mesh.Rows[0].Texture,8);Assert.Equal(1,mesh.Rows[^1].Texture,8);
            Assert.All(mesh.Rows,row=>{Assert.True(double.IsFinite(row.Axis));Assert.True(row.Right>=row.Left);});
            for(int i=1;i<mesh.Rows.Length;i++){Assert.True(mesh.Rows[i].Axis>=mesh.Rows[i-1].Axis);Assert.True(mesh.Rows[i].Texture>=mesh.Rows[i-1].Texture);}
        }
    }
    [Fact]public void OverlappingTargetHasFiniteBoundedFallback()
    {
        var mesh=WindowGenieGeometry.CreateMesh(Source,new(200,100,60,60),.5,DockEdge.Bottom);
        Assert.All(mesh.Rows,row=>Assert.True(double.IsFinite(row.Left)&&double.IsFinite(row.Right)&&double.IsFinite(row.Axis)));
    }
}