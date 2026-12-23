namespace CedroModernDock.Tests;

using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;

public class DockPositioningServiceTest
{
    // A monitor to the left and above the primary display, with a 40 px taskbar.
    private static readonly ScreenBounds SecondaryWorkArea = new(-1920, -1080, 1920, 1040);

    public static IEnumerable<object[]> ScaledAnchorCases()
    {
        // Expected coordinates are device pixels for a 320 x 80 DIP dock.
        var examples = new[]
        {
            (Scale: 1.0, Left: -1908.0, CenterX: -1120.0, Right: -348.0,
                Top: -1062.0, CenterY: -600.0, Bottom: -154.0),
            (Scale: 1.25, Left: -1905.0, CenterX: -1160.0, Right: -435.0,
                Top: -1058.0, CenterY: -610.0, Bottom: -183.0),
            (Scale: 1.5, Left: -1902.0, CenterX: -1200.0, Right: -522.0,
                Top: -1053.0, CenterY: -620.0, Bottom: -211.0),
            (Scale: 2.0, Left: -1896.0, CenterX: -1280.0, Right: -696.0,
                Top: -1044.0, CenterY: -640.0, Bottom: -268.0)
        };
        foreach (var example in examples)
        {
            var horizontal = new[]
            {
                (DockHorizontalAnchor.LEFT, example.Left),
                (DockHorizontalAnchor.MIDDLE, example.CenterX),
                (DockHorizontalAnchor.RIGHT, example.Right)
            };
            var vertical = new[]
            {
                (DockVerticalAnchor.TOP, example.Top),
                (DockVerticalAnchor.MIDDLE, example.CenterY),
                (DockVerticalAnchor.DOWN, example.Bottom)
            };
            foreach (var (horizontalAnchor, expectedX) in horizontal)
                foreach (var (verticalAnchor, expectedY) in vertical)
                    yield return new object[]
                    {
                        example.Scale, horizontalAnchor, verticalAnchor, expectedX, expectedY
                    };
        }
    }

    [Theory]
    [MemberData(nameof(ScaledAnchorCases))]
    public void StaticAnchorsUseScaledLayoutAndMarginsOnTargetMonitor(
        double scaling, DockHorizontalAnchor horizontal, DockVerticalAnchor vertical,
        double expectedX, double expectedY)
    {
        var (service, model) = CreateService();
        model.HorizontalAnchor = horizontal;
        model.VerticalAnchor = vertical;
        model.LeftSpacing = 12;
        model.RightSpacing = 28;
        model.TopSpacing = 18;
        model.BottomSpacing = 34;

        var position = service.ResolvePosition(320, 80, SecondaryWorkArea, scaling);

        Assert.Equal((expectedX, expectedY), position);
    }

    [Theory]
    [InlineData(600, 830)] // Original measured layout.
    [InlineData(640, 800)] // One app added.
    [InlineData(800, 680)] // Several apps added.
    [InlineData(560, 860)] // One app removed.
    [InlineData(400, 980)] // Several apps removed, or icon size reduced.
    public void CenterTracksChangedMeasuredWidth(double measuredWidth, double expectedX)
    {
        var (service, _) = CreateService();
        var workArea = new ScreenBounds(0, 0, 2560, 1392);

        var position = service.ResolvePosition(measuredWidth, 80, workArea, 1.5);

        Assert.Equal((expectedX, 30.0), position);
    }

    [Fact]
    public void ExplicitWorkingAreaTakesPrecedenceOverPrimaryScreen()
    {
        var (service, _) = CreateService();
        var target = new ScreenBounds(120, 48, 2560, 1392);

        var position = service.ResolvePosition(400, 80, target, 1.5);

        Assert.Equal((1100.0, 78.0), position);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void DynamicPositionRemainsInSavedDevicePixels(double scaling)
    {
        var (service, model) = CreateService();
        model.PositioningMode = DockPositioningMode.DYNAMIC;
        model.SetDockPosition(718.5, -28.5);

        var position = service.ResolvePosition(320, 80, SecondaryWorkArea, scaling);

        Assert.Equal((719.0, -29.0), position);
    }

    [Fact]
    public void LegacyOverloadUsesPrimaryScreenAtUnitScale()
    {
        var (service, _) = CreateService();

        Assert.Equal((800.0, 20.0), service.ResolvePosition(320, 80));
    }

    [Fact]
    public void RepeatedResolutionDoesNotWritePositionOrConfiguration()
    {
        var repository = new InMemoryRepository();
        var model = repository.Model;
        model.SetDockPosition(123, 456);
        var service = new DockPositioningService(new DockService(repository));

        for (int i = 0; i < 5; i++)
            service.ResolvePosition(320, 80, SecondaryWorkArea, 1.5);

        Assert.Equal(0, repository.SaveCount);
        Assert.Equal(123.0, model.DockPositionX);
        Assert.Equal(456.0, model.DockPositionY);
    }

    private static (DockPositioningService Service, DockModel Model) CreateService()
    {
        var repository = new InMemoryRepository();
        var service = new DockPositioningService(new DockService(repository), new PrimaryScreenProvider());
        return (service, repository.Model);
    }

    private sealed class PrimaryScreenProvider : IScreenBoundsProvider
    {
        public ScreenBounds GetPrimaryScreenBounds() => new(0, 0, 1920, 1040);
    }

    private sealed class InMemoryRepository : IDockRepository
    {
        public DockModel Model { get; } = new();
        public int SaveCount { get; private set; }
        public DockModel Load() => Model;
        public void Save(DockModel model) => SaveCount++;
    }
}