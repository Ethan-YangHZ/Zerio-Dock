using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using CedroModernDock.Core.Models;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Infrastructure.Windows.Adapters;
using CedroModernDock.ViewModels;

namespace CedroModernDock.Views;
public partial class MainWindow
{
    private async void OnDockContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Handled || _sorting || _appServices == null) return;
        var source = e.Source as Visual;
        var button = source as Button ?? source?.FindAncestorOfType<Button>();
        if (button != null)
        {
            if (button.DataContext is DockItemViewModel { Item: DockProgramItemModel or DockFolderItemModel } pinned)
            {
                e.Handled = true;
                var menu = await BuildItemMenu(pinned.Item, pinned.ExecutablePath, pinned.Label, pinned.WindowIdentity);
                if (!_dockClosed && ReferenceEquals(button.DataContext, pinned) && ReferenceEquals(button.GetVisualRoot(), this))
                    ShowProtectedMenu(menu,button);
                e.Handled = true;
            }
            else if (button.DataContext is DockItemViewModel special)
            {
                ShowProtectedMenu(BuildSystemItemMenu(special),button);
                e.Handled = true;
            }
            else if (button.Name == "LaunchpadButton")
            {
                ShowProtectedMenu(CreateDockMenu(MenuEntry("dock.menu.open",()=>OnLaunchpadClick(button,new Avalonia.Interactivity.RoutedEventArgs())),
                    MenuEntry("dock.menu.settings",()=>{if(DataContext is MainWindowViewModel vm)vm.OpenSettingsAction?.Invoke();})),button);
                e.Handled=true;
            }
            else if(button.DataContext is MinimizedWindowViewModel minimized)
            {
                var info=new WindowInfo(minimized.Handle,minimized.Label);
                var restore=new MenuItem{Header="恢复窗口"};restore.Click+=async(_,_)=>await StartWindowZoom(button,info,false,()=>_appServices.WindowPreviewService.Activate(info));
                var close=new MenuItem{Header="关闭窗口"};close.Click+=(_,_)=>{try{_appServices.WindowPreviewService.Close(info);}catch(Exception error){ShowDropFeedback(error.Message);}};
                ShowProtectedMenu(CreateDockMenu(restore,close),button);e.Handled=true;
            }
            else if (button.DataContext is RunningAppViewModel running)
            {
                e.Handled = true;
                var menu = await BuildItemMenu(null, running.ExecutablePath, running.Label, running.WindowIdentity);
                if (!_dockClosed && ReferenceEquals(button.DataContext, running) && ReferenceEquals(button.GetVisualRoot(), this))
                    ShowProtectedMenu(menu,button);
                e.Handled = true;
            }
            return;
        }
        if (source?.GetSelfAndVisualAncestors().OfType<Control>().Any(c => c.DataContext is DockItemViewModel or RunningAppViewModel) == true) return;
        ShowProtectedMenu(CreateDockMenu(
            MenuEntry("dock.menu.taskManager", () => LaunchSystemEntry(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "Taskmgr.exe"))),
            MenuEntry("dock.menu.taskbarSettings", () => LaunchSystemEntry("ms-settings:taskbar")),
            new MenuItem{Header="刷新图标",Command=new RelayCommand(_=>{if(DataContext is MainWindowViewModel vm)vm.RefreshShellIcons();})},
            WindowsModulesMenuEntry(),
            new Separator(),
            MenuEntry("dock.menu.settings", () => { if (DataContext is MainWindowViewModel vm) vm.OpenSettingsAction?.Invoke(); })
        ),this);
        e.Handled = true;
    }

    private MenuItem WindowsModulesMenuEntry() => new MenuItem
    {
        Header = "添加 Windows 模块…",
        Command = new RelayCommand(async _ =>
        {
            try
            {
                if(_appServices==null||_dockClosed)return;
                await AddWindowsModulesWindow.Open(_appServices, () =>
                {
                    if(DataContext is MainWindowViewModel vm)vm.UpdateDockUI();
                    SettingsWindow.RefreshExternalDockItems();
                }, this);
            }
            catch(Exception error) { UpdateStatus(error.Message); }
        })
    };
    private ContextMenu BuildSystemItemMenu(DockItemViewModel item)
    {
        var entries=new List<Control>{
            MenuEntry("dock.menu.open",()=>_appServices!.ItemActionService.Execute(item.Item,
                ()=>{if(DataContext is MainWindowViewModel vm)vm.OpenSettingsAction?.Invoke();}))
        };
        if (MinimizeIntoAppIcon && DataContext is MainWindowViewModel model)
        {
            foreach (var window in model.MinimizedWindowsFor(item))
                entries.Add(WindowChoice(window, WindowOwnerButton(window.Handle), true));
        }
        string? settings=(item.Item as DockWindowsModuleItemModel)?.Module switch {
            "start"=>"ms-settings:personalization-start",
            "mypc"=>"ms-settings:about",
            "trash"=>"ms-settings:storagesense",
            "ctrlpnl"=>"ms-settings:",
            _=>null
        };
        if(settings!=null) entries.Add(MenuEntry("dock.menu.systemSettings",()=>LaunchSystemEntry(settings)));
        if(item.Item is DockWindowsModuleItemModel || item.Item is DockSettingsItemModel && _appServices!.DockService.GetDock().Launchpad?.Entries.Any(e=>e.Path==LaunchpadService.SettingsPath)==true)
            entries.Add(MenuEntry("dock.menu.unpin",()=>ChangePin(item.Item,null,item.Label)));
        entries.Add(WindowsModulesMenuEntry());
        return CreateDockMenu(entries.ToArray());
    }
    private async Task<ContextMenu> BuildItemMenu(DockItem? item, string? executable, string label, string? windowIdentity = null)
    {
        List<WindowInfo> windows = new();
        if ((windowIdentity ?? executable) is { } queryIdentity)
        {
            try { windows = await _appServices!.WindowPreviewService.FindOpenWindowsAsync(queryIdentity); }
            catch (Exception error) { UpdateStatus(error.Message); }
        }
        return BuildAuroraMenu(item, executable, label, windowIdentity, windows);
    }
    private ContextMenu BuildAuroraMenu(DockItem? item, string? executable, string label,
        string? identity, List<WindowInfo> windows)
    {
        var services = _appServices!;
        var entries = new List<Control>();
        var vm = DataContext as MainWindowViewModel;
        MenuItem ActionItem(string text, Action action)
        {
            var entry = new MenuItem { Header = text };
            entry.Click += (_, _) => SafeShellAction(action);
            return entry;
        }
        bool IsMinimized(WindowInfo window) => vm?.IsMinimizedWindow(window.Handle) == true;
        void Activate(WindowInfo window)
        {
            if (MinimizeIntoAppIcon || IsMinimized(window))
                _ = StartWindowZoom(WindowOwnerButton(window.Handle),window,false,()=>services.WindowPreviewService.Activate(window));
            else services.WindowPreviewService.Activate(window);
        }
        var active = services.WindowPreviewService.CaptureForegroundWindow();
        foreach (var window in windows)
        {
            var entry = ActionItem(string.IsNullOrWhiteSpace(window.Title) ? label : window.Title, () => Activate(window));
            if (window.Handle == active || IsMinimized(window))
                entry.Icon = new TextBlock { Text = window.Handle == active ? "✓" : "◇" };
            entries.Add(entry);
        }
        if (windows.Count > 0) entries.Add(new Separator());
        int actionStart = entries.Count;
        if (item != null)
            entries.Add(ActionItem("从程序坞移除",()=>ChangePin(item,null,label)));
        else if (executable != null)
            entries.Add(ActionItem("保留在程序坞",()=>ChangePin(null,executable,label,identity)));
        string? path = item?.Path ?? executable;
        if (path != null && (File.Exists(path) || Directory.Exists(path)))
        {
            entries.Add(ActionItem("在文件资源管理器中显示",()=>WindowsShellActions.ShowLocation(path)));
            entries.Add(ActionItem("属性",()=>WindowsShellActions.ShowProperties(path)));
        }
        if (entries.Count > actionStart) entries.Add(new Separator());
        if (windows.Count == 0)
        {
            if (item != null)
                entries.Add(ActionItem(item is DockFolderItemModel folder && Directory.Exists(folder.Path) ? "打开文件夹" : "打开", () =>
                {
                    var pinned = vm?.Items.FirstOrDefault(i=>ReferenceEquals(i.Item,item));
                    if (pinned != null) pinned.ClickCommand.Execute(pinned);
                }));
            else if ((identity ?? executable) is { } key)
                entries.Add(ActionItem("显示应用",async () =>
                {
                    try { await services.WindowPreviewService.RestoreBackgroundApplicationAsync(key); }
                    catch (Exception e) { UpdateStatus(e.Message); }
                }));
        }
        else
        {
            entries.Add(ActionItem("显示所有窗口", () => ShowApplicationOverview(label, windows,
                IsMinimized, selected => SafeShellAction(() => Activate(selected)))));
            if (windows.Any(w => !IsMinimized(w)))
                entries.Add(ActionItem("隐藏", () => services.WindowPreviewService.HideApplication(windows)));
            var current = windows.FirstOrDefault(w=>w.Handle == active) ?? windows[0];
            if (!IsMinimized(current))
                entries.Add(ActionItem("最小化",() =>
                {
                    var button = this.GetVisualDescendants().OfType<Button>().FirstOrDefault(b =>
                        b.DataContext is DockItemViewModel p && ReferenceEquals(p.Item,item) ||
                        b.DataContext is RunningAppViewModel r && r is not MinimizedWindowViewModel && r.WindowIdentity == (identity ?? executable));
                    services.WindowPreviewService.ToggleOrSelect([current],_=>{},current.Handle,
                        (win,min,apply)=>_ = StartWindowZoom(button,win,min,apply));
                }));
            else entries.Add(ActionItem("恢复窗口",() => Activate(current)));
            entries.Add(new Separator());
            entries.Add(ActionItem("关闭窗口",()=>services.WindowPreviewService.Close(current)));
        }
        return CreateDockMenu(entries.ToArray());
    }

    private ApplicationOverview? _overview;

    private void ShowApplicationOverview(string label, List<WindowInfo> windows,
        Func<WindowInfo, bool> minimized, Action<WindowInfo> select)
    {
        // Let the context menu release capture before the overview takes focus.
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_dockClosed) return;
            HidePreview();
            _overview?.Close();
            var overview = new ApplicationOverview(label, windows, minimized, select);
            _overview = overview;
            overview.Closed += (_, _) => { if (ReferenceEquals(_overview, overview)) _overview = null; };
            overview.ShowOn(this);
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    private async void ChangePin(DockItem? item,string? executable,string label,string? windowIdentity=null,int? insertionIndex=null)
    {
        try
        {
            string? launchShortcut=null;
            if(item==null && windowIdentity?.StartsWith(ShellApplicationIdentityMap.AppIdPrefix,StringComparison.OrdinalIgnoreCase)==true)
            {
                launchShortcut=await _appServices!.WindowPreviewService.FindLaunchShortcutAsync(windowIdentity);
                if(launchShortcut==null){UpdateStatus("未找到该应用的启动快捷方式，请通过添加快捷方式固定此应用。");return;}
            }
            IReadOnlyDictionary<string,string?>? identities=null;
            if(item==null&&executable!=null)
                identities=await _appServices!.WindowPreviewService.PreparePinningIdentitiesAsync(_appServices.DockService,launchShortcut==null?new[]{executable}:new[]{executable,launchShortcut});
            if(_dockClosed)return;
            string? Identity(string? path)=>path!=null&&identities!=null&&identities.TryGetValue(path,out var identity)?identity:path;
            var pinning = new DockPinningService(_appServices!.DockService,Identity);
            if (item != null) pinning.Unpin(item);
            else if (executable != null && launchShortcut != null) pinning.PinApplication(launchShortcut,executable,label,insertionIndex??_appServices.DockService.GetItems().Count);
            else if (executable != null) pinning.PinProgram(executable,label,insertionIndex);
            if (DataContext is MainWindowViewModel vm)
            {
                vm.UpdateDockUI(identities);
                vm.RequestRunningApplicationsRefresh();
            }
            SettingsWindow.RefreshExternalDockItems();
        }
        catch (Exception error) { UpdateStatus(error.Message); }
    }
    private void SafeShellAction(Action action)
    {
        try { action(); }
        catch (Exception error) { UpdateStatus(error.Message); }
    }
    public static ContextMenu CreateDockMenu(params Control[] entries)
    {
        var menu = new ContextMenu { ItemsSource = entries };
        menu.SetValue(ThemeVariantScope.RequestedThemeVariantProperty, Avalonia.Styling.ThemeVariant.Dark);
        menu.Styles.Add(new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://CedroModernDock/")) { Source = new Uri("avares://CedroModernDock/Styles/DockMenus.axaml") });
        menu.Resources["MenuFlyoutPresenterBackground"] = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#C824344B"));
        menu.Resources["MenuFlyoutPresenterBorderBrush"] = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#70D8EDFF"));
        menu.Resources["OverlayCornerRadius"] = new CornerRadius(16);
        GlassMenu.Attach(menu);
        return menu;
    }
    private MenuItem MenuEntry(string key, Action action)
    {
        var entry = new MenuItem { Header = _appServices!.LocalizationService.Text(key) };
        entry.Click += (_, _) => action();
        return entry;
    }
    private void LaunchSystemEntry(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception error) { if (DataContext is MainWindowViewModel vm) vm.StatusText = error.Message; }
    }
}
