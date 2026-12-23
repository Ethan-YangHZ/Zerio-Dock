using System.Reflection;
using Avalonia;
using CedroModernDock.Views;
namespace CedroModernDock.Tests;
public class DockBadgeSurfaceTests
{
    [Theory][InlineData(1.0)][InlineData(1.25)][InlineData(1.5)][InlineData(2.0)]
    public void PictureAndBadgeHaveSharedPixelEdgesDuringReflow(double scale)
    {
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        var mask = typeof(MainWindow).GetMethod("BadgePixelBounds", flags)!;
        var split = typeof(MainWindow).GetMethod("MinimizedThumbnailTiles", flags)!;
        for (int i=0;i<30;i++)
        {
            var logical = new Rect(18+i*.25,16.3,17.5,17.5);
            var bounds = (Rect)mask.Invoke(null,[logical,scale])!;
            var pixels = new Rect(0,0,Math.Round(35*scale),Math.Round(30*scale));
            var tiles = (Rect[])split.Invoke(null,[pixels,bounds])!;
            var kept = pixels.Intersect(bounds);
            Assert.InRange(tiles.Length,1,4);
            Assert.Equal(pixels.Width*pixels.Height-kept.Width*kept.Height,tiles.Sum(r=>r.Width*r.Height),6);
            foreach(var tile in tiles)
            {
                Assert.False(tile.Intersects(bounds));
                Assert.Equal(Math.Round(tile.Right), tile.Right);
                Assert.Equal(Math.Round(tile.Bottom), tile.Bottom);
            }
        }
    }
}
