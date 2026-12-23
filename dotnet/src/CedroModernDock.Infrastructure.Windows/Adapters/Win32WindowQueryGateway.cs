namespace CedroModernDock.Infrastructure.Windows.Adapters;

using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Infrastructure.Windows.Native;

/// <summary>Native window identities are prepared off the UI thread by the caller.</summary>
public class Win32WindowQueryGateway : IWindowQueryGateway, IWindowStateGateway
{
    private readonly TrustedLauncherIdentity _identities = new();
    private readonly ShellApplicationIdentityMap _shellIds = new();
    private readonly Func<string, ShellApplicationIds.ShortcutInfo> _readShortcut;
    private IReadOnlyDictionary<string, string> _runtimePaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private readonly object _shortcutGate = new();
    private readonly object _runtimeGate=new();
    private readonly Dictionary<(uint Id,long Created),string> _verifiedRuntimeParents=new();
    private readonly Dictionary<string, (long Stamp, long Length, ShellApplicationIds.ShortcutInfo Info)> _shortcutCache = new(StringComparer.OrdinalIgnoreCase);

    public Win32WindowQueryGateway(Func<string, ShellApplicationIds.ShortcutInfo>? readShortcut = null)
    { _readShortcut = readShortcut ?? ShellApplicationIds.ReadShortcut; }

