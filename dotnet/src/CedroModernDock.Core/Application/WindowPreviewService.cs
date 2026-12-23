namespace CedroModernDock.Core.Application;

using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;

/// <summary>Direct port of WindowPreviewService.</summary>
public partial class WindowPreviewService
{
    private readonly IWindowQueryGateway _windowQueryGateway;

    public WindowPreviewService(IWindowQueryGateway windowQueryGateway)
    {
        _windowQueryGateway = windowQueryGateway;
    }

    private Dictionary<string,string> _applicationAliases = new(StringComparer.OrdinalIgnoreCase);
    public void ConfigureApplicationAliases(IReadOnlyDictionary<string,string>? aliases)
    {
        var snapshot = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        if(aliases != null)
            foreach(var pair in aliases)
                if(pair.Key.StartsWith(ShellApplicationIdentityMap.AppIdPrefix,StringComparison.OrdinalIgnoreCase)
                    &&pair.Value?.StartsWith(ShellApplicationIdentityMap.AppIdPrefix,StringComparison.OrdinalIgnoreCase)==true
                    &&pair.Key.Length>ShellApplicationIdentityMap.AppIdPrefix.Length&&pair.Value.Length>ShellApplicationIdentityMap.AppIdPrefix.Length)
                    snapshot[ApplicationIdentity.Normalize(pair.Key)]=ApplicationIdentity.Normalize(pair.Value);
        System.Threading.Volatile.Write(ref _applicationAliases,snapshot);
    }
    public string? CanonicalApplicationIdentity(string? identity)
    {
        if(identity==null)return null;
        var aliases=System.Threading.Volatile.Read(ref _applicationAliases);
        string current=identity;
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while(aliases.TryGetValue(current,out var next))
        {
            if(!seen.Add(current))return identity; // A malformed cycle cannot rewrite identities.
            current=next;
        }
        return current;
    }
    private IEnumerable<string> QueryIdentities(string identity)
    {
        var aliases=System.Threading.Volatile.Read(ref _applicationAliases);
        if(aliases.Count==0)return new[]{identity};
        string canonical=ResolveExecutableIdentity(identity)??identity;
        var related=aliases.Keys.Where(alias=>ApplicationIdentity.Matches(CanonicalApplicationIdentity(alias),canonical)).ToArray();
        return related.Length==0?new[]{identity}:new[]{canonical,identity}.Concat(related).Distinct(StringComparer.OrdinalIgnoreCase);
    }
    private List<WindowInfo> FindOpenWindows(string identity)=>QueryIdentities(identity)
        .SelectMany(_windowQueryGateway.FindOpenWindows).DistinctBy(window=>window.Handle).ToList();
    private BackgroundApplicationRestoreResult RestoreBackgroundApplication(string identity)
    {
        bool unavailable=false;
        foreach(var query in QueryIdentities(identity))
        {
            var result=_windowQueryGateway.RestoreBackgroundApplication(query);
            if(result==BackgroundApplicationRestoreResult.Restored)return result;
            unavailable|=result==BackgroundApplicationRestoreResult.Unavailable;
        }
        return unavailable?BackgroundApplicationRestoreResult.Unavailable:BackgroundApplicationRestoreResult.NotRunning;
    }
    public Task<string?> FindLaunchShortcutAsync(string identity) => Task.Run(() => QueryIdentities(identity)
        .Select(_windowQueryGateway.FindLaunchShortcut).FirstOrDefault(path=>path!=null));
    public string? ResolveExecutableIdentity(string? path)=>CanonicalApplicationIdentity(_windowQueryGateway.ResolveExecutableIdentity(path));

