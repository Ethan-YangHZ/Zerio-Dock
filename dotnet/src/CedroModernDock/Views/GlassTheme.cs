using Avalonia;
using Avalonia.Media;

namespace CedroModernDock.Views;

internal static class GlassTheme
{
    public static IBrush LaunchpadBrush => Gradient("#B9F1FCFF", "#B7F8FDFF");
    public static IBrush LaunchpadFallback { get; } = new SolidColorBrush(Color.Parse("#FFE4F4FC"));
    public static BoxShadows LaunchpadShadow { get; } = new(
        new BoxShadow { Color = Color.Parse("#400A2032"), Blur = 23, OffsetY = 6, Spread = -3 });
    public static IBrush SurfaceBrush(int transparency, bool aurora = false)
    {
        byte alpha=(byte)Math.Round(255*(1-Math.Clamp(transparency,0,100)/100d));
        return new LinearGradientBrush
        {
            StartPoint=new RelativePoint(0,0,RelativeUnit.Relative),EndPoint=new RelativePoint(1,1,RelativeUnit.Relative),
            GradientStops = aurora
                ? new GradientStops
                {
                    new(Color.FromArgb((byte)(alpha * .74), 247, 250, 252), 0),
                    new(Color.FromArgb((byte)(alpha * .42), 218, 226, 228), 0.46),
                    new(Color.FromArgb((byte)(alpha * .56), 230, 236, 239), 1)
                }
                : new GradientStops { new(Color.FromArgb(alpha,41,57,78),0),new(Color.FromArgb(alpha,28,41,60),1) }
        };
    }
    public static IBrush FallbackBrush { get; } = new SolidColorBrush(Color.Parse("#F0283548"));
    public static IBrush AuroraFallbackBrush { get; } = new SolidColorBrush(Color.Parse("#D6979EA3"));
    public static IBrush AuroraIndicatorBrush { get; } = new SolidColorBrush(Color.Parse("#D2111216"));
    public static IBrush AuroraEdgeBrush => Gradient("#55FFFFFF", "#40FFFFFF");
    public static IBrush EdgeBrush => Gradient("#A8E6F1FF", "#285B789C");
    public static BoxShadows Shadow { get; } = new(
        new BoxShadow { Color = Color.Parse("#500A1324"), Blur = 18, OffsetY = 5, Spread = -4 },
        new[] { new BoxShadow { Color = Color.Parse("#70DCEBFF"), IsInset = true, Spread = 1 } });
    public static BoxShadows AuroraShadow { get; } = new(
        new BoxShadow { Color = Color.Parse("#39061117"), Blur = 16, OffsetY = 5, Spread = -3 },
        new[] { new BoxShadow { Color = Color.Parse("#24FFFFFF"), IsInset = true, Spread = 1 } });

    private static LinearGradientBrush Gradient(string top, string bottom) => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops = new GradientStops { new(Color.Parse(top), 0), new(Color.Parse(bottom), 1) }
    };
}
