using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Native;
using CedroModernDock.ViewModels;

namespace CedroModernDock.Views;

public partial class MainWindow : Window
{
    private GlassSurface? _glassSurface;
    private LaunchpadWindow? _launchpadWindow;
    private void OnLaunchpadClick(object? sender,RoutedEventArgs e)
        =>ToggleLaunchpad(false);
    private void OnLaunchpadShortcut()=>Dispatcher.UIThread.Post(()=>{if(!_dockClosed)ToggleLaunchpad(true);});
    private void ToggleLaunchpad(bool fromShortcut)
    {
        if(_appServices==null)return;
        if(_launchpadWindow is {IsVisible:true}){if(!_launchpadWindow.ResetFilter())_launchpadWindow.Hide();ScheduleAutoHide();return;}
        if(!fromShortcut&&_launchpadWindow?.DismissedByOutsideClick==true)return;
        if(_launchpadWindow==null)
        {
            _launchpadWindow=new LaunchpadWindow(_appServices){GenieTransition=AnimateBrowserAsync,ItemLaunched=BounceBrowserItem,OpenSettingsRequested=()=>{if(DataContext is MainWindowViewModel settingsVm)OpenSettings(settingsVm);},DockDragChanged=UpdateLaunchpadDockDrag,PinToDock=PinLaunchpadDropAsync,Changed=()=>{if(DataContext is MainWindowViewModel model){model.UpdateDockUI();model.RefreshDesktopEntries();}}};

            _launchpadWindow.Closed+=(_,_)=>_launchpadWindow=null;
            _launchpadWindow.PropertyChanged+=(_,args)=>{if(args.Property==IsVisibleProperty)ScheduleAutoHide();};
        }
        if(_autoConfigured)StartSlide(true);

        try{HidePreview();_launchpadWindow.OpenFor(this);}
        catch(Exception error){UpdateStatus("启动台无法打开："+error.Message);}
    }
    private DockWindowBehavior? _dockBehavior;
    private ForegroundWindowMonitor? _foregroundMonitor;
    private int _shellLayerQueued;
    private void QueueShellLayerRefresh(){
        if(_dockClosed||System.Threading.Interlocked.Exchange(ref _shellLayerQueued,1)!=0)return;
        Dispatcher.UIThread.Post(()=>{System.Threading.Interlocked.Exchange(ref _shellLayerQueued,0);if(!_dockClosed){OnForegroundContext(ForegroundWindowMonitor.Read());_glassSurface?.Refresh();PrepareForegroundGenie();UpdateMinimizedThumbnails();}},DispatcherPriority.Background);
    }
    private AppServices? _appServices;
    public MainWindow()
    {
        InitializeComponent();
        InitializeIconSorting();
        InitializeDockLayout();
        InitializeAutoHide();
        InitializeExternalDrop();
        InitializeWave();
        InitializeClickBounce();
        InitializeAuroraCaption();
        InitializeMinimizedThumbnails();
        ContextRequested += OnDockContextRequested;
        AddHandler(PointerPressedEvent,(_,args)=>{if(args.Source is Visual visual && ReferenceEquals(visual.GetVisualRoot(),this))_activeMenu?.Close();},RoutingStrategies.Tunnel,true);
    }

    /// <summary>Receives the composed application services from the App composition root.</summary>
    public void SetAppServices(AppServices appServices) => _appServices = appServices;

    /// <summary>
    /// Once the native window is created and shown, grab its HWND and apply
    /// the dock-specific Win32 behavior (no-activate, no-taskbar, Win+D defense).
    /// Also applies the saved dock position from the positioning service.
    /// </summary>
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        InitializeInteractionDiagnostics();

        IPlatformHandle? handle = this.TryGetPlatformHandle();
        if (handle is { HandleDescriptor: "HWND" } && handle.Handle != IntPtr.Zero)
        {
            _dockBehavior = new DockWindowBehavior(handle.Handle, UpdateStatus);
            _dockBehavior.Apply();
            _systemReduceMotion=WindowsMotionPreferences.ReduceMotion;
            _dockBehavior.MotionPreferencesChanged=()=>Dispatcher.UIThread.Post(()=>{if(_dockClosed)return;_systemReduceMotion=WindowsMotionPreferences.ReduceMotion;RefreshAutoHide();});
            _dockBehavior.ShellRecreated=()=>Dispatcher.UIThread.Post(QueueDockPosition);
            if(_appServices!=null){_appServices.RevealControl.Changed+=OnRevealControlChanged;_appServices.RevealControl.Activate(_dockBehavior);_appServices.LaunchpadControl.Pressed+=OnLaunchpadShortcut;_appServices.LaunchpadControl.Activate(_dockBehavior);}
            _foregroundMonitor=new ForegroundWindowMonitor(_=>QueueShellLayerRefresh(),QueueShellLayerRefresh,
                hwnd=>{if(Dispatcher.UIThread.CheckAccess())OnSystemWindowMinimized(hwnd);else Dispatcher.UIThread.Post(()=>OnSystemWindowMinimized(hwnd));},
                ()=>{if(DataContext is MainWindowViewModel model)model.RequestRunningApplicationsRefresh();});
            OnForegroundContext(ForegroundWindowMonitor.Read());
        }

