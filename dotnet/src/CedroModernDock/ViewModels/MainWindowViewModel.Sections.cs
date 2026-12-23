using System.Collections.ObjectModel;
using ApplicationIdentity=CedroModernDock.Core.Application.ApplicationIdentity;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
namespace CedroModernDock.ViewModels;
public partial class MainWindowViewModel
{
    public ObservableCollection<DockItemViewModel> AppItems { get; }=new();
    public ObservableCollection<DockItemViewModel> FolderItems { get; }=new();
    public ObservableCollection<MinimizedWindowViewModel> MinimizedWindows { get; }=new();
    public ObservableCollection<DockItemViewModel> TerminalItems { get; } = new();
    private readonly Dictionary<IntPtr,MinimizedWindowViewModel> _minimizedByHandle=new();
    private readonly HashSet<IntPtr> _flyingMinimizedWindows=new();
    private readonly HashSet<IntPtr> _restoringGenieWindows=new();
    public void SetGenieRestoring(IntPtr handle,bool restoring)
    {if(restoring)_restoringGenieWindows.Add(handle);else _restoringGenieWindows.Remove(handle);ApplyRunningWindows(_sectionSnapshot);}
    public void HoldMinimizedWindow(IntPtr handle,bool hold)
    {
        if(hold)_flyingMinimizedWindows.Add(handle);
        else{_flyingMinimizedWindows.Remove(handle);RequestRunningApplicationsRefresh();}
    }
    public void CompleteMinimizedWindowFlight(IntPtr handle,bool minimized)
    {
        _flyingMinimizedWindows.Remove(handle);
        ApplyRunningWindows(_sectionSnapshot.Select(w=>w.Handle==handle?w with{IsMinimized=minimized}:w).ToArray());
        RequestRunningApplicationsRefresh();
    }
    private readonly HashSet<string> _previousRunning=new(StringComparer.OrdinalIgnoreCase);
    private string? _recentForeground;
    private RunningWindowInfo[] _sectionSnapshot=Array.Empty<RunningWindowInfo>();
    internal bool IsMinimizedWindow(IntPtr handle) =>
        _sectionSnapshot.Any(w => w.Handle == handle && w.IsMinimized);

    internal IEnumerable<WindowInfo> MinimizedWindowsFor(object owner) =>
        _sectionSnapshot.Where(w => w.IsMinimized && ReferenceEquals(FindWindowIconOwner(w.Handle), owner))
            .DistinctBy(w => w.Handle).Select(w => new WindowInfo(w.Handle, w.Title));

