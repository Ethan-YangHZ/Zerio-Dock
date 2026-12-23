using Avalonia.Controls;
using Avalonia.Interactivity;
using CedroModernDock.Core.Application;
using CedroModernDock.ViewModels;

namespace CedroModernDock.Views;

public partial class AddWindowsModulesWindow : Window
{
    private AddWindowsModulesViewModel? _viewModel;

    public AddWindowsModulesWindow()
    {
        InitializeComponent();
    }

    public static Task Open(AppServices appServices, Action dockRefreshAction, Window owner, LaunchpadService? launchpad=null)
    {
        var vm = new AddWindowsModulesViewModel(appServices, dockRefreshAction,launchpad);
        var window = new AddWindowsModulesWindow { DataContext = vm, _viewModel = vm,Icon=owner.Icon,Topmost=owner.Topmost };
        return window.ShowDialog(owner);
    }

    private void OnAddAll(object? sender,RoutedEventArgs e)=>Add(()=>_viewModel?.AddAllModules());
    private void Add(Action action)
    {
        try{action();Close();}catch(Exception error){if(_viewModel!=null)_viewModel.StatusText=error.Message;}
    }
    private void OnAddSelected(object? sender, RoutedEventArgs e)
    {
        Add(()=>_viewModel?.AddSelectedModule());
    }
}
