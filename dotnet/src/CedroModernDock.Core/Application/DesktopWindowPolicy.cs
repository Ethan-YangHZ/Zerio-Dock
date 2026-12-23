namespace CedroModernDock.Core.Application;
public readonly record struct DesktopWindowFacts(bool Visible,bool Minimized,bool Cloaked,bool OwnProcess,bool ToolWindow,bool ShellWindow,bool HasTitle,ScreenBounds Bounds);
public static class DesktopWindowPolicy
{
    public static bool OccupiesMonitor(DesktopWindowFacts window,ScreenBounds monitor)
    {
        if(!window.Visible||window.Minimized||window.Cloaked||window.OwnProcess||window.ToolWindow||window.ShellWindow||!window.HasTitle)return false;
        var overlap=DockAutoHideGeometry.Intersection(window.Bounds,monitor);
        return overlap.Width>1&&overlap.Height>1;
    }
}