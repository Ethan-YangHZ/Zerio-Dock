using System.Reflection;
using CedroModernDock.Core.Application;

namespace CedroModernDock.Tests;

/// <summary>
/// Black-box contracts transcribed from project085's Dock sync and fisheye references.
/// These verify mathematical behavior, not observed Apple runtime or pixel identity.
/// </summary>
public sealed class ReaMotionContractTests
{
    [Theory]
    [InlineData(true, .125)]
    [InlineData(true, .25)]
    [InlineData(true, .75)]
    [InlineData(false, .125)]
    [InlineData(false, .25)]
    [InlineData(false, .75)]
    public void DefaultSheetClockPassesLinearTimeToGeometry(bool minimizing, double elapsedFraction)
    {
        var clock = new GenieTimeline(minimizing ? 0 : 1, minimizing, 800);
        clock.Advance(800 * elapsedFraction);

        double expected = minimizing ? elapsedFraction : 1 - elapsedFraction;
        Assert.Equal(expected, clock.Progress, 12);
        Assert.Equal(expected, clock.SheetProgress, 12);
    }

    [Theory]
    [InlineData(true, .125)]
    [InlineData(true, .25)]
    [InlineData(true, .75)]
    [InlineData(false, .125)]
    [InlineData(false, .25)]
    [InlineData(false, .75)]
    public void LayoutClockFollowsAuroraSlotTiming(bool minimizing, double elapsedFraction)
    {
        var clock = new GenieTimeline(minimizing ? 0 : 1, minimizing, 800);
        clock.Advance(800 * elapsedFraction);

        // Restore callers consume 1 - LayoutProgress when contracting a slot.
        double expected = AuroraMotion.Slot(elapsedFraction, minimizing);
        Assert.Equal(expected, clock.LayoutProgress, 12);
    }

    [Fact]
    public void ReversalKeepsTheCurrentSheetAndRestartsOnlyTheLayoutTransactionClock()
    {
        var clock = new GenieTimeline(0, true, 800);
        clock.Advance(320);
        clock.Reverse(false);

        Assert.Equal(.4, clock.SheetProgress, 12);
        Assert.Equal(0, clock.LayoutProgress, 12);
        clock.Advance(80);
        Assert.Equal(.3, clock.SheetProgress, 12);
        Assert.Equal(AuroraMotion.Slot(.25, false), clock.LayoutProgress, 12);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DividingElapsedTimeIntoFramesDoesNotChangeSheetOrLayout(bool minimizing)
    {
        var whole = new GenieTimeline(minimizing ? 0 : 1, minimizing, 800);
        var split = new GenieTimeline(minimizing ? 0 : 1, minimizing, 800);
        whole.Advance(240);
        for (int frame = 0; frame < 6; frame++) split.Advance(40);

        Assert.Equal(whole.SheetProgress, split.SheetProgress, 12);
        Assert.Equal(whole.LayoutProgress, split.LayoutProgress, 12);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(.25)]
    [InlineData(.5)]
    [InlineData(1)]
    public void CenteredFisheyeTileReachesTheNormalizedRequestedWidth(double intensity)
    {
        const double center = 350, baseSize = 64, maxScale = 2;
        double left = Map(center - baseSize / 2, center, baseSize, maxScale, intensity);
        double right = Map(center + baseSize / 2, center, baseSize, maxScale, intensity);

        Assert.Equal(baseSize * (1 + intensity * (maxScale - 1)), right - left, 10);
        Assert.Equal(center, (right + left) / 2, 10);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void FisheyeRadiusJoinHasContinuousPositionAndUnitSlope(int side)
    {
        const double center = 350, baseSize = 64, maxScale = 2, intensity = .75;
        const double epsilon = .0001;
        double radius = 3 * baseSize;
        double amplitude = intensity * baseSize * (maxScale - 1) / (2 * Math.Sin(Math.PI / 12));
        double join = center + side * radius;
        double atJoin = Map(join, center, baseSize, maxScale, intensity);
        double inside = Map(join - side * epsilon, center, baseSize, maxScale, intensity);
        double outside = Map(join + side * epsilon, center, baseSize, maxScale, intensity);

        Assert.Equal(join + side * amplitude, atJoin, 10);
        Assert.InRange(Math.Abs(inside - atJoin), 0, epsilon * 1.001);
        Assert.InRange(Math.Abs(outside - atJoin), 0, epsilon * 1.001);
        Assert.InRange(Math.Abs((atJoin - inside) / (side * epsilon) - 1), 0, .00001);
        Assert.InRange(Math.Abs((outside - atJoin) / (side * epsilon) - 1), 0, .00001);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void FisheyeOutsideRadiusTranslatesNeighborsWithoutChangingTheirWidths(int side)
    {
        const double center = 200, baseSize = 64, maxScale = 1.8, intensity = .5;
        double first = center + side * 4 * baseSize;
        double second = first + side * baseSize;
        double mappedFirst = Map(first, center, baseSize, maxScale, intensity);
        double mappedSecond = Map(second, center, baseSize, maxScale, intensity);

        Assert.Equal(first - second, mappedFirst - mappedSecond, 10);
        Assert.Equal(mappedFirst - first, mappedSecond - second, 10);
        Assert.True(side * (mappedFirst - first) > 0);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 1)]
    public void DisabledFisheyeLeavesAllCoordinatesUnchanged(double intensity, double maxScale)
    {
        foreach (double x in new double[] { -400, -128, -32, 0, 32, 128, 400 })
            Assert.Equal(x, Map(x, 0, 64, maxScale, intensity), 12);
    }

    private static double Map(double x, double center, double baseSize, double maxScale, double intensity)
    {
        return new AuroraMotion.Lens(center, baseSize, (maxScale - 1) * intensity).Map(x);
    }
}
