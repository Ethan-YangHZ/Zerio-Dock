using RunningWindowInfo = CedroModernDock.Core.Domain.RunningWindowInfo;
using ApplicationIdentity = CedroModernDock.Core.Application.ApplicationIdentity;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia;
using Avalonia.Media;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Native;
using CedroModernDock.Views;

namespace CedroModernDock.ViewModels;

/// <summary>
/// Main dock ViewModel. Holds the dock items collection, appearance settings,
/// and the running-app indicator watcher. Direct port of DockController's
/// state and update logic, expressed as MVVM bindings.
/// </summary>
public partial class MainWindowViewModel : ViewModelBase
{
    private readonly AppServices? _appServices;
    private CancellationTokenSource? _indicatorCts;

    private int _iconsSize = AuroraDockOptions.Default.IconSize;
    private int _spacing = AuroraDockOptions.Default.Gap;
    private int _borderRounding = AuroraDockOptions.Default.Radius;
    private IBrush _dockBackground = GlassTheme.SurfaceBrush(AuroraDockOptions.Default.Transparency, true);
    private string _statusText = "";

    public ObservableCollection<DockItemViewModel> Items { get; } = new();

    /// <summary>Stable middle-area icons for unpinned running applications.</summary>
    public ObservableCollection<RunningAppViewModel> RunningApps { get; } = new();

    private bool _hasRunningApps;
    public bool HasRunningApps
    {
        get => _hasRunningApps;
        private set
        {
            if (SetProperty(ref _hasRunningApps, value))
            {
                OnPropertyChanged(nameof(ShowHorizontalSeparator));
                OnPropertyChanged(nameof(ShowVerticalSeparator));
            }
        }
    }

    private bool _isVerticalDock;
    public bool IsVerticalDock
    {
        get => _isVerticalDock;
        set
        {
            if (SetProperty(ref _isVerticalDock, value))
            {
                OnPropertyChanged(nameof(DockOrientation));
                NotifyRightSection();
                OnPropertyChanged(nameof(ShowHorizontalSeparator));
                OnPropertyChanged(nameof(ShowVerticalSeparator));
            }
        }
    }

    /// <summary>Layout direction of the dock items (horizontal by default, vertical when enabled).</summary>
    public Avalonia.Layout.Orientation DockOrientation
        => IsVerticalDock ? Avalonia.Layout.Orientation.Vertical : Avalonia.Layout.Orientation.Horizontal;

    /// <summary>Separator between fixed applications and the nonempty dynamic area.</summary>
    public bool ShowHorizontalSeparator => HasRunningApps && !IsVerticalDock;

    /// <summary>Vertical counterpart of the running applications separator.</summary>
    public bool ShowVerticalSeparator => HasRunningApps && IsVerticalDock;

    public int IconsSize
    {
        get => _iconsSize;
        set { if (SetProperty(ref _iconsSize, value)) UpdateDisplayGeometry(); }
    }
    public int Spacing { get => _spacing; set { if (SetProperty(ref _spacing, value)) OnPropertyChanged(nameof(DisplaySpacing)); } }
    public double DisplayScale { get; private set; } = 1;
    public double DisplayIconSize => IconsSize * DisplayScale;
    public double DisplaySpacing => Spacing * DisplayScale;
    public Thickness DisplayMargin => new(Math.Clamp(IconsSize / 3d, 9, 22) * DisplayScale);
    public double DisplaySeparatorSize => DisplayScale;
    internal void SetDisplayScale(double scale)
    {
        DisplayScale = Math.Clamp(scale, 0.0001, 1);
        UpdateDisplayGeometry();
    }
    private void UpdateDisplayGeometry()
    {
        foreach (var item in Items) item.IconSize = DisplayIconSize;
        foreach (var item in RunningApps) item.IconSize = DisplayIconSize;
        foreach (var item in MinimizedWindows) item.IconSize = DisplayIconSize;
        foreach (var name in new[] { nameof(DockCornerRadius), nameof(DisplayScale), nameof(DisplayIconSize), nameof(DisplaySpacing),
            nameof(DisplayMargin), nameof(DisplaySeparatorSize) })
            OnPropertyChanged(name);
    }
    public int BorderRounding
    {
        get => _borderRounding;
        set
        {
            if (SetProperty(ref _borderRounding, value))
                OnPropertyChanged(nameof(DockCornerRadius));
        }
    }
    public CornerRadius DockCornerRadius => new(BorderRounding * DisplayScale);
    public IBrush DockBackground { get => _dockBackground; set => SetProperty(ref _dockBackground, value); }
    private AuroraDockOptions _auroraOptions = AuroraDockOptions.Default;
    public AuroraDockOptions AuroraOptions
    {
        get => _auroraOptions;
        private set => SetProperty(ref _auroraOptions, value);
    }
    public string StatusText { get => _statusText; set => SetProperty(ref _statusText, value); }