    private ShellApplicationIds.ShortcutInfo Shortcut(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists) { _shellIds.RegisterShortcut(path, null, null); return new(null, null, false); }
        long stamp = file.LastWriteTimeUtc.Ticks, length = file.Length;
        ShellApplicationIds.ShortcutInfo? info;
        lock (_shortcutGate)
            info = _shortcutCache.TryGetValue(path, out var cached) && cached.Stamp == stamp && cached.Length == length ? cached.Info : null;
        if (info == null)
        {
            info = _readShortcut(path);
            // A transient Shell/IO failure must not disable identity until restart.
            if (info.Success)
                lock (_shortcutGate)
                {
                    if (_shortcutCache.Count >= 256) _shortcutCache.Clear();
                    _shortcutCache[path] = (stamp, length, info);
                }
        }
        // Link an explicit shortcut AppId to the verified active slot as well.
        // Keep the original path in ShortcutInfo for launching.
        var target = info.ExecutablePath;
        if (info.AppId != null && string.Equals(Path.GetFileName(target), "runtime-launcher.exe", StringComparison.OrdinalIgnoreCase))
            target = _identities.Resolve(target);
        _shellIds.RegisterShortcut(path, target, info.AppId);
        return info;
    }

    public string? ResolveExecutableIdentity(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return path;
        if(path.StartsWith(WindowsModuleIdentity.FolderPrefix,StringComparison.OrdinalIgnoreCase))return path;
        string normalized = ShellApplicationIds.NormalizeExecutablePath(path);
        if (Path.GetExtension(normalized).Equals(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            var source = Shortcut(normalized);
            if (_shellIds.TryResolve(normalized, out var identity)) return identity;
            return source.ExecutablePath != null ? ResolveExecutableIdentity(source.ExecutablePath) : normalized;
        }
        if (_shellIds.TryResolve(normalized, out var canonical)) return canonical;
        if (_shellIds.HasExplicitIdentity(normalized)) return normalized;
        var aliases = System.Threading.Volatile.Read(ref _runtimePaths);
        string runtime = aliases.TryGetValue(normalized, out var prepared) ? prepared : _identities.Resolve(normalized)!;
        // A verified launcher alias can still carry a shortcut's explicit identity.
        return _shellIds.TryResolve(runtime, out canonical) ? canonical : runtime;
    }

    public Task<IReadOnlyDictionary<string, string?>> PrepareExecutableIdentitiesAsync(IEnumerable<string> paths)
    {
        var snapshot = paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return Task.Run<IReadOnlyDictionary<string, string?>>(() =>
        {
            foreach (var source in snapshot.Where(path => Path.GetExtension(path).Equals(".lnk", StringComparison.OrdinalIgnoreCase)))
                Shortcut(ShellApplicationIds.NormalizeExecutablePath(source));
            return snapshot.ToDictionary(path => path, path => ResolveExecutableIdentity(path), StringComparer.OrdinalIgnoreCase);
        });
    }

    public List<WindowInfo> FindOpenWindows(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath)) return new();
        var snapshot = FindTaskbarWindows();
        string? identity = ResolveExecutableIdentity(executablePath);
        return snapshot.Where(window => ApplicationIdentity.Matches(window.ApplicationIdentity ?? ResolveExecutableIdentity(window.ExecutablePath), identity))
            .Select(window => new WindowInfo(window.Handle, window.Title)).ToList();
    }

    public IReadOnlyList<RunningWindowInfo> FindBackgroundApplicationWindows(IEnumerable<string> candidates)
    {
        var paths=candidates.Where(Path.IsPathFullyQualified).Where(path=>!ShellApplicationIdentityMap.IsBroker(path))
            .Select(ApplicationIdentity.Normalize).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(paths.Count==0)return Array.Empty<RunningWindowInfo>();
        return Win32WindowQuery.GetHiddenMainWindows()
            .Where(window=>paths.Contains(ApplicationIdentity.Normalize(window.ExecutablePath)))
            .Select(window=>new RunningWindowInfo(window.Handle,window.Title,window.ExecutablePath,
                ShellApplicationIds.ReadWindowId(window.Handle,window.ExecutablePath) is {} id?ShellApplicationIdentityMap.Key(id):null))
            .ToArray();
    }

    private readonly object _restoreGate=new();
    public IReadOnlyList<string> FindRunningExecutablePaths(IEnumerable<string> candidates)
    {
        var paths=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
        var aliases=System.Threading.Volatile.Read(ref _runtimePaths);
        foreach(var source in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var path=Path.GetExtension(source).Equals(".lnk",StringComparison.OrdinalIgnoreCase)?Shortcut(source).ExecutablePath:source;
            if(path!=null&&Path.IsPathFullyQualified(path)&&Path.GetExtension(path).Equals(".exe",StringComparison.OrdinalIgnoreCase))
            {
                var normalized=ShellApplicationIds.NormalizeExecutablePath(path);
                paths[source]=aliases.Where(pair=>ApplicationIdentity.Matches(pair.Value,normalized)).Select(pair=>pair.Key).Append(normalized).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            }
        }
        var running=RuntimeProcessSnapshot.FindMatchingExecutables(paths.Values.SelectMany(value=>value));
        return paths.Where(pair=>pair.Value.Any(running.Contains)).Select(pair=>pair.Key).ToArray();
    }
    private Task<BackgroundApplicationRestoreResult>? _pendingRestore;
    public BackgroundApplicationRestoreResult RestoreBackgroundApplication(string? identity)
    {
        if(string.IsNullOrWhiteSpace(identity))return BackgroundApplicationRestoreResult.NotRunning;
        using var cancellation=new CancellationTokenSource(TimeSpan.FromMilliseconds(1200));
        Task<BackgroundApplicationRestoreResult> pending;
        lock(_restoreGate)
        {
            // A stalled accessibility provider gets at most one worker, not one per click.
            if(_pendingRestore is {IsCompleted:false})return BackgroundApplicationRestoreResult.Unavailable;
            pending=_pendingRestore=Task.Run(()=>RestoreBackgroundCore(identity,cancellation.Token));
        }
        try
        {
            if(pending.Wait(1200))return pending.GetAwaiter().GetResult();
            cancellation.Cancel();
        }
        catch(Exception error){System.Diagnostics.Debug.WriteLine(error);}
        return BackgroundApplicationRestoreResult.Unavailable;
    }
    private BackgroundApplicationRestoreResult RestoreBackgroundCore(string source,CancellationToken cancellation)
    {
        string? identity=ResolveExecutableIdentity(source);
        var matches=Win32WindowQuery.GetHiddenMainWindows().Where(window=>
            ApplicationIdentity.Matches(ResolveExecutableIdentity(window.ExecutablePath),identity)||
            ApplicationIdentity.Matches(ShellApplicationIds.ReadWindowId(window.Handle,window.ExecutablePath) is {} id?ShellApplicationIdentityMap.Key(id):null,identity)).ToArray();
        cancellation.ThrowIfCancellationRequested();
        if(matches.Length==0)return BackgroundApplicationRestoreResult.NotRunning;
        // A titled, resizable hidden HWND can still be an unloaded placeholder.
        // Its title only helps identify the real notification-area entry.
        return WindowsTrayActivation.TryActivate(matches.Select(window=>window.Title),cancellation)
            ?BackgroundApplicationRestoreResult.Restored:BackgroundApplicationRestoreResult.Unavailable;
    }

    public List<RunningWindowInfo> FindTaskbarWindows()
    {
        var windows = Win32WindowQuery.GetTaskbarWindows();
        var modules=ShellModuleWindows.Read(windows.Where(w=>Path.GetFileName(w.ExecutablePath).Equals("explorer.exe",StringComparison.OrdinalIgnoreCase)).Select(w=>w.Handle).ToHashSet());
        uint ProcessId(IntPtr handle) { User32.GetWindowThreadProcessId(handle,out uint id);return id; }
        uint[] knownProcesses;lock(_runtimeGate)knownProcesses=_verifiedRuntimeParents.Keys.Select(key=>key.Id).ToArray();
        var processes=RuntimeProcessSnapshot.Capture(windows.Select(w=>ProcessId(w.Handle)).Concat(knownProcesses));
        string RuntimePath(Win32WindowQuery.RunningWindowInfo window)
        {
            uint id=ProcessId(window.Handle);
            if(!processes.TryGetValue(id,out var process)||!ApplicationIdentity.Matches(process.Path,window.ExecutablePath))return window.ExecutablePath;
            var key=(id,process.Created);
            string resolved=RuntimeProcessIdentity.Resolve(id,processes,_identities.IsVerifiedRuntimeParent)??process.Path;
            lock(_runtimeGate)
            {
                if(!ApplicationIdentity.Matches(resolved,process.Path))_verifiedRuntimeParents[key]=resolved;
                else if(_verifiedRuntimeParents.TryGetValue(key,out var previous)&&_identities.IsVerifiedRuntimeParent(previous,process.Path))resolved=previous;
            }
            return resolved;
        }
        // Only share path results within this refresh. A later refresh must
        // see changed symlinks, paths, and newly started processes.
        var normalized = new Dictionary<string,string>(StringComparer.Ordinal);
        string Normalize(string path)
        {
            if (!normalized.TryGetValue(path, out var value))
                normalized[path] = value = ShellApplicationIds.NormalizeExecutablePath(path);
            return value;
        }
        var rows = windows.Select(window => new
        {
            Window = window,
            Path = Normalize(window.ExecutablePath),
            AppId = ShellApplicationIds.ReadWindowId(window.Handle, window.ExecutablePath),
            Canonical = _identities.Resolve(Normalize(RuntimePath(window)))!
        }).ToArray();
        var conflicts = rows.GroupBy(row => row.Canonical, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Select(row => row.AppId).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Take(2).Count() > 1)
            .Select(group => group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var aliases = rows.GroupBy(row => row.Path, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key,
            group => conflicts.Contains(group.First().Canonical) ? group.Key : group.First().Canonical, StringComparer.OrdinalIgnoreCase);
        lock(_runtimeGate)foreach(var key in _verifiedRuntimeParents.Keys.ToArray())
        {
            if(processes.TryGetValue(key.Id,out var live)&&live.Created==key.Created)aliases.TryAdd(live.Path,_verifiedRuntimeParents[key]);
            else _verifiedRuntimeParents.Remove(key);
        }
        _shellIds.UpdateWindows(rows.Select(row => (aliases[row.Path], row.AppId)));
        System.Threading.Volatile.Write(ref _runtimePaths, aliases);
        // Retain each HWND's explicit ID, not just the process filename. A path
        // without a window ID is resolved after the current pins are registered.
        var foreground = Win32WindowQuery.GetForegroundTaskbarWindow();
        return rows.Select(row => new RunningWindowInfo(row.Window.Handle, row.Window.Title, row.Window.ExecutablePath,
            modules.TryGetValue(row.Window.Handle,out var module)?module:row.AppId == null ? null : ShellApplicationIdentityMap.Key(row.AppId),
            Win32WindowQuery.IsMinimized(row.Window.Handle),row.Window.Handle==foreground)).ToList();
    }

    public string? FindLaunchShortcut(string identity)
    {
        var roots = new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory,
            Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu };
        var pending = new Queue<string>(roots.Select(Environment.GetFolderPath).Where(Directory.Exists));
        int directories = 0, shortcuts = 0;
        while (pending.Count > 0 && directories++ < 256 && shortcuts < 2048)
        {
            string directory = pending.Dequeue();
            try
            {
                foreach (string file in Directory.EnumerateFiles(directory, "*.lnk").Take(2048 - shortcuts))
                {
                    shortcuts++;
                    var info = Shortcut(file);
                    if (info.AppId != null && ApplicationIdentity.Matches(ShellApplicationIdentityMap.Key(info.AppId), identity)) return file;
                }
                foreach (string child in Directory.EnumerateDirectories(directory))
                    if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0 && pending.Count < 256) pending.Enqueue(child);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { System.Diagnostics.Debug.WriteLine(error); }
        }
        return null;
    }
    public IntPtr GetForegroundWindow() => Win32WindowQuery.GetForegroundTaskbarWindow();
    public bool IsMinimized(WindowInfo window) => Win32WindowQuery.IsMinimized(window.Handle);
    public void Minimize(WindowInfo window) => Win32WindowQuery.MinimizeWindow(window.Handle);
    public void ActivateGroup(IReadOnlyList<WindowInfo> visible)
    {
        if (visible.Count == 0) return;
        var primary = visible[0];
        if (IsMinimized(primary)) return;
        Activate(primary);
        // Place peers immediately behind the primary in reverse order. Never
        // inherit a topmost flag or restore an independently minimized window.
        bool Eligible(IntPtr h) => User32.IsWindow(h) && User32.IsWindowVisible(h)
            && !Win32WindowQuery.IsMinimized(h) && !DwmThumbnailInterop.IsCloaked(h)
            && (User32.GetWindowLongPtr(h, Win32Constants.GWL_EXSTYLE).ToInt64() & Win32Constants.WS_EX_TOPMOST) == 0;
        if (!Eligible(primary.Handle)) return;
        const uint asyncPosition = 0x4000, noOwnerZOrder = 0x0200;
        for (int i = visible.Count - 1; i > 0; i--)
        {
            var h = visible[i].Handle;
            if (!Eligible(h)) continue;
            User32.SetWindowPos(h, primary.Handle, 0, 0, 0, 0, Win32Constants.SWP_NOACTIVATE |
                Win32Constants.SWP_NOMOVE | Win32Constants.SWP_NOSIZE | asyncPosition | noOwnerZOrder);
        }
    }

    public void Activate(WindowInfo window) => Win32WindowQuery.ActivateWindow(window.Handle);
    public void Close(WindowInfo window) => Win32WindowQuery.CloseWindow(window.Handle);
}
