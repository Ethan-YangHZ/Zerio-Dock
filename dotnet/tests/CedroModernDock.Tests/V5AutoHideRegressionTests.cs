using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;

namespace CedroModernDock.Tests;

// Behavioral protection for the controller and stable target rectangle. These
// tests do not simulate Win32 focus/maximize: native integration is tested separately.
public class V5AutoHideRegressionTests
{
    private static readonly ScreenBounds StableDock = new(600, 1000, 700, 80);
    private static DesktopWindowFacts VisibleWindow(ScreenBounds rectangle) =>
        new(true, false, false, false, false, false, true, rectangle);

    [Fact]
    public void SmallWindowAboveTheDockDoesNotOccupyItsVisibleTarget()
    {
        var small = VisibleWindow(new(700, 200, 500, 500));
        Assert.False(DesktopWindowPolicy.OccupiesMonitor(small, StableDock));
    }

    [Fact]
    public void MovingAnOrdinaryWindowAcrossTheDockChangesOcclusionWithoutChangingTheTarget()
    {
        var above = VisibleWindow(new(700, 200, 500, 500));
        var covering = above with { Bounds = new(700, 800, 500, 280) };
        Assert.False(DesktopWindowPolicy.OccupiesMonitor(above, StableDock));
        Assert.True(DesktopWindowPolicy.OccupiesMonitor(covering, StableDock));
        Assert.False(DesktopWindowPolicy.OccupiesMonitor(above, StableDock));
    }

    [Fact]
    public void OnePhysicalPixelOfWindowBorderDoesNotCauseHide()
    {
        Assert.False(DesktopWindowPolicy.OccupiesMonitor(VisibleWindow(new(700, 200, 500, 801)), StableDock));
        Assert.False(DesktopWindowPolicy.OccupiesMonitor(VisibleWindow(new(200, 1000, 401, 80)), StableDock));
    }

    [Fact]
    public void WindowOnNegativeCoordinateMonitorUsesTheSamePhysicalRectangleConvention()
    {
        var dock = new ScreenBounds(-1800, 1100, 700, 80);
        Assert.False(DesktopWindowPolicy.OccupiesMonitor(VisibleWindow(new(-1700, 100, 500, 600)), dock));
        Assert.True(DesktopWindowPolicy.OccupiesMonitor(VisibleWindow(new(-1700, 900, 500, 280)), dock));
    }

    [Theory]
    [InlineData(249)]
    [InlineData(250)]
    [InlineData(251)]
    public void LastOccluderDisappearsAtDeadlineAndVisibleDockNeverRetracts(double desktopAt)
    {
        var controller = CreateController();
        controller.Update(new(false, false, false, true), 0);
        // Deliver the latest effective window snapshot before the timer is processed.
        controller.Update(new(false, false, false, false), desktopAt);
        Assert.Equal(1, controller.Progress);
        Assert.False(controller.IsAnimating);
        Assert.Null(controller.NextDeadline);
        controller.Advance(5000);
        Assert.Equal(1, controller.Progress);
        Assert.Equal(DockAutoHideState.Visible, controller.State);
    }

    [Fact]
    public void HiddenDockReturnsOnlyOnceWhenTheLastOccluderDisappears()
    {
        var controller = CreateController();
        controller.Update(new(false, false, false, true), 0);
        controller.Advance(250);
        controller.Advance(450);
        Assert.Equal(0, controller.Progress);
        controller.Update(new(false, false, false, false), 451);
        Assert.Equal(DockAutoHideState.Showing, controller.State);
        controller.Update(new(false, false, false, false), 500);
        var midway = controller.Progress;
        controller.Update(new(false, false, false, false), 600);
        Assert.True(controller.Progress > midway);
        controller.Advance(1000);
        controller.Advance(5000);
        Assert.Equal(1, controller.Progress);
        Assert.Null(controller.NextDeadline);
        Assert.False(controller.IsAnimating);
    }

    [Fact]
    public void ClosingOneWindowDoesNotRevealWhileAnotherStillCoversDock()
    {
        var controller = CreateController();
        controller.Update(new(false, false, false, true), 0);
        controller.Advance(250);
        controller.Advance(450);
        controller.Update(new(false, false, false, true), 451);
        controller.Advance(2000);
        Assert.Equal(0, controller.Progress);
        Assert.Equal(DockAutoHideState.Hidden, controller.State);
    }

    [Fact]
    public void RevealedDockStaysVisibleWhilePointerIsOverItEvenWithAnOccludingApplication()
    {
        var controller = CreateController();
        controller.Update(new(false, false, false, true), 0);
        controller.Advance(250);
        controller.Advance(450);
        controller.Update(new(false, true, false, true), 451);
        controller.Advance(571);
        controller.Update(new(true, false, false, true), 600);
        controller.Advance(1000);
        controller.Advance(5000);
        Assert.Equal(1, controller.Progress);
        Assert.Null(controller.NextDeadline);
        controller.Update(new(false, false, false, true), 5001);
        Assert.Equal(5251d, controller.NextDeadline);
        Assert.Equal(1, controller.Progress);
    }

    private static AutoHideController CreateController()
    {
        var controller = new AutoHideController();
        controller.Configure(new(DockDisplayMode.Intelligent, 120, 250, 220, 200, true), 0);
        return controller;
    }
}