    public async Task<IReadOnlyDictionary<string,string?>> PrepareExecutableIdentitiesAsync(IEnumerable<string> paths)
    {
        var identities=await _windowQueryGateway.PrepareExecutableIdentitiesAsync(paths).ConfigureAwait(false);
        return identities.ToDictionary(pair=>pair.Key,pair=>CanonicalApplicationIdentity(pair.Value),StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Called on the UI thread. Resolve candidates plus the current pins
    /// off-thread, then verify that no newly added identity was missed while waiting.</summary>
    public async Task<IReadOnlyDictionary<string,string?>> PreparePinningIdentitiesAsync(DockService dock,IEnumerable<string> candidates)
    {
        var source=candidates.ToArray();
        for(int attempt=0;attempt<4;attempt++)
        {
            var paths=source.Concat(dock.GetItems().SelectMany(ApplicationIdentity.Inputs)).ToArray();
            var identities=await PrepareExecutableIdentitiesAsync(paths);
            if(dock.GetItems().SelectMany(ApplicationIdentity.Inputs).All(identities.ContainsKey))return identities;
        }
        throw new InvalidOperationException("固定项正在持续变化，请稍后重试。");
    }
    public List<WindowInfo> LoadPreview(DockProgramItemModel item) =>
        FindOpenWindows(item.ExecutablePath);

    public bool HasOpenWindows(string? executablePath) =>
        executablePath!=null&&FindOpenWindows(executablePath).Count > 0;

    public List<RunningWindowInfo> FindTaskbarWindows() =>
        _windowQueryGateway.FindTaskbarWindows().Select(window=>window with{ApplicationIdentity=CanonicalApplicationIdentity(window.ApplicationIdentity)}).ToList();
    public IReadOnlyList<string> FindRunningExecutablePaths(IEnumerable<string> candidates)=>_windowQueryGateway.FindRunningExecutablePaths(candidates);
    public IReadOnlyList<RunningWindowInfo> FindBackgroundApplicationWindows(IEnumerable<string> candidates)=>
        _windowQueryGateway.FindBackgroundApplicationWindows(candidates);

    /// <summary>False permits a normal launch; multiple windows are explicitly offered to the user.</summary>
    public bool TryActivateOrSelect(string path, Action<List<WindowInfo>> select)
    {
        var windows = FindOpenWindows(path);
        if (windows.Count == 0) return RestoreBackgroundApplication(path)!=BackgroundApplicationRestoreResult.NotRunning;
        if (windows.Count == 1) Activate(windows[0]);
        else select(windows);
        return true;
    }

    public Task<List<WindowInfo>> FindOpenWindowsAsync(string identity) => Task.Run(() => FindOpenWindows(identity));
    public Task<BackgroundApplicationRestoreResult> RestoreBackgroundApplicationAsync(string identity)
        =>Task.Run(()=>RestoreBackgroundApplication(identity));
    public IntPtr CaptureForegroundWindow() => (_windowQueryGateway as IWindowStateGateway)?.GetForegroundWindow() ?? IntPtr.Zero;
    public bool TryToggleOrSelect(string path, Action<List<WindowInfo>> select)
    {
        var foreground=CaptureForegroundWindow();
        var windows=FindOpenWindows(path);
        return windows.Count==0
            ? RestoreBackgroundApplication(path)!=BackgroundApplicationRestoreResult.NotRunning
            : ToggleOrSelect(windows,select,foreground);
    }
    public bool ToggleOrSelect(List<WindowInfo> windows, Action<List<WindowInfo>> select, IntPtr? clickForeground = null, Action<WindowInfo,bool,Action>? transition = null)
    {
        if (windows.Count == 0) return false;
        var foreground = clickForeground ?? CaptureForegroundWindow();
        var active = windows.FirstOrDefault(window => window.Handle == foreground);
        if (active != null) Toggle(active,foreground,transition);
        else if (windows.Count == 1) Toggle(windows[0],foreground,transition);
        else select(windows);
        return true;
    }

    public void Toggle(WindowInfo window) => Toggle(window,CaptureForegroundWindow());
    private void Toggle(WindowInfo window,IntPtr foreground,Action<WindowInfo,bool,Action>? transition = null)
    {
        int applied=0;
        void Once(Action operation){if(Interlocked.Exchange(ref applied,1)==0)operation();}
        if (_windowQueryGateway is IWindowStateGateway state &&
            foreground == window.Handle && !state.IsMinimized(window))
          {
              void Minimize(){DockInteractionDiagnostics.Write("window.minimize",()=>new{handle=window.Handle.ToInt64()});state.Minimize(window);}
              if(transition!=null)transition(window,true,()=>Once(Minimize));else Once(Minimize);
          }
          else { if(transition != null) transition(window,false,()=>Once(()=>Activate(window))); else Once(()=>Activate(window)); }
    }

    public void Activate(WindowInfo windowInfo)
    {
        DockInteractionDiagnostics.Write("window.activate",()=>new{handle=windowInfo.Handle.ToInt64()});
        _windowQueryGateway.Activate(windowInfo);
    }

    public void Close(WindowInfo windowInfo) => _windowQueryGateway.Close(windowInfo);
}
