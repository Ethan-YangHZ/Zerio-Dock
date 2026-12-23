using CedroModernDock.Core.Domain;

namespace CedroModernDock.Core.Application;

public partial class WindowPreviewService
{
    // Accessed on the Dock UI thread only. Both maps are bounded by live HWNDs.
    private readonly Dictionary<IntPtr, long> _minimizedAt = new();
    private readonly Dictionary<IntPtr, int> _hiddenOrder = new();
    private long _sequence;

    public void ObserveApplicationWindows(IReadOnlyList<RunningWindowInfo> snapshot)
    {
        var minimized = snapshot.Where(w => w.IsMinimized).Select(w => w.Handle).ToHashSet();
        foreach (var handle in _minimizedAt.Keys.Where(h => !minimized.Contains(h)).ToArray())
        {
            _minimizedAt.Remove(handle);
            _hiddenOrder.Remove(handle);
        }
        // Windows already minimized at startup have no observable chronology.
        // Tie simultaneous discoveries and keep taskbar order as the fallback.
        long stamp = ++_sequence;
        foreach (var handle in minimized) _minimizedAt.TryAdd(handle, stamp);
        if (_hiddenOrder.Count > 0)
        {
            var live = snapshot.Select(w => w.Handle).ToHashSet();
            foreach (var handle in _hiddenOrder.Keys.Where(h => !live.Contains(h)).ToArray())
                _hiddenOrder.Remove(handle);
        }
    }

    public bool IsHiddenByDock(IntPtr handle) => _hiddenOrder.ContainsKey(handle);
    public void HideApplication(IReadOnlyList<WindowInfo> windows)
    {
        if (_windowQueryGateway is not IWindowStateGateway state) return;
        // Keep unrelated hidden helper HWNDs untouched. Windows still permits
        // taskbar recovery if Dock exits before the group is shown again.
        for (int i = windows.Count - 1; i >= 0; --i)
        {
            var window = windows[i];
            if (state.IsMinimized(window)) continue;
            state.Minimize(window);
            _hiddenOrder[window.Handle] = i;
        }
    }

    public bool ActivateApplication(IReadOnlyList<WindowInfo> windows, IntPtr foreground,
        Action<WindowInfo, bool, Action>? transition = null)
    {
        if (windows.Count == 0) return false;
        var state = _windowQueryGateway as IWindowStateGateway;
        // Count all windows, including minimized siblings. A group with one
        // visible member still follows the group activation rules below.
        if (windows.Count == 1 && state != null && windows[0].Handle == foreground &&
            !IsHiddenByDock(windows[0].Handle))
        {
            Toggle(windows[0], foreground, transition);
            return true;
        }
        bool Minimized(WindowInfo w) => state?.IsMinimized(w) ?? _minimizedAt.ContainsKey(w.Handle);
        var hidden = windows.Where(w => IsHiddenByDock(w.Handle))
            .OrderBy(w => _hiddenOrder[w.Handle]).ToArray();
        var visible = windows.Where(w => !Minimized(w)).OrderByDescending(w => w.Handle == foreground).ToList();
        if (hidden.Length > 0)
        {
            // Reopen only the windows hidden together, leaving earlier minima alone.
            foreach (var member in hidden.Reverse())
            {
                if (Minimized(member)) Activate(member);
                _hiddenOrder.Remove(member.Handle);
            }
            if (visible.Count == 0) return true;
        }
        if (visible.Count > 0)
        {
            if (visible.Count > 1 || visible[0].Handle != foreground)
                _windowQueryGateway.ActivateGroup(visible);
            return true;
        }

        var latest = windows.MaxBy(w => _minimizedAt.GetValueOrDefault(w.Handle))!;
        int applied = 0;
        void Apply() { if (Interlocked.Exchange(ref applied, 1) == 0) Activate(latest); }
        if (transition == null) Apply(); else transition(latest, false, Apply);
        return true;
    }
}
