using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;

namespace CedroModernDock.Views;

public partial class SettingsWindow : Window
{
    private async void OnAddFile(object? sender, Avalonia.Interactivity.RoutedEventArgs e) { if (DataContext is SettingsViewModel vm) await vm.AddFile(this); }
    private static SettingsWindow? _instance;
    public static void RefreshExternalDockItems() => _instance?._vm?.RefreshExternalItems();


    private SettingsViewModel? _vm;
    private AppServices? _appServices;
    private Action? _dockRefreshAction;


    private WindowState _restoreWindowState = WindowState.Normal;

    public SettingsWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnShortcutKeyDown, RoutingStrategies.Tunnel, true);
        Deactivated += (_, _) => Vm?.CancelShortcutRecording();
        PropertyChanged += (_, args) =>
        {
            if (args.Property == WindowStateProperty && WindowState != WindowState.Minimized)
                _restoreWindowState = WindowState;
        };
    }

    public static void Open(AppServices appServices, Window owner,
        Action dockRefreshAction)
    {
        // Only one settings window at a time: focus the existing one.
        if (_instance != null)
        {
            _instance._vm?.RefreshExternalItems();
            _instance.Show();
            if (_instance.WindowState == WindowState.Minimized)
                _instance.WindowState = _instance._restoreWindowState;
            _instance.Activate();
            return;
        }

        var vm = new SettingsViewModel(appServices, dockRefreshAction);
        var window = new SettingsWindow
        {
            DataContext = vm, _vm = vm,
            _appServices = appServices, _dockRefreshAction = dockRefreshAction
        };
        _instance = window;
        window.Closed += (_, _) => _instance = null;
        vm.Initialize();
        // A topmost Dock must not be the native owner of this ordinary window.
        window.Topmost=false;
        window.Show();
    }

    private void OnSettingsCardsSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (sender is not Grid cards)
            return;

        var wide = e.NewSize.Width >= 720;
        if (wide == (cards.ColumnDefinitions.Count == 2))
            return;

        cards.ColumnDefinitions = new ColumnDefinitions(wide ? "*,*" : "*");
        cards.RowDefinitions = new RowDefinitions(wide ? "Auto" : "Auto,Auto");
        Grid.SetColumn(cards.Children[1], wide ? 1 : 0);
        Grid.SetRow(cards.Children[1], wide ? 0 : 1);
    }
    private CancellationTokenSource? _pageTransition;

    private async void OnOpenRepository(object? sender, RoutedEventArgs e) =>
        await Launcher.LaunchUriAsync(SettingsViewModel.RepositoryUri);

    private async void OnOpenLicense(object? sender, RoutedEventArgs e) =>
        await Launcher.LaunchUriAsync(new Uri("https://opensource.org/license/gpl-3-0"));

    private async void OnPageChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not TabControl tabs || e.Source != tabs || tabs.SelectedContent is not Control page)
            return;
        Vm?.SetSettingsSection(tabs.SelectedIndex);
        if(tabs.SelectedIndex!=2)Vm?.CancelShortcutRecording();
        _pageTransition?.Cancel();
        _pageTransition?.Dispose();
        _pageTransition = new CancellationTokenSource();
        // Respect the Windows animation preference; only animate on a user page change.
        if (!IsVisible || !System.Windows.Forms.SystemInformation.IsMenuAnimationEnabled) return;
        var animation = new Avalonia.Animation.Animation
        {
            Duration = TimeSpan.FromMilliseconds(150),
            Children =
            {
                new Avalonia.Animation.KeyFrame
                {
                    Cue = new Avalonia.Animation.Cue(0),
                    Setters = { new Avalonia.Styling.Setter(OpacityProperty, 0.45) }
                },
                new Avalonia.Animation.KeyFrame
                {
                    Cue = new Avalonia.Animation.Cue(1),
                    Setters = { new Avalonia.Styling.Setter(OpacityProperty, 1.0) }
                }
            }
        };
        try { await animation.RunAsync(page, _pageTransition.Token); }
        catch (OperationCanceledException) { }
    }
    private SettingsViewModel Vm => _vm ??= (DataContext as SettingsViewModel)!;

    private void OnClosed(object? sender, EventArgs e)
    {
        _pageTransition?.Cancel();
        _pageTransition?.Dispose();
        Vm?.Shutdown();
    }

    private async void OnAddProgram(object? sender, RoutedEventArgs e) => await Vm?.AddProgramAsync(this)!;
    private async void OnAddFolder(object? sender, RoutedEventArgs e) => await Vm?.AddFolderAsync(this)!;

    private async void OnAddModule(object? sender, RoutedEventArgs e)
    {
        if (_appServices != null && _dockRefreshAction != null)
        {
            await AddWindowsModulesWindow.Open(_appServices, _dockRefreshAction, this);
            // Refresh the dock-items list after the modal closes: adding a
            // module must show up immediately, not only after reopening.
            Vm?.RefreshItemLabels();
        }
    }

    private void OnRemove(object? sender, RoutedEventArgs e) => Vm?.RemoveSelected();
    private void OnMoveUp(object? sender, RoutedEventArgs e) => Vm?.MoveItemUp();
    private void OnMoveDown(object? sender, RoutedEventArgs e) => Vm?.MoveItemDown();

    // --- Drag-to-reorder the dock items list ---

    private void OnAcknowledgements(object? sender, RoutedEventArgs e)
    {
        if (_appServices != null)
            AcknowledgementsWindow.Open(this, _appServices.LocalizationService);
    }

}
