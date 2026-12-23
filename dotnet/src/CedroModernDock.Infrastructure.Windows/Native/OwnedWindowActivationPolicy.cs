namespace CedroModernDock.Infrastructure.Windows.Native;
public sealed record OwnedActivationWindow(IntPtr Handle,IntPtr RootOwner,bool Visible,bool Enabled);
public static class OwnedWindowActivationPolicy
{
    public static IntPtr Select(IntPtr owner,bool enabled,IntPtr lastActive,IEnumerable<OwnedActivationWindow> windows)
    {
        if(enabled)return owner;
        var candidates=windows.Where(w=>w.Handle!=owner&&w.RootOwner==owner&&w.Visible&&w.Enabled).ToArray();
        return candidates.FirstOrDefault(w=>w.Handle==lastActive)?.Handle??candidates.FirstOrDefault()?.Handle??owner;
    }
}
