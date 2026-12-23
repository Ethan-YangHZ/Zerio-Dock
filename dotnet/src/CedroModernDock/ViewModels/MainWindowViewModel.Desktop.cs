using CedroModernDock.Core.Application;
using ApplicationIdentity = CedroModernDock.Core.Application.ApplicationIdentity;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Adapters;
using Avalonia.Threading;
namespace CedroModernDock.ViewModels;
public partial class MainWindowViewModel
{
    private DesktopDirectoryWatcher? _desktopWatcher;
    private readonly Dictionary<string,(DateTime Modified,string? Target)> _shortcutIdentities=new(StringComparer.OrdinalIgnoreCase);
    private void RefreshShortcutIdentity(DockFolderItemModel folder)
    {
        if(!Path.GetExtension(folder.Path).Equals(".lnk",StringComparison.OrdinalIgnoreCase))return;
        try
        {
            var modified=File.GetLastWriteTimeUtc(folder.Path);
            if(!_shortcutIdentities.TryGetValue(folder.Path,out var cached)||cached.Modified!=modified)
                _shortcutIdentities[folder.Path]=cached=(modified,DesktopDirectoryWatcher.ResolveShortcutExecutable(folder.Path));
            if(cached.Target!=null)folder.ApplicationPath=cached.Target;
        }
        catch(IOException){}
        catch(UnauthorizedAccessException){}
    }
    private readonly Dictionary<string,string> _pendingDesktopRenames = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<(DockItemViewModel Vm,string Source)> _shellIconsLoading = new();
    internal void RefreshLaunchpadItem(DockItemViewModel vm)
    {
        if(vm.Item.Path==LaunchpadService.SettingsPath)return;
        if(vm.Item is DockFolderItemModel folder)
        {
            vm.Label=folder.Label;vm.RefreshShellEntry(ApplicationIdentity.Executable(folder));RefreshFolderIcon(vm,folder);
        }
    }
    private void RefreshFolderIcon(DockItemViewModel vm,DockFolderItemModel folder)
    {
        if(WindowsModuleCatalog.FromEntryPath(folder.Path) is {} module)
        {
            vm.RefreshShellEntry(WindowsModuleIdentity.ForModule(module));
            string moduleKey="module:"+module;
            if(vm.IconSourceKey!=moduleKey||vm.OriginalIcon==null){vm.IconSourceKey=moduleKey;vm.SetIcon(IconLoader.LoadWindowsModuleIcon(module));}
            else vm.SetIcon(vm.OriginalIcon);
            return;
        }
        if(WebsiteIconStore.IsWebsite(folder.Path)&&!string.IsNullOrWhiteSpace(folder.CustomIconPath))
        {
            string customKey="web:"+folder.CustomIconPath;
            if(vm.IconSourceKey!=customKey||vm.OriginalIcon==null)
            {
                var custom=IconLoader.LoadFromFile(folder.CustomIconPath);
                if(custom!=null){vm.IconSourceKey=customKey;vm.SetIcon(custom);return;}
            }
            else{vm.SetIcon(vm.OriginalIcon);return;}
        }
        RefreshShortcutIdentity(folder);vm.RefreshShellEntry(ApplicationIdentity.Executable(folder));
        string? cached=_appServices!.IconGateway.ResolvePersistentIcon(folder.Id,folder.Path);
        string key=string.Join("|",folder.Path,cached,ApplicationIdentity.Executable(folder));
        if(!string.Equals(vm.IconSourceKey,key,StringComparison.OrdinalIgnoreCase))
        {
            vm.IconSourceKey=key;
            var image=IconLoader.LoadFromFile(cached);if(image!=null||vm.OriginalIcon==null)vm.SetIcon(image);
        }
        else vm.SetIcon(vm.OriginalIcon);
        // Show the GUID cache immediately, then revalidate Shell/icon-resource bindings asynchronously.
        LoadShellEntryIcon(vm,folder);
    }
    private void LoadShellEntryIcon(DockItemViewModel vm,DockFolderItemModel folder)
    {
        string path=folder.Path,source=vm.IconSourceKey!;var request=(vm,source);
        string? before=_appServices!.IconGateway.ResolvePersistentIcon(folder.Id,path);long beforeStamp=IconLoader.FileStamp(before);bool hadImage=vm.OriginalIcon!=null;
        if(!_shellIconsLoading.Add(request))return;
        _ = LoadAsync();
        async Task LoadAsync()
        {
            Avalonia.Media.Imaging.Bitmap? icon=null;
                        try
            {
                await _appServices!.IconGateway.CachePersistentIconAsync(folder.Id,path).ConfigureAwait(false);
                string? after=_appServices.IconGateway.ResolvePersistentIcon(folder.Id,path);
                if(!hadImage||before!=after||beforeStamp!=IconLoader.FileStamp(after))icon=IconLoader.LoadFromFile(after);
            }
            catch(Exception error){System.Diagnostics.Debug.WriteLine(error);}
            Dispatcher.UIThread.Post(()=>{
                _shellIconsLoading.Remove(request);
                if(_shutdown){icon?.Dispose();return;}
                if(icon!=null&&vm.IconSourceKey==source)vm.SetIcon(icon);else icon?.Dispose();
            });
        }
    }
    public void RefreshDesktopEntries()=>_desktopWatcher?.Refresh();
    private bool _iconRefreshQueued;
    public void RefreshShellIcons()
    {
        try{_appServices?.IconGateway.InvalidateShellIcons();if(!_iconRefreshQueued)ReloadShellImages();}
        catch(Exception error){StatusText="图标刷新失败："+error.Message;}
    }
    private void OnIconsInvalidated()
    {
        if(_iconRefreshQueued||_shutdown)return;_iconRefreshQueued=true;
        Dispatcher.UIThread.Post(()=>{_iconRefreshQueued=false;if(!_shutdown)ReloadShellImages();});
    }
    private void ReloadShellImages()
    {
        foreach(var vm in Items.Where(v=>v.Item is DockFolderItemModel or DockProgramItemModel)){vm.IconSourceKey=null;vm.SetIcon(null);if(vm.Item is DockProgramItemModel program)_ = ReloadProgram(vm,program.ExecutablePath);}
        foreach(var running in RunningApps){running.OriginalIcon=null;LoadRunningIcon(running,IntPtr.Zero);}
        UpdateDockUI();LaunchpadChangedAction?.Invoke();
    }
    private async Task ReloadProgram(DockItemViewModel vm,string source)
    {
        try{await _appServices!.IconGateway.CacheShellIconAsync(source).ConfigureAwait(false);var image=IconLoader.LoadFromFile(_appServices.IconGateway.ResolveShellIcon(source));Dispatcher.UIThread.Post(()=>{if(_shutdown)image?.Dispose();else vm.SetIcon(image);});}
        catch(Exception error){System.Diagnostics.Debug.WriteLine(error);}
    }
    private void EnsureDesktopSync()
    {
        if (_shutdown || _appServices == null) return;
        if (!_appServices.DockService.GetDock().DesktopSyncEnabled)
        { _desktopWatcher?.Dispose(); _desktopWatcher = null; return; }
        if (_desktopWatcher != null) return;
        DesktopDirectoryWatcher? watcher = null;
        watcher = new DesktopDirectoryWatcher(snapshot => Dispatcher.UIThread.Post(() => {
            if (!_shutdown && ReferenceEquals(_desktopWatcher, watcher)) ApplyDesktopSnapshot(snapshot);
        }));
        _desktopWatcher = watcher;
        watcher.Start();
    }
    private void ApplyDesktopSnapshot(DesktopSnapshot snapshot)
    {
        if (_appServices == null || _shutdown) return;
        var dock = _appServices.DockService.GetDock();
        foreach(var rename in snapshot.Renames) _pendingDesktopRenames[rename.Key]=rename.Value;
        try
        {
            bool changed=new LaunchpadService(_appServices.DockService).ApplyDesktop(snapshot.Entries,_pendingDesktopRenames,snapshot.ScannedRoots);
            var saved=snapshot.Entries.Where(entry=>snapshot.ChangedPaths.Any(path=>ApplicationIdentity.Matches(path,entry.Path)||ApplicationIdentity.Matches(path,Path.GetDirectoryName(entry.Path)))).Select(e=>e.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if(!changed&&saved.Count==0)return;
            if(changed)UpdateDockUI();
            foreach(var item in Items.Where(vm=>saved.Contains(vm.Item.Path)))if(item.Item is DockFolderItemModel folder)RefreshFolderIcon(item,folder);
        }
        catch (Exception error) { StatusText=error.Message;return; }
        // A failed disk write keeps mappings for the next scan. Other unreadable roots keep theirs too.
        foreach(var rename in _pendingDesktopRenames.ToArray())
            if(snapshot.ScannedRoots.Any(root =>
                string.Equals(Path.GetDirectoryName(rename.Key),root,StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Path.GetDirectoryName(rename.Value),root,StringComparison.OrdinalIgnoreCase)))
                _pendingDesktopRenames.Remove(rename.Key);
        LaunchpadChangedAction?.Invoke();
    }
}
