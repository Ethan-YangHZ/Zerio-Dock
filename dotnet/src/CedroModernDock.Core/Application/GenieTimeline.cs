namespace CedroModernDock.Core.Application;

/// <summary>Linear window clock with Aurora slot timing for the Dock layout.</summary>
public sealed class GenieTimeline(double progress,bool minimize,double duration)
{
    public double Progress {get;private set;}=Math.Clamp(progress,0,1);
    public bool Minimize {get;private set;}=minimize;
    private double _layoutStart=Math.Clamp(progress,0,1);
    public double Duration {get;}=Math.Clamp(duration,200,1500);
    public bool Complete=>Minimize?Progress>=1:Progress<=0;
    public double SheetProgress=>Progress;
    public double LayoutProgress
    {
        get
        {
            double elapsed=Math.Clamp(Math.Abs(Progress-_layoutStart)/Math.Max(.0001,Math.Abs((Minimize?1:0)-_layoutStart)),0,1);
            return AuroraMotion.Slot(elapsed, Minimize);
        }
    }
    public void Reverse(bool minimize){if(Minimize==minimize)return;Minimize=minimize;_layoutStart=Progress;}
    public void Advance(double elapsedMilliseconds)=>Progress=Math.Clamp(Progress+(Minimize?1:-1)*Math.Max(0,elapsedMilliseconds)/Duration,0,1);
}