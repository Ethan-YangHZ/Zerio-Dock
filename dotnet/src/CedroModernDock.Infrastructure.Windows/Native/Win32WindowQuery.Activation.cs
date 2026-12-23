using System.Runtime.InteropServices;
namespace CedroModernDock.Infrastructure.Windows.Native;
public static partial class Win32WindowQuery
{
    private static void ActivateTaskbarWindow(IntPtr owner)
    {
        if(owner==IntPtr.Zero||!User32.IsWindow(owner)||!User32.IsWindowVisible(owner))return;
        try { WindowActivationPermission.Check(owner); }
        catch (UnauthorizedAccessException) when (string.Equals(GetProcessPath(owner),
            Path.Combine(Environment.SystemDirectory, "Taskmgr.exe"), StringComparison.OrdinalIgnoreCase))
        {
            // The elevated Task Manager can reactivate its own existing window.
            // Ask the shell to open the system entry, never a path supplied by the target.
            using var request = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                Path.Combine(Environment.SystemDirectory, "Taskmgr.exe")) { UseShellExecute = true });
            return;
        }
        var candidates=new List<OwnedActivationWindow>();
        if(!IsWindowEnabled(owner))
            User32.EnumWindows((window,_)=>
            {
                candidates.Add(new(window,GetAncestor(window,3),User32.IsWindowVisible(window),IsWindowEnabled(window)));
                return true;
            },IntPtr.Zero);
        var target=OwnedWindowActivationPolicy.Select(owner,IsWindowEnabled(owner),GetLastActivePopup(owner),candidates);
        if(IsIconic(owner))ShowWindowAsync(owner,Win32Constants.SW_RESTORE);
        if(target!=owner&&User32.IsWindow(target)&&User32.IsWindowVisible(target))
        {
            if(IsIconic(target))ShowWindowAsync(target,Win32Constants.SW_RESTORE);
            // A modal created while its owner is minimized can inherit (-32000,-32000).
            // Move only a verified owned dialog that is completely outside all displays.
            if(ActivationGetWindowRect(target,out var rect)&&MonitorFromRect(ref rect,0)==IntPtr.Zero)
            {
                var info=new ActivationMonitorInfo{Size=Marshal.SizeOf<ActivationMonitorInfo>()};
                if(ActivationGetMonitorInfo(MonitorFromWindow(owner,2),ref info))
                {
                    int x=info.Work.Left+Math.Max(0,(info.Work.Right-info.Work.Left-(rect.Right-rect.Left))/2);
                    int y=info.Work.Top+Math.Max(0,(info.Work.Bottom-info.Work.Top-(rect.Bottom-rect.Top))/2);
                    User32.SetWindowPos(target,IntPtr.Zero,x,y,0,0,0x0001|0x0004|0x0010|0x4000);
                }
            }
        }
        // These APIs post to foreign message queues; do not block or force-enable a modal owner.
        User32.SetForegroundWindow(target);
    }
    [StructLayout(LayoutKind.Sequential)]private struct ActivationMonitorInfo{public int Size;public RECT Monitor;public RECT Work;public uint Flags;}
    [DllImport("user32.dll")]private static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32.dll")]private static extern IntPtr GetLastActivePopup(IntPtr window);
    [DllImport("user32.dll",EntryPoint="GetWindowRect")]private static extern bool ActivationGetWindowRect(IntPtr window,out RECT rect);
    [DllImport("user32.dll")]private static extern IntPtr MonitorFromRect(ref RECT rect,uint flags);
    [DllImport("user32.dll")]private static extern IntPtr MonitorFromWindow(IntPtr window,uint flags);
    [DllImport("user32.dll",EntryPoint="GetMonitorInfoW")]private static extern bool ActivationGetMonitorInfo(IntPtr monitor,ref ActivationMonitorInfo info);
}
