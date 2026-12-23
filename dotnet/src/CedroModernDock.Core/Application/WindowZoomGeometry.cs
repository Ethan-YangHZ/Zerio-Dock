namespace CedroModernDock.Core.Application;

/// <summary>Physical screen pixels, including negative multi-monitor coordinates.</summary>
public readonly record struct WindowZoomRect(int X,int Y,int Width,int Height);
public static class WindowZoomGeometry
{
    public static WindowZoomRect Frame(WindowZoomRect from,WindowZoomRect to,double progress)
    {
        double t=Math.Clamp(progress,0,1);t=t*t*(3-2*t);
        int Mix(int a,int b)=>(int)Math.Round(a+(b-a)*t);
        return new(Mix(from.X,to.X),Mix(from.Y,to.Y),Math.Max(1,Mix(from.Width,to.Width)),Math.Max(1,Mix(from.Height,to.Height)));
    }
}