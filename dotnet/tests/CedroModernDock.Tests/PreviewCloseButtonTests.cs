using CedroModernDock.Infrastructure.Windows.Native;
namespace CedroModernDock.Tests;
public class PreviewCloseButtonTests
{
    [Theory]
    [InlineData(1,32)] [InlineData(1.25,40)] [InlineData(1.5,48)] [InlineData(2,64)]
    public void CloseHitAreaScalesWithDisplay(double scale, int pixels)
        => Assert.Equal(pixels, PreviewCloseButtonWindow.PixelSizeForScaling(scale));
    [Fact]
    public void HiddenNativeCloseButtonUsesEntireScaledHitArea()
    {
        using var button = new PreviewCloseButtonWindow(100, 200, 1.5);
        Assert.Equal((100, 200, 48, 48), button.ScreenRect);
        Assert.True(button.ContainsPoint(147, 247));
        Assert.False(button.ContainsPoint(148, 248));
    }
}