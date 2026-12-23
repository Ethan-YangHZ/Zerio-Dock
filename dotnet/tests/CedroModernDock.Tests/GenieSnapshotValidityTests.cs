using CedroModernDock.Core.Application;

namespace CedroModernDock.Tests;

public class GenieSnapshotValidityTests
{
    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)255)]
    public void UniformPlaceholderCapturesAreNotAnimated(byte shade)
    {
        var pixels = Enumerable.Repeat(shade, 128 * 96 * 4).ToArray();
        Assert.False(WindowGeniePixels.IsUsableFrame(pixels, 128, 96));
    }
    [Theory][InlineData((byte)0)][InlineData((byte)255)]
    public void RoundedCoverageDoesNotMakeAUniformPlaceholderLookLikeContent(byte shade)
    {
        var pixels=Enumerable.Repeat(shade,128*96*4).ToArray();
        WindowGeniePixels.PrepareOpaqueFrame(pixels,128,96,8);
        Assert.False(WindowGeniePixels.IsUsableFrame(pixels,128,96));
    }

    [Fact]
    public void AWhiteDocumentWithANarrowToolbarIsStillAUsableCapture()
    {
        const int width = 128, height = 96;
        var pixels = Enumerable.Repeat((byte)255, width * height * 4).ToArray();
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < width; x++)
                for (int channel = 0; channel < 3; channel++) pixels[(y * width + x) * 4 + channel] = 220;
        Assert.True(WindowGeniePixels.IsUsableFrame(pixels, width, height));
    }

    [Fact]
    public void AnIncompleteCaptureBufferIsRejected()
    {
        Assert.False(WindowGeniePixels.IsUsableFrame(new byte[127 * 96 * 4], 128, 96));
    }
}


