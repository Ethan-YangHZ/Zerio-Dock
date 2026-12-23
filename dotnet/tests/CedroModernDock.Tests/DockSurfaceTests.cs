using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using CedroModernDock.Views;
using Avalonia.Media;
namespace CedroModernDock.Tests;
public class DockSurfaceTests
{
    [AvaloniaFact]
    public void GlassThemeAddsAnEdgeAndShadowWithoutResizingOrBlurringTheAnimationPadding()
    {
        var window = new MainWindow();
        window.Show();
        var bar = window.FindControl<Border>("DockBar")!;
        var radius = bar.CornerRadius;
        using var glass = new GlassSurface(window, bar);
        glass.SetEnabled(true);
        Assert.True(glass.IsEnabled);
        Assert.NotNull(bar.BorderBrush);
        Assert.NotEqual(default(BoxShadows), bar.BoxShadow);
        Assert.Equal(radius, bar.CornerRadius);
        Assert.Equal(new[] { WindowTransparencyLevel.Transparent }, window.TransparencyLevelHint);
        Assert.Equal(Brushes.Transparent, window.Background);
        glass.SetEnabled(false);
        Assert.False(glass.IsEnabled);
        Assert.Equal(default(BoxShadows), bar.BoxShadow);
        window.Close();
    }
    [AvaloniaFact]
    public void DockAnimationPaddingHasNoAcrylicBackdrop()
    {
        var window = new MainWindow();
        window.Show();
        Assert.Equal(new[]{WindowTransparencyLevel.Transparent}, window.TransparencyLevelHint);
        Assert.Empty(window.GetVisualDescendants().OfType<ExperimentalAcrylicBorder>());
        Assert.NotNull(window.FindControl<Border>("DockBar"));
        window.Close();
    }
}