    public bool HasRightSection=>FolderItems.Count+MinimizedWindows.Count+TerminalItems.Count>0;
    public bool HasFolderItems=>FolderItems.Count>0;
    public bool HasMinimizedWindows=>MinimizedWindows.Count>0;
    public bool HasTerminalItems => TerminalItems.Count > 0;
    public bool ShowRightHorizontalSeparator=>HasRightSection&&!IsVerticalDock;
    public bool ShowRightVerticalSeparator=>HasRightSection&&IsVerticalDock;
    internal static bool IsRightSideItem(DockItemViewModel item)=>item.Item switch
    {
        DockWindowsModuleItemModel module=>module.Module=="trash",
        DockFolderItemModel file=>file.ApplicationPath==null&&!file.Path.StartsWith("http",StringComparison.OrdinalIgnoreCase)
            &&!new[]{".lnk",".exe",".url",".appref-ms"}.Contains(Path.GetExtension(file.Path),StringComparer.OrdinalIgnoreCase),
        _=>false
    };
    private static bool SyncSection<T>(ObservableCollection<T> collection,IReadOnlyList<T> desired)
    {
        bool changed=false;
        foreach(var old in collection.Where(item=>!desired.Contains(item)).ToArray()){collection.Remove(old);changed=true;}
        for(int i=0;i<desired.Count;i++){int old=collection.IndexOf(desired[i]);if(old<0){collection.Insert(i,desired[i]);changed=true;}else if(old!=i){collection.Move(old,i);changed=true;}}
        return changed;
    }
    private void RefreshPinnedSections()
    {
        RefreshPinnedApplicationSection();
        SyncSection(FolderItems, Items.Where(item => IsRightSideItem(item) && !IsTerminalItem(item)).ToArray());
        SyncSection(TerminalItems, Items.Where(IsTerminalItem).ToArray());
        NotifyRightSection();
    }
    internal static bool IsTerminalItem(DockItemViewModel item) =>
        item.Item is DockWindowsModuleItemModel { Module: "trash" };
    private void RefreshPinnedApplicationSection()=>SyncSection(AppItems,Items.Where(item=>!IsRightSideItem(item))
        .DistinctBy(item=>item.WindowIdentity is {} id?ApplicationIdentity.Normalize(id):item.Item.GetType().Name+":"+item.Item.Path,StringComparer.OrdinalIgnoreCase).ToArray());
    private void NotifyRightSection()
    {
        OnPropertyChanged(nameof(HasRightSection));OnPropertyChanged(nameof(ShowRightHorizontalSeparator));OnPropertyChanged(nameof(ShowRightVerticalSeparator));
        OnPropertyChanged(nameof(HasFolderItems));OnPropertyChanged(nameof(HasMinimizedWindows));
        OnPropertyChanged(nameof(HasTerminalItems));
    }
    public void MoveSectionItem(DockItemViewModel item,int index)
    {
        var section=IsRightSideItem(item)?FolderItems:AppItems;
        if(index>=0&&index<section.Count)MoveDockItem(item,Items.IndexOf(section[index]));
    }
    private void LoadApplicationIdentityHistory()
    {
        if(_appServices==null)return;
        var model=_appServices.DockService.GetDock();
        System.Threading.Volatile.Write(ref _observedApplicationIds,model.RecentApplications.Select(r=>r.Identity).ToArray());
        LearnKnownApplicationAliases(Array.Empty<RunningWindowInfo>(),_appServices.WindowPreviewService.CanonicalApplicationIdentity);
        System.Threading.Volatile.Write(ref _observedExecutables,model.RecentApplications.Select(app=>app.ExecutablePath).ToArray());
    }
    private void LearnKnownApplicationAliases(IReadOnlyList<RunningWindowInfo> windows,Func<string?,string?> resolve)
    {
        if(_appServices==null)return;
        var evidence=_appServices.DockService.GetDock().RecentApplications.Select(r=>(Path:(string?)r.ExecutablePath,Id:(string?)r.Identity))
            .Concat(windows.Select(w=>(Path:(string?)w.ExecutablePath,Id:w.ApplicationIdentity??resolve(w.ExecutablePath))))
            .Concat(Items.Select(item=>(Path:ApplicationIdentity.Executable(item.Item),Id:ApplicationIdentity.Resolved(item.Item,resolve))));
        foreach(var group in evidence.Where(e=>!string.IsNullOrWhiteSpace(e.Path)&&e.Id?.StartsWith(ShellApplicationIdentityMap.AppIdPrefix,StringComparison.OrdinalIgnoreCase)==true)
            .GroupBy(e=>ApplicationIdentity.Normalize(resolve(e.Path) is {} resolved&&Path.IsPathFullyQualified(resolved)?resolved:e.Path!),StringComparer.OrdinalIgnoreCase))
        {
            if(ShellApplicationIdentityMap.IsBroker(group.Key))continue;
            var ids=group.Select(e=>ApplicationIdentity.Normalize(resolve(e.Id)??e.Id!)).Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
            if(ids.Length==1)_backgroundWindowIdentities[group.Key]=ids[0];
            else _backgroundWindowIdentities.Remove(group.Key);
        }
    }
    private bool UpdateSections(IReadOnlyList<RunningWindowInfo> windows,Dictionary<string,RunningWindowInfo> groups,
        Dictionary<DockItemViewModel,string?> pinned,Func<string?,string?> identity)
    {
        if(_appServices==null)return false;
        _appServices.WindowPreviewService.ObserveApplicationWindows(windows);
        _sectionSnapshot=windows.ToArray();
        var model=_appServices.DockService.GetDock();
        RecentApplicationModel ResolveRecent(RecentApplicationModel record)
        {
            var executable=identity(record.ExecutablePath)??record.ExecutablePath;
            // History may predate a Shell AppId or a verified launcher alias.
            // Reconcile against this snapshot before combining history and live apps.
            var current=groups.FirstOrDefault(pair=>ApplicationIdentity.Matches(pair.Key,identity(record.Identity))
                ||!record.Identity.StartsWith(ShellApplicationIdentityMap.AppIdPrefix,StringComparison.OrdinalIgnoreCase)
                    &&ApplicationIdentity.Matches(identity(pair.Value.ExecutablePath),executable));
            var key=current.Key??(record.Identity.StartsWith(ShellApplicationIdentityMap.AppIdPrefix,StringComparison.OrdinalIgnoreCase)?identity(record.Identity)??record.Identity:!ApplicationIdentity.Matches(executable,record.ExecutablePath)
                ?executable:identity(record.Identity)??record.Identity);
            return record with{Identity=ApplicationIdentity.Normalize(key)};
        }
        var recent=model.RecentApplications.Select(ResolveRecent)
            .Where(r=>!pinned.Values.Any(path=>ApplicationIdentity.Matches(path,r.Identity)||!r.Identity.StartsWith(ShellApplicationIdentityMap.AppIdPrefix,StringComparison.OrdinalIgnoreCase)&&ApplicationIdentity.Matches(path,identity(r.ExecutablePath)))).ToList();
        var available=groups.Where(g=>!pinned.Values.Any(path=>ApplicationIdentity.Matches(path,g.Key))).ToArray();
        void Remember(KeyValuePair<string,RunningWindowInfo> pair)
        {
            recent.RemoveAll(r=>ApplicationIdentity.Matches(r.Identity,pair.Key));
            recent.Insert(0,new(pair.Value.ExecutablePath,pair.Key,Path.GetFileNameWithoutExtension(pair.Value.ExecutablePath)));
        }
        // Enumeration order is z-order, not launch order. Only newly observed
        // applications or a changed foreground app alter the MRU candidates.
        foreach(var pair in available.Reverse().Where(g=>!_previousRunning.Contains(g.Key)&&!recent.Any(r=>ApplicationIdentity.Matches(r.Identity,g.Key))))Remember(pair);
        var foreground=available.FirstOrDefault(g=>windows.Any(w=>w.IsForeground&&ApplicationIdentity.Matches(identity(w.ApplicationIdentity??w.ExecutablePath),g.Key)));
        if(foreground.Key!=null&&!ApplicationIdentity.Matches(_recentForeground,foreground.Key))Remember(foreground);
        _recentForeground=foreground.Key;
        _previousRunning.Clear();foreach(var pair in available)_previousRunning.Add(pair.Key);
        // Keep a bounded history for recognizing known background processes
        // and reconciling shell identities across window and process snapshots.
        recent=recent.DistinctBy(r=>r.Identity,StringComparer.OrdinalIgnoreCase).Take(64).ToList();
        if(!model.RecentApplications.SequenceEqual(recent))
        {
            var old=model.RecentApplications;model.RecentApplications=recent;
            try{_appServices.DockService.SaveChangesChecked();}catch(Exception error){model.RecentApplications=old;StatusText=error.Message;}
        }
        var desired=new List<RunningAppViewModel>();
        // Window cards are separate. A minimized window still belongs to a running app.
        foreach(var (key,window) in available)
        {
            if(!_runningAppsByPath.TryGetValue(key,out var app))
            {
                // Identity enrichment is not a newly launched app. Preserve its
                // existing slot only with a verified alias or the same window.
                app=RunningApps.FirstOrDefault(existing=>!desired.Contains(existing)&&
                    (ApplicationIdentity.Matches(identity(existing.WindowIdentity),key)
                    ||!existing.WindowIdentity.StartsWith(ShellApplicationIdentityMap.AppIdPrefix,StringComparison.OrdinalIgnoreCase)
                        &&ApplicationIdentity.Matches(identity(existing.ExecutablePath),identity(window.ExecutablePath))
                        &&windows.Any(w=>ApplicationIdentity.Matches(identity(w.ApplicationIdentity??w.ExecutablePath),key)
                            &&_windowIconOwners.TryGetValue(w.Handle,out var owner)&&ReferenceEquals(owner,existing))));
                app??=new(window.ExecutablePath,Path.GetFileNameWithoutExtension(window.ExecutablePath));
                app.WindowIdentity=key;_runningAppsByPath[key]=app;
            }
            app.IsRunning=true;
            app.IconSize=DisplayIconSize;
            LoadRunningIcon(app,window.Handle);
            desired.Add(app);
        }
        // Keep existing apps in place when native window z-order changes.
        desired=RunningApps.Where(desired.Contains).Concat(desired.Where(app=>!RunningApps.Contains(app))).ToList();
        bool changed=SyncSection(RunningApps,desired);
        foreach(var key in _runningAppsByPath.Keys.Where(key=>!desired.Contains(_runningAppsByPath[key])||!ApplicationIdentity.Matches(key,_runningAppsByPath[key].WindowIdentity)).ToArray())_runningAppsByPath.Remove(key);
        HasRunningApps=RunningApps.Count>0;
        // Preserve the complete window snapshot and app ownership. Only the
        // separate-card mode needs preview VMs, DWM thumbnails or extra slots.
        if (model.MinimizeIntoAppIcon)
        {
            _minimizedByHandle.Clear();
            _flyingMinimizedWindows.Clear();
            if (MinimizedWindows.Count > 0)
            {
                MinimizedWindows.Clear();
                changed = true;
            }
            NotifyRightSection();
            return changed;
        }
        var minimized=new List<MinimizedWindowViewModel>();
        foreach(var window in windows.Where(w=>!_restoringGenieWindows.Contains(w.Handle)&&w.Handle!=IntPtr.Zero&&w.IsMinimized
            &&!_appServices.WindowPreviewService.IsHiddenByDock(w.Handle)).DistinctBy(w=>w.Handle))
        {
            if(!_minimizedByHandle.TryGetValue(window.Handle,out var item)||!ApplicationIdentity.Matches(identity(item.ExecutablePath),identity(window.ExecutablePath)))
                _minimizedByHandle[window.Handle]=item=new(window.Handle,window.ExecutablePath,window.Title);
            item.Label=string.IsNullOrWhiteSpace(window.Title)?Path.GetFileNameWithoutExtension(window.ExecutablePath):window.Title;
            item.WindowIdentity=ApplicationIdentity.Normalize(identity(window.ApplicationIdentity??window.ExecutablePath)!);item.IconSize=DisplayIconSize;
            LoadRunningIcon(item,window.Handle);minimized.Add(item);
        }
        foreach(var handle in _flyingMinimizedWindows.Where(h=>!_restoringGenieWindows.Contains(h)))
            if(_minimizedByHandle.TryGetValue(handle,out var held)&&!minimized.Contains(held))
                minimized.Insert(Math.Clamp(MinimizedWindows.IndexOf(held),0,minimized.Count),held);
        minimized=MinimizedWindows.Where(minimized.Contains).Concat(minimized.Where(item=>!MinimizedWindows.Contains(item))).ToList();
        changed|=SyncSection(MinimizedWindows,minimized);
        foreach(var handle in _minimizedByHandle.Keys.Where(h=>!minimized.Contains(_minimizedByHandle[h])&&!_restoringGenieWindows.Contains(h)).ToArray())_minimizedByHandle.Remove(handle);
        NotifyRightSection();return changed;
    }
    public void MarkWindowMinimized(IntPtr handle)
    {
        if(_sectionSnapshot.Any(w=>w.Handle==handle))ApplyRunningWindows(_sectionSnapshot.Select(w=>w.Handle==handle?w with{IsMinimized=true}:w).ToArray());
    }
}
