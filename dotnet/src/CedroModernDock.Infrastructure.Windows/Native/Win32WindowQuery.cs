using System.Runtime.InteropServices;
using System.Text;
using System.IO;

namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>
/// Direct port of the original Java NativeWindowUtils.
/// Enumerates open top-level windows matching a given executable path,
/// and activates (restores + foregrounds) a specific window.
/// </summary>
public static partial class Win32WindowQuery
{
    /// <summary>Minimal info required to activate and label a window.</summary>
    public sealed record WindowInfo(IntPtr Handle, string Title);

    /// <summary>Taskbar-visible window with its owning executable path.</summary>
    public sealed record RunningWindowInfo(IntPtr Handle, string Title, string ExecutablePath);

    // For UWP/AppX apps the visible top-level window is an ApplicationFrameHost
    // frame whose real app exe is found in a child CoreWindow. When the app is
    // minimized Windows reparents that child away, so the lookup fails and the
    // entry would flip to ApplicationFrameHost.exe (losing its label and icon).
    // Cache the resolved app exe per frame HWND so it stays stable across
    // minimize/restore; entries are pruned when the frame window goes away.
    private static readonly Dictionary<IntPtr, string> _frameAppExeCache = new();

    /// <summary>
    /// Enumerates all visible top-level windows that would appear in the Windows
    /// taskbar, returning each with its owning executable path. Mirrors the
    /// taskbar's own filter: visible, titled, not a tool window, and either an
    /// app window or unowned. Excludes cloaked (Win+D hidden) windows.
    /// </summary>
    private static readonly object QueryLock = new();
    public static List<RunningWindowInfo> GetTaskbarWindows()
    {
        lock (QueryLock) return GetTaskbarWindowsCore();
    }
    private static List<RunningWindowInfo> GetTaskbarWindowsCore()
    {
        var windows = new List<RunningWindowInfo>();

        // Prune cached UWP frame→app mappings for frames that no longer exist.
        foreach (var handle in _frameAppExeCache.Keys.ToList())
        {
            if (!User32.IsWindow(handle))
                _frameAppExeCache.Remove(handle);
        }

        User32.EnumWindows((hWnd, _) =>
        {
            if (TryGetTaskbarWindow(hWnd, out var info))
                windows.Add(info!);
            return true;
        }, IntPtr.Zero);

        return windows;
    }

