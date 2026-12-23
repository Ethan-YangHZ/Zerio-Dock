using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Adapters;
using CedroModernDock.ViewModels;
namespace CedroModernDock.Views;
public partial class LaunchpadWindow:Window
{
    private readonly AppServices? _services;
    private GlassSurface? _glassSurface;
    private readonly LaunchpadService? _launchpad;
    private readonly MainWindowViewModel? _icons;
    private readonly Dictionary<DockFolderItemModel,DockItemViewModel> _cache=new();
    private readonly Avalonia.Threading.DispatcherTimer _releaseEntries = new()
        { Interval = TimeSpan.FromSeconds(12) };
    private bool _entriesReleased;
    private CancellationTokenSource? _pageAnimation;
    private int _columns=7;
    private DockItemViewModel? _pressed,_target;
    private Point _pressPoint;
    private bool _dragging;
    private bool _pinningDrag;
    public Action<PixelPoint?>? DockDragChanged { get; set; }
    public Func<DockFolderItemModel,PixelPoint,Task<bool>>? PinToDock { get; set; }
    internal Action<string> CopyItemToClipboard { get; set; } = WindowsShellActions.CopyFileSystemItem;
    private IPointer? _pointer;
    private DockItemViewModel[] _visible=Array.Empty<DockItemViewModel>();
    public LaunchpadWindow()
    {
        InitializeComponent();
        ShowNewMenu=ShowThemedNewMenu;
        this.ExcludeFromTaskSwitcher();
        InitializeExternalDrop();
        InitializeOutsideDismiss();
        _glassSurface=new GlassSurface(this,LaunchpadSurface,()=>0);
        PropertyChanged += (_, args) =>
        {
            // A dismissed backdrop stays suppressed across layout and opacity changes.
            if (args.Property == IsVisibleProperty && IsVisible && !_closingBrowser && !_hideAfterGenie)
                _glassSurface.SetPresentationVisible(true);
        };
        Closed+=(_,_)=>_newMenu?.Close();
    }
    public LaunchpadWindow(AppServices services,DesktopEntryDeletionService? desktopDeletion=null):this()
    {
        _services=services;_launchpad=new(services.DockService);_icons=new(services,listenForLocalization:false);
        if(desktopDeletion!=null)_desktopDeletion=desktopDeletion;
        services.IconGateway.IconsInvalidated+=OnSharedIconsInvalidated;
        SizeChanged+=(_,_)=>Refresh();
        _releaseEntries.Tick += (_, _) => ReleaseHiddenEntries();
        PropertyChanged += (_, args) =>
        {
            if (args.Property != IsVisibleProperty) return;
            _releaseEntries.Stop();
            if (IsVisible)
            {
                if (_entriesReleased) Refresh();
                return;
            }
            OptionsBar.IsVisible=false;ActionStatus.IsVisible=false;
            _newMenu?.Close();
            FinishRename(false,false);
            ResetGesture();
            if (!_outsideClosed) _releaseEntries.Start();
        };
        BrowserItems.AddHandler(PointerPressedEvent,OnEntryPress,RoutingStrategies.Bubble,true);
        BrowserItems.AddHandler(PointerMovedEvent,OnEntryMove,RoutingStrategies.Tunnel,true);
        BrowserItems.AddHandler(PointerReleasedEvent,OnEntryRelease,RoutingStrategies.Tunnel,true);
        BrowserItems.AddHandler(PointerCaptureLostEvent,(_,e)=>{if(ReferenceEquals(e.Source,EntryGrid))ResetGesture();},RoutingStrategies.Bubble,true);
    }
    public Action? OpenSettingsRequested { get; set; }
    private bool _adding;
    public Action<IntPtr,string,int,int> ShowNewMenu {get;set;}
    private long _deactivatedAt;
    public bool DismissedByOutsideClick => _deactivatedAt!=0 && Stopwatch.GetElapsedTime(_deactivatedAt).TotalMilliseconds<250;
    public static (Size Size,PixelPoint Position) CompactPlacement(PixelRect area,double scaling)
    {
        var size=new Size(Math.Min(956,area.Width/scaling),Math.Min(658,area.Height/scaling));
        return(size,new PixelPoint(area.X+(int)Math.Round((area.Width-size.Width*scaling)/2),
            area.Y+(int)Math.Round((area.Height-size.Height*scaling)/2)));
    }
    public async void OpenFor(Window dock)
    {
        if(IsGenieTransitioning)return;
        var screen=dock.Screens.ScreenFromWindow(dock)??dock.Screens.Primary;
        if(screen!=null)
        {
            var placement=CompactPlacement(screen.WorkingArea,screen.Scaling);
            MinWidth=Math.Min(480,placement.Size.Width);MinHeight=Math.Min(380,placement.Size.Height);
            LaunchpadSurface.Margin=new Thickness(Math.Min(56,placement.Size.Width*.062),Math.Min(40,placement.Size.Height*.062));
            Width=placement.Size.Width;Height=placement.Size.Height;Position=placement.Position;
        }
        ResetGesture();
        EntryScroll.Offset=default;
        _launchpad!.Migrate();_deactivatedAt=0;
        IsGenieTransitioning=GenieTransition!=null;_hideAfterGenie=false;
        if(IsGenieTransitioning)Opacity=0;
        _category=-1;
        SearchBox.Clear();
        try
        {
            bool rebuilding = _entriesReleased;
            Topmost=true;
            Show();
            if (!rebuilding || _entriesReleased) Refresh();
            // First-show placement and DPI negotiation can change the actual client size.
            // Center the final borderless window before starting the live spring.
            UpdateLayout();
            if(screen!=null)Position=new PixelPoint(screen.WorkingArea.X+(int)Math.Round((screen.WorkingArea.Width-ClientSize.Width*screen.Scaling)/2),
                screen.WorkingArea.Y+(int)Math.Round((screen.WorkingArea.Height-ClientSize.Height*screen.Scaling)/2));
            if(GenieTransition!=null)
            {
                _pageAnimation?.Cancel();DirectoryGroups.Opacity=1;UpdateLayout();
                SearchBox.Focus();
                await GenieTransition(this,false);
            }
        }
        catch(Exception error){Debug.WriteLine(error);}
        finally
        {
            IsGenieTransitioning=false;
            if (_hideAfterGenie)
            {
                _hideAfterGenie=false;
                Hide();
            }
            else
            {
                ResetBrowserVisuals();
                if(IsVisible&&!_outsideClosed&&!_outsideDismiss.IsEnabled&&!_externalDrop&&!_adding){Activate();SearchBox.Focus();}
            }
        }
    }
    public void ApplyTheme()
    {
        if (_glassSurface is { IsEnabled:false }) _glassSurface.SetEnabled(true);
    }
    private void ReleaseHiddenEntries()
    {
        if (IsVisible || _outsideClosed) { _releaseEntries.Stop(); return; }
        if (_adding || _externalDrop || _dragging || _pressed != null ||
            _renameEditor != null || IsGenieTransitioning) return;
        _releaseEntries.Stop();
        _entriesReleased = true;
        _glassSurface?.ReleaseHiddenBackdrop();
        // Keep search, selection and the underlying model. Shared icons belong to their owners.
        EntryGrid.ItemsSource = null;
        OtherGrid.ItemsSource = null;
        Suggestions.ItemsSource = null;
        _visible = Array.Empty<DockItemViewModel>();
        _cache.Clear();
    }

