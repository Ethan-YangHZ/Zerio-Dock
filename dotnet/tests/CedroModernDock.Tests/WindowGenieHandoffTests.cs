using CedroModernDock.Core.Application;
namespace CedroModernDock.Tests;
public class WindowGenieHandoffTests
{
    [Fact] public void RoundedFrameHasTransparentCornersAndPremultipliedEdges()
    {
        var bytes=Enumerable.Repeat((byte)200,20*20*4).ToArray();
        WindowGeniePixels.PrepareOpaqueFrame(bytes,20,20,8);
        Assert.Equal(0,bytes[3]);Assert.Equal(0,bytes[0]);
        Assert.Equal(255,bytes[(10*20+10)*4+3]);
        Assert.Contains(Enumerable.Range(0,400),i=>bytes[i*4+3]>0&&bytes[i*4+3]<255);
        for(int i=0;i<400;i++)for(int c=0;c<3;c++)Assert.True(bytes[i*4+c]<=bytes[i*4+3]);
    }
    [Fact] public void MaximizedSquareFrameKeepsItsEdgesOpaque()
    {
        var bytes=Enumerable.Repeat((byte)210,4*4*4).ToArray();
        WindowGeniePixels.PrepareOpaqueFrame(bytes,4,4,0);
        Assert.Equal(255,bytes[3]);Assert.Equal(210,bytes[0]);
    }
    [Fact] public async Task RestoreHoldsTheOverlayUntilWindowAndTwoPresentationFramesAreReady()
    {
        bool restored=false,applied=false;int frames=0;
        var done=WindowGenieHandoff.RestoreAsync(()=>applied=true,()=>restored,()=>{
            frames++;if(frames==1)restored=true;return Task.CompletedTask;
        },()=>true);
        Assert.True(await done);Assert.True(applied);Assert.True(frames>=3);
    }
    [Fact] public async Task ClosingDuringRestoreDoesNotWaitForPresentationOrTouchWindow()
    {
        bool applied=false;int frames=0;
        Assert.False(await WindowGenieHandoff.RestoreAsync(()=>applied=true,()=>false,()=>{frames++;return Task.CompletedTask;},()=>false));
        Assert.False(applied);Assert.Equal(0,frames);
    }
}