    private static bool TryGetTaskbarWindow(IntPtr hWnd, out RunningWindowInfo? info)
    {
        info = null;

        if (!User32.IsWindowVisible(hWnd))
            return false;

        // Skip cloaked windows (hidden by Win+D / minimized to taskbar).
        if (DwmThumbnailInterop.IsCloaked(hWnd) && !IsIconic(hWnd))
            return false;

        // Skip the desktop window ("Program Manager", class Progman) and other
        // explorer-owned shell surfaces that never appear in the real taskbar.
        if (IsProgman(hWnd))
            return false;

        int exStyle = User32.GetWindowLongPtr(hWnd, Win32Constants.GWL_EXSTYLE).ToInt32();
        if ((exStyle & Win32Constants.WS_EX_TOOLWINDOW) != 0)
            return false;

        // Taskbar apps: either explicitly an app window or an unowned window.
        IntPtr owner = User32.GetWindow(hWnd, Win32Constants.GW_OWNER);
        if ((exStyle & Win32Constants.WS_EX_APPWINDOW) == 0 && owner != IntPtr.Zero)
            return false;

        var titleBuilder = new StringBuilder(1024);
        User32.GetWindowText(hWnd, titleBuilder, 1024);
        string title = titleBuilder.ToString().Trim();
        if (string.IsNullOrEmpty(title))
            return false;

        string? executablePath = GetProcessPath(hWnd);
        if (string.IsNullOrEmpty(executablePath))
            return false;

        // UWP/AppX apps: the visible window belongs to ApplicationFrameHost,
        // but the actual app runs in a child CoreWindow. Use the child's
        // executable so the dock groups, labels and icons it as the real app.
        if (string.Equals(System.IO.Path.GetFileName(executablePath),
                "ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
        {
            string? appPath = GetChildProcessExePath(hWnd, executablePath);
            if (!string.IsNullOrEmpty(appPath))
            {
                _frameAppExeCache[hWnd] = appPath;
                executablePath = appPath;
            }
            else if (_frameAppExeCache.TryGetValue(hWnd, out string? cached))
            {
                // Minimized frames lose their CoreWindow child, so fall back to
                // the previously resolved app to keep label/icon stable.
                executablePath = cached;
            }
        }

        info = new RunningWindowInfo(hWnd, title, executablePath);
        return true;
    }

    /// <summary>
    /// Finds the first child window running a different executable than the
    /// frame host — for UWP apps that is the CoreWindow hosting the app UI.
    /// </summary>
    private static string? GetChildProcessExePath(IntPtr hWnd, string framePath)
    {
        string? result = null;
        User32.EnumChildWindows(hWnd, (child, _) =>
        {
            string? path = GetProcessPath(child);
            if (!string.IsNullOrEmpty(path) &&
                !string.Equals(path, framePath, StringComparison.OrdinalIgnoreCase))
            {
                result = path;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return result;
    }

    private static string? GetProcessPath(IntPtr hWnd)
    {
        User32.GetWindowThreadProcessId(hWnd, out uint pid);
        if (pid == 0) return null;

        IntPtr process = Kernel32.OpenProcess(
            Win32Constants.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (process == IntPtr.Zero) return null;

        try
        {
            return Kernel32.ReadProcessPath(process) is { } path ? NormalizePath(path) : null;
        }
        finally
        {
            Kernel32.CloseHandle(process);
        }
    }

    /// <summary>
    /// Returns all visible top-level windows whose owning process image path
    /// matches <paramref name="executablePath"/>.
    /// </summary>
    public static List<WindowInfo> GetOpenWindows(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath)) return new();
        return GetTaskbarWindows().Where(w => IsSameExecutable(w.ExecutablePath, executablePath))
            .Select(w => new WindowInfo(w.Handle, w.Title)).ToList();
    }
    /// <summary>
    /// For UWP/AppX apps the visible top-level window belongs to
    /// ApplicationFrameHost, while the CoreWindow matching the app's exe is
    /// cloaked by the shell. A cloaked window cannot be shown or activated, so
    /// the preview/activation target is resolved to the ApplicationFrameHost
    /// frame that hosts the same titled window.
    /// </summary>
    private static IntPtr ResolveOpenWindow(IntPtr hWnd, string title)
    {
        IntPtr frame = FindFrameWithTitle(title);
        if (frame != IntPtr.Zero)
            return frame;
        return hWnd;
    }

    /// <summary>Finds a visible, non-cloaked ApplicationFrameHost frame with the given title.</summary>
    private static IntPtr FindFrameWithTitle(string title)
    {
        IntPtr result = IntPtr.Zero;
        if (string.IsNullOrEmpty(title))
            return result;

        User32.EnumWindows((hWnd, _) =>
        {
            if (!User32.IsWindowVisible(hWnd) || DwmThumbnailInterop.IsCloaked(hWnd))
                return true;

            int exStyle = User32.GetWindowLongPtr(hWnd, Win32Constants.GWL_EXSTYLE).ToInt32();
            if ((exStyle & Win32Constants.WS_EX_TOOLWINDOW) != 0)
                return true;

            string? path = GetProcessPath(hWnd);
            if (!string.Equals(System.IO.Path.GetFileName(path),
                    "ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
                return true;

            var titleBuilder = new StringBuilder(1024);
            User32.GetWindowText(hWnd, titleBuilder, 1024);
            if (string.Equals(titleBuilder.ToString().Trim(), title, StringComparison.OrdinalIgnoreCase))
            {
                result = hWnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);

        return result;
    }

    private static bool IsProgman(IntPtr hWnd)
    {
        var classNameBuilder = new StringBuilder(256);
        User32.GetClassName(hWnd, classNameBuilder, 256);
        return string.Equals(classNameBuilder.ToString().Trim(),
            "Progman", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Restores the window if minimized and brings it to the foreground.</summary>
    public static void ActivateWindow(IntPtr hwnd) => ActivateTaskbarWindow(hwnd);

    /// <summary>
    /// Asks the window to close by posting WM_CLOSE (the same message the
    /// taskbar sends), giving the app a chance to prompt before closing.
    /// </summary>
    public static void CloseWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return;
        User32.PostMessage(hwnd, (uint)Win32Constants.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }

    public static IntPtr GetForegroundWindow() => NativeGetForegroundWindow();
    /// <summary>Owned dialogs belong to their taskbar owner; explicit app windows stay independent.</summary>
    public static IntPtr GetForegroundTaskbarWindow()=>TaskbarOwner(GetForegroundWindow());
    public static IntPtr TaskbarOwner(IntPtr hwnd)
    {
        if(hwnd==IntPtr.Zero)return hwnd;
        if((User32.GetWindowLongPtr(hwnd,Win32Constants.GWL_EXSTYLE).ToInt64() & Win32Constants.WS_EX_APPWINDOW)!=0)return hwnd;
        var owner=GetAncestor(hwnd,3 /* GA_ROOTOWNER */);
        return owner!=IntPtr.Zero?owner:hwnd;
    }
    [DllImport("user32.dll")]private static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
    public static bool IsMinimized(IntPtr hwnd) => hwnd != IntPtr.Zero && User32.IsWindow(hwnd) && IsIconic(hwnd);
    public static void MinimizeWindow(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero && User32.IsWindow(hwnd)) ShowWindowAsync(hwnd, 6 /* SW_MINIMIZE */);
    }

    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")]
    private static extern IntPtr NativeGetForegroundWindow();
    private static bool IsWindowFromExecutable(IntPtr hWnd, string targetPath)
    {
        User32.GetWindowThreadProcessId(hWnd, out uint pid);

        IntPtr process = Kernel32.OpenProcess(
            Win32Constants.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);

        if (process == IntPtr.Zero)
            return false;

        try
        {
            return Kernel32.ReadProcessPath(process) is { } path &&
                IsSameExecutable(NormalizePath(path), targetPath);
        }
        finally
        {
            Kernel32.CloseHandle(process);
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindowAsync(IntPtr hwnd, int command);
    private static bool IsSameExecutable(string processPath, string targetPath)
        => CedroModernDock.Core.Application.ApplicationIdentity.Matches(processPath, targetPath);

    private static string NormalizePath(string path)
    {
        path = Path.GetFullPath(path).Trim();
        // Strip Windows extended-length path prefix if present.
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
            path = path[4..];
        return path;
    }
}
