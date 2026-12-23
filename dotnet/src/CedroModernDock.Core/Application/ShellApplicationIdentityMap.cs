namespace CedroModernDock.Core.Application;

/// <summary>Explicit Shell IDs remain identities even when applications share an executable.</summary>
public sealed class ShellApplicationIdentityMap
{
    public const string AppIdPrefix = "shell-app-id:";
    private readonly object _gate = new();
    private readonly Dictionary<string, (string? Target, string? AppId)> _shortcuts = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string[]> _windowIdsByPath = new(StringComparer.OrdinalIgnoreCase);
    public static string Key(string appId) => AppIdPrefix + appId.Trim();
    public void RegisterShortcut(string source, string? target, string? appId)
    {
        source = ApplicationIdentity.Normalize(source);
        lock (_gate)
        {
            if (_shortcuts.Count >= 512 && !_shortcuts.ContainsKey(source)) _shortcuts.Clear();
            _shortcuts[source] = (string.IsNullOrWhiteSpace(target) ? null : ApplicationIdentity.Normalize(target),
                string.IsNullOrWhiteSpace(appId) ? null : appId.Trim());
        }
    }
    public void UpdateWindows(IEnumerable<(string Executable, string? AppId)> windows)
    {
        var ids = windows.Where(window => !string.IsNullOrWhiteSpace(window.AppId))
            .GroupBy(window => ApplicationIdentity.Normalize(window.Executable), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Select(window => window.AppId!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), StringComparer.OrdinalIgnoreCase);
        lock (_gate) _windowIdsByPath = ids;
    }
    public bool TryResolve(string path, out string? identity)
    {
        string normalized = ApplicationIdentity.Normalize(path);
        identity = null;
        lock (_gate)
        {
            if (normalized.StartsWith(AppIdPrefix, StringComparison.OrdinalIgnoreCase))
            { identity = Key(normalized[AppIdPrefix.Length..]); return true; }
            if (_shortcuts.TryGetValue(normalized, out var source) && source.AppId != null)
            { identity = Key(source.AppId); return true; }
            if (_windowIdsByPath.TryGetValue(normalized, out var ids))
            { if (ids.Length != 1) return false; identity = Key(ids[0]); return true; }
            // A broker must not inherit an application's identity from one shortcut.
            if (IsBroker(normalized)) return false;
            var targets = _shortcuts.Values.Where(shortcut => shortcut.AppId != null && ApplicationIdentity.Matches(shortcut.Target, normalized))
                .Select(shortcut => shortcut.AppId!).Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
            if (targets.Length != 1) return false;
            identity = Key(targets[0]);
            return true;
        }
    }
    public bool HasExplicitIdentity(string path)
    {
        string normalized = ApplicationIdentity.Normalize(path);
        lock (_gate) return _windowIdsByPath.ContainsKey(normalized)
            || _shortcuts.TryGetValue(normalized, out var source) && source.AppId != null
            || _shortcuts.Values.Any(shortcut => shortcut.AppId != null && ApplicationIdentity.Matches(shortcut.Target, normalized));
    }
    public static bool IsBroker(string path) => new[] { "explorer.exe", "rundll32.exe", "cmd.exe", "powershell.exe", "msiexec.exe", "Update.exe", "ApplicationFrameHost.exe" }
        .Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);
}
