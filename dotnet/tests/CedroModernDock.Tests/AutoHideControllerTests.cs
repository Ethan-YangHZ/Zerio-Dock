using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
namespace CedroModernDock.Tests;
public class AutoHideControllerTests
{
    [Fact]public void FullscreenRequiresOneSecondOfContinuousEdgeDwellAndExitRestartsWait()
    {
        var c=Hidden();c.Configure(Classic with{AnimationsEnabled=false},500);
        c.Update(new(false,true,false,true,Fullscreen:true),500);
        Assert.Equal(1500,c.NextDeadline);c.Advance(1499);Assert.Equal(0,c.Progress);
        c.Update(new(false,false,false,true,Fullscreen:true),1499);Assert.Null(c.NextDeadline);
        c.Update(new(false,true,false,true,Fullscreen:true),1700);Assert.Equal(2700,c.NextDeadline);
        c.Advance(2699);Assert.Equal(0,c.Progress);c.Advance(2700);Assert.Equal(1,c.Progress);
    }
    [Fact]public void FullscreenDelayIsIndependentAndResetsWhenForegroundModeChanges()
    {
        var c=Hidden();c.Configure(Classic with{AnimationsEnabled=false,FullscreenShowDelay=1800},500);
        c.Update(new(false,true,false,true),500);Assert.Equal(620,c.NextDeadline);
        c.Update(new(false,true,false,true,Fullscreen:true),600);Assert.Equal(2400,c.NextDeadline);
        c.Advance(2399);Assert.Equal(0,c.Progress);c.Advance(2400);Assert.Equal(1,c.Progress);
    }
    private static AutoHideOptions Classic => new(DockDisplayMode.AutoHide,120,250,220,200,true);
    private static AutoHideController Hidden()
    {
        var c=new AutoHideController();c.Configure(Classic,0);c.Advance(250);c.Advance(450);
        Assert.Equal(DockAutoHideState.Hidden,c.State);Assert.Equal(0,c.Progress);return c;
    }
    [Fact]public void OutsideStartsOneHideWaitAndFullySlidesOut()
    {
        var c=new AutoHideController();c.Configure(Classic,0);Assert.Equal(DockAutoHideState.WaitingToHide,c.State);
        c.Update(default,100);c.Advance(249);Assert.Equal(1,c.Progress);
        c.Advance(250);Assert.Equal(DockAutoHideState.Hiding,c.State);
        c.Advance(350);Assert.InRange(c.Progress,0.87,0.88);
        c.Advance(450);Assert.Equal(DockAutoHideState.Hidden,c.State);Assert.Null(c.NextDeadline);
    }
    [Fact]public void QuickEdgeSweepCancelsPendingReveal()
    {
        var c=Hidden();c.Update(new(false,true,false,false),500);Assert.Equal(DockAutoHideState.WaitingToShow,c.State);
        c.Update(default,570);c.Advance(1000);Assert.Equal(DockAutoHideState.Hidden,c.State);Assert.Equal(0,c.Progress);
    }
    [Fact]public void StayingAtEdgeDoesNotRestartDeadline()
    {
        var c=Hidden();c.Update(new(false,true,false,false),500);c.Update(new(false,true,false,false),600);
        Assert.Equal(620,c.NextDeadline);c.Advance(620);Assert.Equal(DockAutoHideState.Showing,c.State);
        c.Advance(840);Assert.Equal(DockAutoHideState.Visible,c.State);Assert.Equal(1,c.Progress);
    }
    [Fact]public void PointerReturnCancelsHideWait()
    {
        var c=new AutoHideController();c.Configure(Classic,0);c.Update(new(true,false,false,false),240);
        c.Advance(10000);Assert.Equal(DockAutoHideState.Visible,c.State);Assert.Equal(1,c.Progress);Assert.Null(c.NextDeadline);
    }
    [Fact]public void ReverseHideKeepsExactSampledProgressAndRemainingDistanceDuration()
    {
        var c=new AutoHideController();c.Configure(Classic,0);c.Advance(250);c.Advance(350);var before=c.Progress;
        c.Update(new(true,false,false,false),350);Assert.Equal(before,c.Progress);Assert.Equal(DockAutoHideState.Showing,c.State);
        c.Advance(365);Assert.True(c.Progress>before);c.Advance(380);Assert.Equal(1,c.Progress);
    }
    [Fact]public void LeavingDuringShowDoesNotSnapAndSchedulesHideFromLeaveTime()
    {
        var c=Hidden();c.Update(new(false,true,false,false),500);c.Advance(620);c.Advance(660);var before=c.Progress;
        c.Update(default,660);Assert.Equal(before,c.Progress);Assert.Equal(910,c.NextDeadline);
        c.Advance(840);Assert.Equal(1,c.Progress);Assert.Equal(DockAutoHideState.WaitingToHide,c.State);
        c.Advance(910);Assert.Equal(DockAutoHideState.Hiding,c.State);
    }
    [Fact]public void InteractionLockRevealsAndReleaseResumesHide()
    {
        var c=Hidden();c.Update(new(false,false,true,true),500);c.Advance(720);Assert.Equal(DockAutoHideState.Suspended,c.State);
        c.Advance(10000);Assert.Equal(1,c.Progress);c.Update(default,10000);Assert.Equal(10250,c.NextDeadline);
    }
    [Theory][InlineData(false)][InlineData(true)]
    public void ClassicDoesNotRevealForDesktopOrApplicationSwitch(bool app)
    {
        var c=Hidden();c.Update(new(false,false,false,app),500);c.Advance(10000);Assert.Equal(DockAutoHideState.Hidden,c.State);
    }
    [Fact]public void IntelligentReusesSlideButDesktopRestoresVisible()
    {
        var c=Hidden();c.Configure(Classic with{Mode=DockDisplayMode.Intelligent},500);c.Advance(720);Assert.Equal(1,c.Progress);
        c.Update(new(false,false,false,true),800);c.Advance(1050);c.Advance(1250);Assert.Equal(0,c.Progress);
        c.Update(default,1300);c.Advance(1520);Assert.Equal(1,c.Progress);
    }
    [Theory][InlineData(false)][InlineData(true)]
    public void ZeroAnimationOrReducedMotionPreservesWaitingAndInput(bool reduced)
    {
        var c=new AutoHideController();c.Configure(Classic with{AnimationsEnabled=!reduced,ShowDuration=reduced?220:0,HideDuration=reduced?200:0},0);c.Advance(249);Assert.Equal(1,c.Progress);
        c.Advance(250);Assert.Equal(0,c.Progress);c.Update(new(false,true,false,false),300);c.Advance(419);Assert.Equal(0,c.Progress);
        c.Advance(420);Assert.Equal(1,c.Progress);Assert.False(c.IsAnimating);
    }
    [Fact]public void RebaseKeepsDirectionDeadlineAndOriginalCompletionTime()
    {
        var c=new AutoHideController();c.Configure(Classic,0);c.Advance(250);c.Advance(300);
        c.Rebase(0.75,300);Assert.Equal(0.75,c.Progress);Assert.Equal(DockAutoHideState.Hiding,c.State);
        c.Advance(449);Assert.True(c.Progress>0);c.Advance(450);Assert.Equal(0,c.Progress);
    }
    [Fact]public void FiftyRapidCyclesHaveNoStaleWaitOrPosition()
    {
        var c=Hidden();double now=500;
        for(int i=0;i<50;i++){
            c.Update(new(false,true,false,false),now);c.Advance(now+120);c.Advance(now+340);Assert.Equal(1,c.Progress);
            c.Update(default,now+350);c.Advance(now+600);c.Advance(now+800);Assert.Equal(0,c.Progress);now+=1000;
        }
        Assert.Equal(DockAutoHideState.Hidden,c.State);Assert.Null(c.NextDeadline);
    }
}
