using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>Invoke an unambiguous application notification icon. Never show a
/// hidden application window, inject clicks, open a popup, or start an executable.</summary>
public static class WindowsTrayActivation
{
    public static bool NamesMatch(string iconName,string appName)
    {
        string icon=iconName.Split('\n')[0].Trim();
        string app=appName.Split('\n')[0].Trim();
        if(app.Length==0)return false;
        if(string.Equals(icon,app,StringComparison.OrdinalIgnoreCase))return true;
        return icon.StartsWith(app,StringComparison.OrdinalIgnoreCase)&&icon.Length>app.Length&&
            icon[app.Length] is ' ' or '(' or '（' or ':' or '：';
    }
    public static bool TryActivate(IEnumerable<string> applicationNames,CancellationToken cancellation)
    {
        var names=applicationNames.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var matches=new Dictionary<string,AutomationElement>();
        try
        {
            // Only inspect the taskbar/overflow providers, never the desktop tree.
            foreach(string windowClass in new[]{"Shell_TrayWnd","NotifyIconOverflowWindow","TopLevelWindowForOverflowXamlIsland"})
            {
                cancellation.ThrowIfCancellationRequested();
                IntPtr window=FindWindow(windowClass,null);if(window==IntPtr.Zero)continue;
                var root=AutomationElement.FromHandle(window);
                var icons=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,"NotifyItemIcon"));
                foreach(AutomationElement icon in icons)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if(!names.Any(name=>NamesMatch(icon.Current.Name,name)))continue;
                    matches.TryAdd(string.Join(".",icon.GetRuntimeId()),icon);
                }
            }
            cancellation.ThrowIfCancellationRequested();
            // Identical names in two installations/accounts are not interchangeable.
            if(matches.Count!=1)return false;
            var selected=matches.Values.Single();
            if(!selected.TryGetCurrentPattern(InvokePattern.Pattern,out var pattern))return false;
            cancellation.ThrowIfCancellationRequested();
            ((InvokePattern)pattern).Invoke();
            return true;
        }
        catch(Exception error) when(error is ElementNotAvailableException or InvalidOperationException or COMException or OperationCanceledException)
        {System.Diagnostics.Debug.WriteLine(error);return false;}
    }
    [DllImport("user32.dll",EntryPoint="FindWindowW",CharSet=CharSet.Unicode)]
    private static extern IntPtr FindWindow(string windowClass,string? title);
}