    public void Refresh()
    {
        if(_launchpad==null||_icons==null||(_entriesReleased && !IsVisible))return;
        _entriesReleased = false;
        if(_renameEditor!=null){if(_renameItem!=null&&_launchpad.Model.Entries.Contains(_renameItem)&&_renameItem.Path==_renameSourcePath)return;FinishRename(false,false);}
        ApplyTheme();
        _columns=_listMode ? 1 : Math.Clamp((int)((Width-LaunchpadSurface.Margin.Left*2-57)/100), 2, 7);
        _launchpad.Migrate();
        var matches=DirectoryEntries(out int split);
        foreach(var stale in _cache.Keys.Where(i=>!_launchpad.Model.Entries.Contains(i)).ToArray())_cache.Remove(stale);
        _visible=matches.Select(item=>
        {
            if(!_cache.TryGetValue(item,out var vm))_cache[item]=vm=_icons.CreateItemViewModel(item,_services!.LocalizationService)!;
            _icons.RefreshLaunchpadItem(vm);return vm;
        }).ToArray();
        LayoutDirectory(split);
        EmptyText.Text=_launchpad.Model.Entries.Count==0?"点击右上角更多，添加项目。":"没有匹配的项目";
        EmptyText.IsVisible=matches.Count==0;UpdateSelection();UpdateBrowser();AnimatePage();
    }
    private async void AnimatePage()
    {
        _pageAnimation?.Cancel();_pageAnimation?.Dispose();_pageAnimation=new();
        if(IsGenieTransitioning||!IsVisible||TryGetPlatformHandle()?.HandleDescriptor!="HWND"||CedroModernDock.Infrastructure.Windows.Native.WindowsMotionPreferences.ReduceMotion)return;
        var animation=new Avalonia.Animation.Animation{Duration=TimeSpan.FromMilliseconds(120),Children={
            new Avalonia.Animation.KeyFrame{Cue=new Avalonia.Animation.Cue(0),Setters={new Avalonia.Styling.Setter(OpacityProperty,.7)}},
            new Avalonia.Animation.KeyFrame{Cue=new Avalonia.Animation.Cue(1),Setters={new Avalonia.Styling.Setter(OpacityProperty,1d)}}}};
        try{await animation.RunAsync(DirectoryGroups,_pageAnimation.Token);}catch(OperationCanceledException){}
    }
    private void OnSearch(object? sender,TextChangedEventArgs e){EntryScroll.Offset=default;Refresh();}
    private void OnClose(object? sender,RoutedEventArgs e)=>Hide();
    private void OnLaunch(object? sender,RoutedEventArgs e)
    {
        if(_closingBrowser||_adding||_renameEditor!=null||_dragging || sender is not Button{DataContext:DockItemViewModel vm})return;
        if(_selectionGesture){_selectionGesture=false;return;}if(_bulkMode){SelectEntry(vm);return;}OpenItem(vm.Item);
    }
    private void OpenItem(DockItem item)
    {
        try
        {
            if(item.Path==LaunchpadService.SettingsPath){Hide();OpenSettingsRequested?.Invoke();return;}
            if(Uri.TryCreate(item.Path,UriKind.Absolute,out var uri)&&uri.Scheme is "http" or "https")
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});
            else if (!_services!.ItemActionService.Execute(item,()=>{})) return;
            if (item is DockFolderItemModel { EntryId: {} id })
            {
                _recentIds.Remove(id);
                _recentIds.Insert(0,id);
                if(_recentIds.Count>7)_recentIds.RemoveAt(7);
            }
            ItemLaunched?.Invoke(item);
            Hide();
        }
        catch(Exception error){EmptyText.Text=error.Message;EmptyText.IsVisible=true;}
    }
    private void OnKeys(object? sender,KeyEventArgs e)
    {
        if(_adding||_closingBrowser){e.Handled=true;return;}
        if(_renameEditor!=null)return;
        if(e.Key==Key.A&&e.KeyModifiers.HasFlag(KeyModifiers.Control)&&(_bulkMode||e.Source is not TextBox)){_bulkMode=true;OnSelectAll(sender,e);e.Handled=true;return;}
        if(e.Key==Key.Escape&&_bulkMode){_bulkMode=false;_selection.Clear();Refresh();e.Handled=true;return;}
        if(e.Key==Key.Escape && _dragging){ResetGesture();e.Handled=true;return;}
        if(e.Key==Key.Escape){if(!ResetFilter())Hide();e.Handled=true;return;}
        if (e.Source is Button {DataContext:DockItemViewModel focused} && e.Key == Key.Enter)
        {
            if (_bulkMode) SelectEntry(focused); else OpenItem(focused.Item);
            e.Handled=true;
            return;
        }
        var buttons=DirectoryGroups.GetVisualDescendants().OfType<Button>().Where(b=>b.DataContext is DockItemViewModel).ToArray();
        if(buttons.Length==0)return;
        int index=Array.FindIndex(buttons,b=>b.IsFocused);
        if(e.Key is Key.Enter or Key.Space&&_bulkMode){SelectEntry(_visible[Math.Max(0,index)]);e.Handled=true;return;}if(e.Key==Key.Enter){OpenItem(_visible[Math.Max(0,index)].Item);e.Handled=true;return;}
        if(e.Source is TextBox && e.Key is Key.Left or Key.Right)return;
        int delta=e.Key switch{Key.Left=>-1,Key.Right=>1,Key.Up=>-_columns,Key.Down=>_columns,_=>0};
        if(delta!=0){var target=buttons[Math.Clamp(index<0?0:index+delta,0,buttons.Length-1)];target.Focus();target.BringIntoView();e.Handled=true;}
    }
    private void OnEntryPress(object? sender,PointerPressedEventArgs e)
    {
        if(_adding||_closingBrowser){e.Handled=true;return;}
        if(IsRenameInput(e.Source as Visual))return;
        if(_renameEditor!=null){_selectionGesture=true;FinishRename(true);e.Handled=true;return;}
        if(_pinningDrag){e.Handled=true;return;}
        if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)return;
        var visual=e.Source as Visual;var button=visual as Button??visual?.FindAncestorOfType<Button>();
        _selectionGesture=false;
        if(button?.DataContext is DockItemViewModel selected&&(e.KeyModifiers.HasFlag(KeyModifiers.Control)||e.KeyModifiers.HasFlag(KeyModifiers.Shift))){SelectEntry(selected,e.KeyModifiers.HasFlag(KeyModifiers.Control),e.KeyModifiers.HasFlag(KeyModifiers.Shift));_selectionGesture=true;e.Handled=true;return;}
        _pointer=e.Pointer;_pressed=button?.DataContext as DockItemViewModel;_pressPoint=e.GetPosition(this);_dragging=false;
    }
    private void OnEntryMove(object? sender,PointerEventArgs e)
    {
        if(_pressed==null||!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)return;
        if(!_dragging&&Math.Abs(e.GetPosition(this).X-_pressPoint.X)+Math.Abs(e.GetPosition(this).Y-_pressPoint.Y)>6){_dragging=true;e.Pointer.Capture(EntryGrid);}
        if(!_dragging)return;
        _dragPoint=e.GetPosition(this);
        UpdateDragFeedback(_dragPoint);
        UpdateDragPageHover(_dragPoint);
        DockDragChanged?.Invoke(this.PointToScreen(_dragPoint));
        e.Handled=true;
    }
    private async void OnEntryRelease(object? sender,PointerReleasedEventArgs e)
    {
        bool dragged=_dragging;
        if(dragged)e.Handled=true;
        try
        {
            if(dragged && _pressed?.Item is DockFolderItemModel item)
            {
                var point=e.GetPosition(this);
                UpdateDragFeedback(point);
                if(!new Rect(Bounds.Size).Contains(point) && PinToDock!=null)
                {
                    _pinningDrag=true;
                    await PinToDock(item,this.PointToScreen(point));
                }
                else if(_target?.Item is DockFolderItemModel target)
                {
                    _byName=false;_manualOrder=true;SortButton.Content="按名称排列";
                    if(_bulkMode&&item.EntryId!=null&&_selection.Selected.Contains(item.EntryId))
                        _launchpad!.GroupSelected(_selection.Selected,_launchpad.Model.Entries.IndexOf(target));
                    else _launchpad!.Move(item,target);
                }
                Refresh();
            }
        }
        catch(Exception error){EmptyText.Text=error.Message;EmptyText.IsVisible=true;}
        finally
        {
            _pinningDrag=false;
            // Release capture only after the drop has saved; never convert a drag to a launch.
            if(dragged)ResetGesture();
            else{_pointer=null;_pressed=null;_target=null;}
            _dragging=dragged;
            Avalonia.Threading.Dispatcher.UIThread.Post(()=>_dragging=false);
        }
    }
    private void ResetGesture()
    {
        _dragPageTimer?.Stop();_dragPageDirection=0;DragGhost.IsVisible=false;DragPreviousHint.IsVisible=false;DragNextHint.IsVisible=false;
        var pointer=_pointer;_pointer=null;_pressed=null;_target=null;_dragging=false;
        pointer?.Capture(null);
        DockDragChanged?.Invoke(null);
        foreach(var button in BrowserItems.GetVisualDescendants().OfType<Button>()){button.Opacity=1;button.Classes.Remove("dropTarget");}
    }
    private void OnEntryContext(object? sender,ContextRequestedEventArgs e)
    {
        if(e.Handled||IsRenameInput(e.Source as Visual))return;
        var visual=e.Source as Visual;var button=visual as Button??visual?.FindAncestorOfType<Button>();
        if(button?.DataContext is not DockItemViewModel{Item:DockFolderItemModel item}vm)return;
        var open=new MenuItem{Header="打开"};open.Click+=(_,_)=>OpenItem(item);
        bool hasFileSystemItem=File.Exists(item.Path)||Directory.Exists(item.Path);
        var location=new MenuItem{Header="打开文件所在的位置",IsEnabled=hasFileSystemItem};
        location.Click+=async(_,_)=>
        {
            if(_adding)return;_adding=true;
            try
            {
                var path=await Task.Run(()=>WindowsShellActions.ResolveLocationPath(item));
                if(path==null){ActionStatus.Text="文件已不存在或没有可打开的位置，请刷新后重试。";return;}
                WindowsShellActions.ShowLocation(path);Hide();
            }
            catch(Exception error){ActionStatus.Text="无法打开文件所在的位置："+error.Message;}
            finally{_adding=false;}
        };
        var pin=new MenuItem{Header="固定到 Dock",IsEnabled=true};
        pin.Click+=async(_,_)=>{try{
            var identities=await _services!.WindowPreviewService.PreparePinningIdentitiesAsync(_services.DockService,CedroModernDock.Core.Application.ApplicationIdentity.Inputs(item));
            string? Identity(string? path)=>path!=null&&identities.TryGetValue(path,out var identity)?identity:path;
            new DockPinningService(_services.DockService,Identity).PinLaunchpadEntry(item,_services.DockService.GetItems().Count);Changed?.Invoke();
        }catch(Exception error){EmptyText.Text=error.Message;}};
        var remove=new MenuItem{Header="从启动台移除",IsEnabled=item.Path!=LaunchpadService.SettingsPath};remove.Click+=(_,_)=>{try{_launchpad!.Remove(item);Refresh();}catch(Exception error){EmptyText.Text=error.Message;}};
        var rename=new MenuItem{Header="重命名…",IsEnabled=item.Path!=LaunchpadService.SettingsPath};
        rename.Click+=(_,_)=>BeginRenameEntry(item,button);
        var source=_desktopDeletion.ResolvePath(item);
        var delete=new MenuItem{Header="删除桌面文件（移至回收站）",IsEnabled=source!=null};
        delete.Click+=async(_,_)=>await DeleteDesktopEntry(item);
        var entries=new List<Control>{open,location};
        if(hasFileSystemItem)
        {
            var copy=new MenuItem{Header="复制"};
            copy.Click+=(_,_)=>
            {
                try{CopyItemToClipboard(item.Path);}
                catch(Exception error){ActionStatus.Text="复制失败："+error.Message;}
            };
            entries.Add(copy);
        }
        entries.AddRange(new Control[]{pin,rename,remove,new Separator(),delete});
        BrowserMenu(entries.ToArray()).Open(button);e.Handled=true;
    }
    public Action? Changed{get;set;}
    private void OnNew(object? sender,RoutedEventArgs e)
    {
        if(_adding||_dragging||!FinishRename(true))return;
        _adding=true;
        try
        {
            var point=NewButton.PointToScreen(new Point(0,NewButton.Bounds.Height));
            ShowNewMenu(TryGetPlatformHandle()?.Handle??IntPtr.Zero,Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),point.X,point.Y);
        }
        catch(Exception error){ActionStatus.Text="无法新建："+error.Message;ActionStatus.IsVisible=true;}
        finally{if(_newMenu?.IsOpen!=true){_adding=false;ResumeOutsideDismiss();}}
    }
    private void OnAdd(object? sender,RoutedEventArgs e)
    {
        var file=new MenuItem{Header="文件、程序或快捷方式…"};file.Click+=async(_,_)=>await AddPath(false);
        var folder=new MenuItem{Header="文件夹…"};folder.Click+=async(_,_)=>await AddPath(true);
        var modules=new MenuItem{Header="Windows 模块…"};modules.Click+=async(_,_)=>await AddWindowsModules();
        var web=new MenuItem{Header="网址…"};web.Click+=async(_,_)=>await AddWeb();
        var refresh=new MenuItem{Header="刷新图标"};refresh.Click+=(_,_)=>{_icons!.RefreshShellIcons();foreach(var vm in _cache.Values){vm.IconSourceKey=null;vm.SetIcon(null);}Refresh();Changed?.Invoke();ActionStatus.Text="正在重新读取来源图标。";};
        BrowserMenu(file,folder,web,modules,refresh).Open(AddButton);
    }
    private async Task AddPath(bool folder)
    {
        _adding=true;
        try
        {
            IEnumerable<IStorageItem> selected=folder?await StorageProvider.OpenFolderPickerAsync(new(){Title="添加文件夹",AllowMultiple=true}):await StorageProvider.OpenFilePickerAsync(new(){Title="添加启动项",AllowMultiple=true});
            var paths=selected.Select(i=>i.TryGetLocalPath()).Where(p=>p!=null).Cast<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var additions=await Task.Run(()=>paths.Select(path=>new LaunchpadAddition(Path.GetFileName(path),path,DesktopDirectoryWatcher.ResolveShortcutExecutable(path))).ToArray());
            var result=_launchpad!.AddMany(additions);ActionStatus.Text=$"添加 {result.Added} 项，重复 {result.Duplicates} 项。";
            Refresh();
        }
        catch(Exception error){EmptyText.Text=error.Message;EmptyText.IsVisible=true;}
        finally{_adding=false;}
    }
    private async Task AddWindowsModules()
    {
        if(_adding)return;_adding=true;
        try{await AddWindowsModulesWindow.Open(_services!,()=>{Refresh();Changed?.Invoke();},this,_launchpad);Refresh();}
        catch(Exception error){ActionStatus.Text=error.Message;}
        finally{_adding=false;}
    }
    private async Task AddWeb()
    {
        _adding=true;
        var dialog=new AddWebsiteWindow(_launchpad!){Icon=Icon};
        try{await dialog.ShowDialog(this);Refresh();}finally{_adding=false;}
    }
    protected override void OnClosed(EventArgs e){_releaseEntries.Stop();ResetGesture();if(_services!=null)_services.IconGateway.IconsInvalidated-=OnSharedIconsInvalidated;_pageAnimation?.Cancel();_pageAnimation?.Dispose();_icons?.Shutdown();base.OnClosed(e);}
    private void OnSharedIconsInvalidated()=>Avalonia.Threading.Dispatcher.UIThread.Post(()=>{if(_outsideClosed)return;foreach(var vm in _cache.Values){vm.IconSourceKey=null;vm.SetIcon(null);}Refresh();});}