    public ICommand LaunchCommand { get; }

    /// <summary>Set by MainWindow — opens the settings window with this window as owner.</summary>
    public Action? OpenSettingsAction { get; set; }
    public Action? LaunchpadChangedAction { get; set; }
    public Action? ExtraSettingsChangedAction { get; set; }
    public Action<DockItemViewModel>? PinnedAppLaunched { get; set; }

    /// <summary>Set by MainWindow — re-anchors the dock after dock content/settings change.</summary>
    public Action? RepositionAction { get; set; }

    /// <summary>Set by MainWindow — dismisses the window-preview popup (dock refresh).</summary>
    public Action<DockItemViewModel,CedroModernDock.Core.Domain.WindowInfo,bool,Action>? WindowTransitionAction { get; set; }
    public Action? PreviewDismissAction { get; set; }

    public MainWindowViewModel()
    {
        LaunchCommand = new RelayCommand(_ => { });
        Items.CollectionChanged+=(_,_)=>RefreshPinnedSections();
    }

    public MainWindowViewModel(AppServices appServices,bool listenForLocalization=true)
    {
        _appServices=appServices;_appServices.IconGateway.IconsInvalidated+=OnIconsInvalidated;
        Items.CollectionChanged+=(_,_)=>RefreshPinnedSections();
        LaunchCommand=new RelayCommand(param=>ExecuteItem(param));
        _appServices.WindowPreviewService.ConfigureApplicationAliases(_appServices.DockService.GetDock().ApplicationIdentityAliases);
        LoadApplicationIdentityHistory();
        if(listenForLocalization)_appServices.LocalizationService.AddListener(UpdateDockUI);
    }
    public void Initialize()
    {
        if (_appServices == null) return;
        ApplyAppearance();
        UpdateDockUI();
        StartIndicatorWatcher();
    }

    public void UpdateDockUI(IReadOnlyDictionary<string,string?>? preparedIdentities)
    {
        if(preparedIdentities!=null)
        {
            var combined=new Dictionary<string,string?>(StringComparer.OrdinalIgnoreCase);
            if(_lastExecutableIdentities!=null)foreach(var pair in _lastExecutableIdentities)combined[pair.Key]=pair.Value;
            foreach(var pair in preparedIdentities)combined[pair.Key]=pair.Value;
            _lastExecutableIdentities=combined;
        }
        UpdateDockUI();
    }