        // Initialize the dock ViewModel (loads items, starts indicator watcher).
        if (DataContext is MainWindowViewModel vm)
        {
            vm.OpenSettingsAction = () => OpenSettings(vm);
            vm.WindowTransitionAction = (item,window,minimize,apply)=>_ = StartWindowZoom(
                this.GetVisualDescendants().OfType<Button>().FirstOrDefault(b=>ReferenceEquals(b.DataContext,item)),window,minimize,apply);
            vm.RepositionAction = QueueDockPosition;
            vm.PreviewDismissAction = HidePreview;
            vm.PinnedAppLaunched = item =>
            {
                if (this.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => ReferenceEquals(button.DataContext, item)) is { } button)
                    BeginClickBounce(button);
            };
            vm.Items.CollectionChanged += OnPinnedItemsChanged;
            vm.RunningApps.CollectionChanged += OnPinnedItemsChanged;
            vm.MinimizedWindows.CollectionChanged += OnPinnedItemsChanged;
            vm.FolderItems.CollectionChanged += OnPinnedItemsChanged;
            vm.TerminalItems.CollectionChanged += OnPinnedItemsChanged;
            vm.PropertyChanged += OnDockViewModelChanged;
            vm.LaunchpadChangedAction=()=>_launchpadWindow?.Refresh();
            vm.Initialize();
            InitializeGenieCapture();
        }

        SizeChanged += OnDockSizeChanged;
        ScalingChanged += OnDockScreenChanged;
        Screens.Changed += OnDockScreenChanged;
        ApplyDockPosition(force: true);
        QueueDockPosition();
        _glassSurface ??= new GlassSurface(this, this.FindControl<Border>("DockSurface")!,
            () => AuroraOptions.Transparency, isDock: true);
        _glassSurface.SetPresentationVisible(VisibilityState != DockVisibilityState.Hidden);
        _glassSurface.EnableDockMaterial();
    }
    private readonly HashSet<RunningAppViewModel> _pendingRecentClicks=new();
    private async void OnRunningAppClicked(object? sender, RoutedEventArgs e)
    {
        if (_sorting || sender is not Button button || _appServices == null ||
            button.DataContext is not RunningAppViewModel vm || !_pendingRecentClicks.Add(vm)) return;
        using var click=DockInteractionDiagnostics.BeginClick("application",vm.WindowIdentity);
        try
        {
            var foreground=_appServices.WindowPreviewService.CaptureForegroundWindow();
            var windows=await _appServices.WindowPreviewService.FindOpenWindowsAsync(vm.WindowIdentity);
            if(_dockClosed||!ReferenceEquals(button.DataContext,vm))return;
            if(!_appServices.WindowPreviewService.ActivateApplication(windows, foreground,
                (window,minimize,apply)=>_ = StartWindowZoom(button,window,minimize,apply)))
            {
                var restored=await _appServices.WindowPreviewService.RestoreBackgroundApplicationAsync(vm.WindowIdentity);
                if(_dockClosed)return;
                if(restored==BackgroundApplicationRestoreResult.NotRunning)
                {
                    var shortcut=await _appServices.WindowPreviewService.FindLaunchShortcutAsync(vm.WindowIdentity);
                    if (!_dockClosed && ReferenceEquals(button.DataContext, vm))
                    {
                        if (shortcut == null && vm.WindowIdentity.StartsWith(ShellApplicationIdentityMap.AppIdPrefix, StringComparison.OrdinalIgnoreCase))
                        {
                            ShowDropFeedback("找不到可启动的应用快捷方式。");
                            return;
                        }
                        bool launched = _appServices.ItemActionService.Execute(new DockProgramItemModel(vm.Label, shortcut ?? vm.ExecutablePath), () => { });
                        if (launched) BeginClickBounce(button);
                    }
                }
                else if(restored==BackgroundApplicationRestoreResult.Unavailable)ShowDropFeedback("应用仍在后台运行，请从 Windows 托盘打开该应用。");
            }
            HidePreview();
        }
        catch (Exception error) { ShowDropFeedback(error.Message); }
        finally{_pendingRecentClicks.Remove(vm);}
    }

    private void HidePreview()
    {
        ClearAuroraCaption();
        ScheduleAutoHide();
    }

    private void UpdateStatus(string status)
    {
        if (DataContext is MainWindowViewModel vm)
            vm.StatusText = status;
    }

    /// <summary>Opens the settings window. Port of App.java openSettingsWindow().</summary>
    private void OpenSettings(MainWindowViewModel vm)
    {
        if (_appServices == null) return;
        SettingsWindow.Open(
            _appServices,
            this,
            dockRefreshAction: vm.UpdateDockUI);
    }

    protected override void OnClosed(EventArgs e)
    {
        _activeMenu?.Close();
        _launchpadWindow?.Close();
        _dockClosed = true;
        _overview?.Close();
        CancelWindowZooms();
        DisposeAutoHide();
        StopPositionAnimation();
        FinishSort(false);
        SizeChanged -= OnDockSizeChanged;
        ScalingChanged -= OnDockScreenChanged;
        Screens.Changed -= OnDockScreenChanged;
        HidePreview();
        if (DataContext is MainWindowViewModel vm)
        {
            vm.Items.CollectionChanged -= OnPinnedItemsChanged;
            vm.RunningApps.CollectionChanged -= OnPinnedItemsChanged;
            vm.MinimizedWindows.CollectionChanged -= OnPinnedItemsChanged;
            vm.FolderItems.CollectionChanged -= OnPinnedItemsChanged;
            vm.TerminalItems.CollectionChanged -= OnPinnedItemsChanged;
            vm.PinnedAppLaunched = null;
            vm.PropertyChanged -= OnDockViewModelChanged;
            vm.Shutdown();
        }
        _foregroundMonitor?.Dispose();
        if(_appServices!=null){_appServices.RevealControl.Changed-=OnRevealControlChanged;_appServices.RevealControl.Dispose();_appServices.LaunchpadControl.Pressed-=OnLaunchpadShortcut;_appServices.LaunchpadControl.Dispose();}
        _dockBehavior?.Dispose();
        _dockBehavior = null;
        base.OnClosed(e);
    }
}
