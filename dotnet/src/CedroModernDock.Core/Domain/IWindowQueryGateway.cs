namespace CedroModernDock.Core.Domain;

using CedroModernDock.Core.Application;

/// <summary>
/// Port for querying open native windows (for running-app indicators
/// and window-preview popups). The WindowInfo record is shared so the
/// application layer never depends on Win32 HWND types directly.
/// </summary>
public interface IWindowQueryGateway
{
    string? ResolveExecutableIdentity(string? path)=>path;
    string? FindLaunchShortcut(string identity) => null;
    Task<IReadOnlyDictionary<string,string?>> PrepareExecutableIdentitiesAsync(IEnumerable<string> paths) =>
        Task.FromResult<IReadOnlyDictionary<string,string?>>(paths.Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(path=>path,path=>ResolveExecutableIdentity(path),StringComparer.OrdinalIgnoreCase));
    List<WindowInfo> FindOpenWindows(string? executablePath);
    /// <summary>Use the application's own restore entry, never show arbitrary hidden HWNDs.</summary>
    BackgroundApplicationRestoreResult RestoreBackgroundApplication(string? identity)=>BackgroundApplicationRestoreResult.NotRunning;
    List<RunningWindowInfo> FindTaskbarWindows();
    IReadOnlyList<RunningWindowInfo> FindBackgroundApplicationWindows(IEnumerable<string> candidates)=>Array.Empty<RunningWindowInfo>();
    IReadOnlyList<string> FindRunningExecutablePaths(IEnumerable<string> candidates)=>Array.Empty<string>();
    void Activate(WindowInfo windowInfo);

    // In front-to-back order. Native adapters can stack peers without focus changes.
    void ActivateGroup(IReadOnlyList<WindowInfo> visible)
    {
        for (int i = visible.Count - 1; i >= 0; --i) Activate(visible[i]);
    }
    void Close(WindowInfo windowInfo);
}

/// <summary>Minimal info required to activate and label a window.</summary>
public sealed record WindowInfo(IntPtr Handle, string Title);

/// <summary>Taskbar-visible window plus its owning executable path.</summary>
public sealed record RunningWindowInfo(IntPtr Handle, string Title, string ExecutablePath, string? ApplicationIdentity = null,
    bool IsMinimized = false, bool IsForeground = false);

/// <summary>Native state operations used for taskbar-style click toggling.</summary>
public interface IWindowStateGateway
{
    IntPtr GetForegroundWindow();
    bool IsMinimized(WindowInfo window);
    void Minimize(WindowInfo window);
}
/// <summary>Unavailable keeps an existing background process from being launched again.</summary>
public enum BackgroundApplicationRestoreResult { NotRunning, Restored, Unavailable }