    public void UpdateDockUI()
    {
        if (_appServices == null) return;
        IsVerticalDock = _appServices.AppearanceService.GetVerticalDock();
        var dock = _appServices.DockService.GetDock();
        var loc = _appServices.LocalizationService;

        // Reuse existing VMs/controls on add, remove and reorder. In particular,
        // a drag commits one Move rather than rebuilding the whole item source.
        foreach (var vm in Items.Where(vm => !dock.Items.Contains(vm.Item) || vm.Item is DockFolderItemModel { DesktopSourcePath: not null }).ToArray())
            Items.Remove(vm);
        int index = 0;
        foreach (var item in dock.Items)
        {
            if (item is DockFolderItemModel { DesktopSourcePath: not null }) continue;
            var vm = Items.FirstOrDefault(vm => ReferenceEquals(vm.Item, item))
                ?? CreateItemViewModel(item, loc);
            if (vm == null) continue;
            vm.Label = loc.DockItemLabel(item);
            vm.IconSize = dock.EffectiveAuroraOptions.IconSize;
            if (item is DockFolderItemModel folder)
            {
                vm.RefreshShellEntry(ApplicationIdentity.Executable(folder));
                RefreshFolderIcon(vm,folder);
            }
            else vm.SetIcon(vm.OriginalIcon);
            int previous = Items.IndexOf(vm);
            if (previous < 0) Items.Insert(index, vm);
            else if (previous != index) Items.Move(previous, index);
            index++;
        }
        System.Threading.Volatile.Write(ref _pinnedExecutables,Items.SelectMany(i=>ApplicationIdentity.Inputs(i.Item)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        RefreshPinnedSections();
        ApplyAppearance();
        if(_lastExecutableIdentities!=null)ApplyRunningWindows(_sectionSnapshot,_lastExecutableIdentities);
        RepositionAction?.Invoke();
        PreviewDismissAction?.Invoke();
        EnsureDesktopSync();
        ExtraSettingsChangedAction?.Invoke();
    }
    /// <summary>Commits a visible pinned-item index using the existing JSON order.</summary>
    public void MoveDockItem(DockItemViewModel item, int targetIndex)
    {
        if (_appServices == null) return;
        int from = Items.IndexOf(item);
        if (from < 0 || targetIndex < 0 || targetIndex >= Items.Count || from == targetIndex) return;
        var models = _appServices.DockService.GetItems();
        int modelFrom = models.IndexOf(item.Item);
        int modelTarget = models.IndexOf(Items[targetIndex].Item);
        if (modelFrom < 0 || modelTarget < 0) return;
        _appServices.DockService.MoveItemAndSaveChecked(modelFrom, modelTarget + (modelFrom < modelTarget ? 1 : 0));
        Items.Move(from, targetIndex);
        RefreshPinnedSections();
    }

    internal DockItemViewModel? CreateItemViewModel(DockItem item, LocalizationService loc)
    {
        string label = loc.DockItemLabel(item);

        if (item is DockSettingsItemModel)
        {
            var icon = IconLoader.LoadFromAsset(IconLoader.MapResourcePath(item.Path));
            var vm = new DockItemViewModel(item, label, LaunchCommand);
            vm.SetIcon(icon);
            return vm;
        }

        if (item is DockWindowsModuleItemModel moduleItem)
        {
            var icon = IconLoader.LoadWindowsModuleIcon(moduleItem.Module);
            var vm = new DockItemViewModel(item, label, LaunchCommand, executablePath:ApplicationIdentity.Executable(item));
            vm.SetIcon(icon);
            return vm;
        }

        if (item is DockProgramItemModel programItem)
        {
            string? iconPath = _appServices!.IconGateway.ResolvePersistentIcon(programItem.Id,programItem.ExecutablePath);
            var icon = IconLoader.LoadFromFile(iconPath);
            var itemVm = new DockItemViewModel(item, label, LaunchCommand,
                showIndicator: true, executablePath: programItem.ExecutablePath);
            itemVm.SetIcon(icon);


            // Keep the GUID image visible while Shell revalidates its binding in the
            // background, then push the resulting bitmap into the ViewModel so the dock
            // updates without requiring a restart.
            {
                string exe = programItem.ExecutablePath;long beforeStamp=IconLoader.FileStamp(iconPath);
                _ = Task.Run(async () =>
                {
                    await _appServices.IconGateway.CachePersistentIconAsync(programItem.Id,exe).ConfigureAwait(false);
                    string? cached = _appServices.IconGateway.ResolvePersistentIcon(programItem.Id,exe);
                    if(icon!=null&&cached==iconPath&&beforeStamp==IconLoader.FileStamp(cached))return;
                    var loaded = IconLoader.LoadFromFile(cached);
                    if (loaded != null)
                        Avalonia.Threading.Dispatcher.UIThread.Post(() => {if(_shutdown||programItem.ExecutablePath!=exe)loaded.Dispose();else itemVm.SetIcon(loaded);});
                });
            }

            return itemVm;
        }

        if(item is DockFolderItemModel settings && settings.Path==LaunchpadService.SettingsPath)
        {
            var vm=new DockItemViewModel(item,loc.DockItemLabel(new DockSettingsItemModel()),LaunchCommand);
            vm.SetIcon(IconLoader.LoadFromAsset(IconLoader.MapResourcePath(new DockSettingsItemModel().Path)));return vm;
        }
        if (item is DockFolderItemModel folderItem)
        {
            var vm = new DockItemViewModel(item, label, LaunchCommand, showIndicator: ApplicationIdentity.Executable(folderItem) != null, executablePath: ApplicationIdentity.Executable(folderItem));
            RefreshFolderIcon(vm,folderItem);
            return vm;
        }

        return null;
    }

    public DrawingImage LaunchpadIconImage {get;}=LaunchpadIcon.Create();
    private void ApplyAppearance()
    {
        if (_appServices == null) return;
        var profile = _appServices.DockService.GetDock().EffectiveAuroraOptions;
        IconsSize = profile.IconSize;
        Spacing = profile.Gap;
        BorderRounding = profile.Radius;
        AuroraOptions = profile;
        UpdateDisplayGeometry();
        DockBackground = GlassTheme.SurfaceBrush(profile.Transparency, true);
    }

    private readonly HashSet<DockItemViewModel> _pendingItemClicks=new();
    private async void ExecuteItem(object? param)
    {
        if (param is DockItemViewModel itemVm && _appServices != null && _pendingItemClicks.Add(itemVm))
        {
            using var click=DockInteractionDiagnostics.BeginClick("pinned",itemVm.WindowIdentity??itemVm.Item.Path);
            try
            {
                if ((itemVm.WindowIdentity ?? itemVm.ExecutablePath) is { } executable)
                {
                    try
                    {
                        var foreground = _appServices.WindowPreviewService.CaptureForegroundWindow();
                        var windows = await _appServices.WindowPreviewService.FindOpenWindowsAsync(executable);
                        if (_shutdown || !Items.Contains(itemVm)) return;
                        if (_appServices.WindowPreviewService.ActivateApplication(windows, foreground,
                            WindowTransitionAction == null ? null : (window,minimize,apply)=>WindowTransitionAction(itemVm,window,minimize,apply))) return;
                        var restored=await _appServices.WindowPreviewService.RestoreBackgroundApplicationAsync(executable);
                        if(_shutdown||!Items.Contains(itemVm))return;
                        if(restored==CedroModernDock.Core.Domain.BackgroundApplicationRestoreResult.Restored)return;
                        if(restored==CedroModernDock.Core.Domain.BackgroundApplicationRestoreResult.Unavailable)
                        {StatusText="应用仍在后台运行，当前无法通过系统托盘恢复。请从 Windows 托盘打开该应用。";return;}
                    }
                    catch (Exception error) { StatusText = error.Message; return; }
                }
                bool launched = _appServices.ItemActionService.Execute(
                    itemVm.Item, () => OpenSettingsAction?.Invoke());
                if (launched && (itemVm.Item is DockProgramItemModel || itemVm.WindowIdentity != null))
                    PinnedAppLaunched?.Invoke(itemVm);

                if (!launched && itemVm.Item is DockProgramItemModel programItem)
                {
                    var loc = _appServices.LocalizationService;
                    System.Windows.Forms.MessageBox.Show(
                        loc.Text("dialog.programNotFound.message",
                            programItem.Label, programItem.ExecutablePath),
                        loc.Text("dialog.programNotFound.title"),
                        System.Windows.Forms.MessageBoxButtons.OK,
                        System.Windows.Forms.MessageBoxIcon.Warning);
                }
            }
            finally{_pendingItemClicks.Remove(itemVm);}
        }
    }

    private void StartIndicatorWatcher()
    {
        _indicatorCts?.Cancel();
        _indicatorCts = new CancellationTokenSource();
        var token = _indicatorCts.Token;

        Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    RequestRunningApplicationsRefresh();
                    await Task.Delay(5000, token);
                }
                catch (OperationCanceledException) { break; }
                catch { /* keep watching */ }
            }
        }, token);
    }

    private readonly Dictionary<string, RunningAppViewModel> _runningAppsByPath = new(StringComparer.OrdinalIgnoreCase);
    private bool _shutdown;
    private string[] _pinnedExecutables=Array.Empty<string>();
    private string[] _observedExecutables=Array.Empty<string>();
    private IReadOnlyList<string> _runningProcessPaths=Array.Empty<string>();
    private IReadOnlyList<RunningWindowInfo> _backgroundApplicationWindows=Array.Empty<RunningWindowInfo>();
    private readonly Dictionary<string,string> _backgroundWindowIdentities=new(StringComparer.OrdinalIgnoreCase);
    private int _runningSnapshotRevision;
    private int _runningReadQueued;
    private IReadOnlyDictionary<string,string?>? _lastExecutableIdentities;
    public void RequestRunningApplicationsRefresh()
    {
        var token=_indicatorCts?.Token??CancellationToken.None;
        if(token.IsCancellationRequested)return;
        System.Threading.Interlocked.Increment(ref _runningSnapshotRevision);
        if(_shutdown||System.Threading.Interlocked.Exchange(ref _runningReadQueued,1)!=0)return;
        _=Task.Run(async()=>
        {
            int revision=0;
            try
            {
                do
                {
                    await Task.Delay(120,token);
                    if(_shutdown)return;
                    revision=System.Threading.Volatile.Read(ref _runningSnapshotRevision);
                    try{RefreshRunningApplications();}catch(Exception error){System.Diagnostics.Debug.WriteLine(error);}
                }while(!_shutdown&&revision!=System.Threading.Volatile.Read(ref _runningSnapshotRevision));
            }
            catch(OperationCanceledException){}
            finally
            {
                System.Threading.Interlocked.Exchange(ref _runningReadQueued,0);
                if(!_shutdown&&!token.IsCancellationRequested&&revision!=System.Threading.Volatile.Read(ref _runningSnapshotRevision))RequestRunningApplicationsRefresh();
            }
        });
    }


    private void RefreshRunningApplications()=>ReadRunningSnapshot(System.Threading.Volatile.Read(ref _runningSnapshotRevision));
    private void ReadRunningSnapshot(int revision)
    {
        if(_appServices==null||_shutdown)return;
        var pinnedSnapshot=System.Threading.Volatile.Read(ref _pinnedExecutables);
        var windows=_appServices.WindowPreviewService.FindTaskbarWindows();
        var candidates=windows.Select(w=>w.ExecutablePath).Concat(pinnedSnapshot).Concat(System.Threading.Volatile.Read(ref _observedExecutables)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var processes=_appServices.WindowPreviewService.FindRunningExecutablePaths(candidates);
        var backgroundWindows=_appServices.WindowPreviewService.FindBackgroundApplicationWindows(candidates);
        IReadOnlyDictionary<string,string?> identities=_appServices.WindowPreviewService.PrepareExecutableIdentitiesAsync(candidates.Concat(windows.Select(w=>w.ApplicationIdentity).OfType<string>()).Concat(System.Threading.Volatile.Read(ref _observedApplicationIds))).GetAwaiter().GetResult();
        Avalonia.Threading.Dispatcher.UIThread.Post(async()=>
        {
            if(_shutdown||revision!=System.Threading.Volatile.Read(ref _runningSnapshotRevision))return;
            var currentPins=System.Threading.Volatile.Read(ref _pinnedExecutables);
            if(!ReferenceEquals(pinnedSnapshot,currentPins))
            {
                // A pin/unpin landed after the background snapshot. Prepare a new
                // map off-thread before displaying either section, never fall back
                // to an unverified path from an obsolete map.
                try{identities=await _appServices.WindowPreviewService.PrepareExecutableIdentitiesAsync(candidates.Concat(currentPins).Concat(windows.Select(w=>w.ApplicationIdentity).OfType<string>()).Concat(System.Threading.Volatile.Read(ref _observedApplicationIds)));}
                catch(Exception error){System.Diagnostics.Debug.WriteLine(error);return;}
                if(_shutdown||revision!=System.Threading.Volatile.Read(ref _runningSnapshotRevision))return;
                if(!ReferenceEquals(currentPins,System.Threading.Volatile.Read(ref _pinnedExecutables))){RequestRunningApplicationsRefresh();return;}
            }
            ApplyRunningWindows(windows,identities,processes,backgroundWindows);
        });
    }
    /// <summary>One consistent snapshot drives both indicators and unpinned applications. Called on the UI thread.</summary>
    private readonly Dictionary<IntPtr,object> _windowIconOwners=new();
    private string[] _observedApplicationIds=Array.Empty<string>();
    private readonly HashSet<IntPtr> _publishedWindowIconHandles=new();
    public object? FindWindowIconOwner(IntPtr window)=>_windowIconOwners.TryGetValue(window,out var owner)?owner:null;
    public IntPtr[] WindowIconHandles=>_windowIconOwners.Keys.ToArray();
    public void ApplyRunningWindows(IReadOnlyList<RunningWindowInfo> windows, IReadOnlyDictionary<string,string?>? identities=null,
        IReadOnlyList<string>? runningProcessPaths=null,IReadOnlyList<RunningWindowInfo>? backgroundWindows=null)
    {
        if (_shutdown || _appServices == null) return;
        if(runningProcessPaths!=null)_runningProcessPaths=runningProcessPaths;
        if(backgroundWindows!=null||runningProcessPaths!=null)
            _backgroundApplicationWindows=backgroundWindows??Array.Empty<RunningWindowInfo>();
        identities??=_appServices.WindowPreviewService.PrepareExecutableIdentitiesAsync(windows.Select(w=>w.ExecutablePath).Concat(_runningProcessPaths).Concat(Items.SelectMany(i=>ApplicationIdentity.Inputs(i.Item))).Concat(windows.Select(w=>w.ApplicationIdentity).OfType<string>()).Concat(_appServices.DockService.GetDock().RecentApplications.Select(r=>r.Identity))).GetAwaiter().GetResult();
        _lastExecutableIdentities=identities;
        string? ResolvedInput(string? path)=>path!=null&&identities.TryGetValue(path,out var identity)?identity:path;
        string PathKey(string path)=>ApplicationIdentity.Normalize(ResolvedInput(path) is {} resolved&&Path.IsPathFullyQualified(resolved)?resolved:path);
        var liveProcessPaths=_runningProcessPaths.SelectMany(path=>new[]{PathKey(path),ApplicationIdentity.Normalize(path)}).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var windowPaths=windows.GroupBy(w=>PathKey(w.ExecutablePath)).ToArray();
        foreach(var key in _backgroundWindowIdentities.Keys.Where(key=>!liveProcessPaths.Contains(key)&&!windowPaths.Any(group=>group.Key==key)).ToArray())_backgroundWindowIdentities.Remove(key);
        foreach(var group in windowPaths)
        {
            var ids=group.Select(w=>w.ApplicationIdentity).Where(id=>id?.StartsWith(ShellApplicationIdentityMap.AppIdPrefix,StringComparison.OrdinalIgnoreCase)==true).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if(ids.Length==1)_backgroundWindowIdentities[group.Key]=ids[0]!;
            else if(ids.Length>1)_backgroundWindowIdentities.Remove(group.Key);
        }
        foreach(var item in Items)
        {
            var current=ApplicationIdentity.Resolved(item.Item,ResolvedInput);
            if(current?.StartsWith(ShellApplicationIdentityMap.AppIdPrefix,StringComparison.OrdinalIgnoreCase)==true&&windows.Any(w=>ApplicationIdentity.Matches(w.ApplicationIdentity,current)))
                foreach(var path in ApplicationIdentity.Inputs(item.Item))_backgroundWindowIdentities[ApplicationIdentity.Normalize(path)]=current;
        }
        string? Identity(string? path)
        {
            var resolved=ResolvedInput(path);
            if(path!=null&&resolved?.StartsWith(ShellApplicationIdentityMap.AppIdPrefix,StringComparison.OrdinalIgnoreCase)!=true
                &&(_backgroundWindowIdentities.TryGetValue(ApplicationIdentity.Normalize(path),out var known)||_backgroundWindowIdentities.TryGetValue(PathKey(path),out known)))return known;
            return resolved;
        }
        LearnKnownApplicationAliases(windows,ResolvedInput);
        var groups = windows.Where(w => w.Handle != IntPtr.Zero && !string.IsNullOrWhiteSpace(w.ExecutablePath))
            .GroupBy(w => ApplicationIdentity.Normalize(Identity(w.ApplicationIdentity ?? w.ExecutablePath)!), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var pinned=Items.ToDictionary(item=>item,item=>ApplicationIdentity.Resolved(item.Item,Identity));
        var knownProcesses=System.Threading.Volatile.Read(ref _observedExecutables)
            .Concat(Items.SelectMany(item=>ApplicationIdentity.Inputs(item.Item)))
            .Concat(_appServices.DockService.GetDock().RecentApplications.Select(r=>r.ExecutablePath))
            .Concat(windows.Select(w=>w.ExecutablePath)).Select(PathKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // A background app can keep its icon if it still owns a real main
        // window. Process paths alone can match resident helpers or shared hosts.
        foreach(var window in _backgroundApplicationWindows)
        {
            if(window.Handle==IntPtr.Zero||!knownProcesses.Contains(PathKey(window.ExecutablePath)))continue;
            var key=ApplicationIdentity.Normalize(Identity(window.ApplicationIdentity??window.ExecutablePath)!);
            groups.TryAdd(key,window with{Handle=IntPtr.Zero});
        }
        var runningIdentities=groups.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var path in _runningProcessPaths)
            if(knownProcesses.Contains(PathKey(path)))
                runningIdentities.Add(ApplicationIdentity.Normalize(Identity(path)!));
        foreach(var item in Items)
        {
            // Runtime identity belongs to the VM, the launch model and icon source
            // stay intact. This also supports shortcuts to packaged/brokered apps.
            item.RefreshWindowIdentity(pinned[item]);
            var key=pinned[item] is {} id?ApplicationIdentity.Normalize(id):null;
            item.IsRunning=item.ShowIndicator&&key!=null&&runningIdentities.Contains(key);
            var window=item.IsRunning&&key!=null?groups.GetValueOrDefault(key):null;
            RefreshPinnedTaskbarIcon(item,window is {Handle:var handle}&&handle!=IntPtr.Zero?window:null);
        }
        RefreshPinnedApplicationSection();
        bool changed=UpdateSections(windows,groups,pinned,Identity);
        System.Threading.Volatile.Write(ref _observedApplicationIds,_appServices.DockService.GetDock().RecentApplications.Select(r=>r.Identity).ToArray());
        System.Threading.Volatile.Write(ref _observedExecutables,windows.Select(w=>w.ExecutablePath)
            .Concat(RunningApps.Select(app=>app.ExecutablePath))
            .Concat(_appServices.DockService.GetDock().RecentApplications.Select(app=>app.ExecutablePath))
            // Keep proven live candidates across pin/unpin even when the app
            // has closed its last window and pinning removed its recent entry.
            .Concat(_runningProcessPaths.Where(path=>knownProcesses.Contains(PathKey(path))))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        _windowIconOwners.Clear();
        foreach(var window in windows)
        {
            var key=ApplicationIdentity.Normalize(Identity(window.ApplicationIdentity??window.ExecutablePath)!);
            object? owner=Items.FirstOrDefault(item=>ApplicationIdentity.Matches(pinned[item],key));
            if(owner==null&&_runningAppsByPath.TryGetValue(key,out var running))owner=running;
            if(window.IsMinimized&&_minimizedByHandle.TryGetValue(window.Handle,out var minimized))owner=minimized;
            if(owner!=null)_windowIconOwners[window.Handle]=owner;
        }
        if(!_publishedWindowIconHandles.SetEquals(_windowIconOwners.Keys))
        {
            _publishedWindowIconHandles.Clear();_publishedWindowIconHandles.UnionWith(_windowIconOwners.Keys);
            OnPropertyChanged(nameof(WindowIconHandles));
        }
        PruneTaskbarIcons();
        if (changed)
        {
            HasRunningApps = RunningApps.Count > 0;
            RepositionAction?.Invoke();
            PreviewDismissAction?.Invoke();
        }
    }
    private void LoadRunningIcon(RunningAppViewModel vm,IntPtr windowHandle)
    {
        RefreshTaskbarIcon(vm,windowHandle,vm.WindowIdentity,vm.ExecutablePath,vm.ExecutablePath,image=>{vm.OriginalIcon=image;vm.Icon=image;});
    }
    public void Shutdown()
    {
        _shutdown = true;if(_appServices!=null)_appServices.IconGateway.IconsInvalidated-=OnIconsInvalidated;
        _desktopWatcher?.Dispose();
        _desktopWatcher = null;
        if (_appServices != null)
            _appServices.LocalizationService.RemoveListener(UpdateDockUI);
        _indicatorCts?.Cancel();
        _indicatorCts?.Dispose();
        _indicatorCts = null;
    }
}
