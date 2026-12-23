using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Media;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using CedroModernDock.Core.Models;
namespace CedroModernDock.Views;
public partial class MainWindow
{
    // The Fluent menu template inserts scroll buttons into the viewport itself.
    // A rounded-down popup can otherwise turn a sub-pixel overflow into a whole
    // extra button row, then scroll the hovered item away from the pointer.
    private static void StabilizeMenuViewport(object? sender, SizeChangedEventArgs args)
    {
        if (sender is not ScrollViewer { Content: Control items } scroll ||
            args.NewSize.Width <= 0 || args.NewSize.Height <= 0) return;

        // Compare against the full viewport, independent of the previous buttons.
        // The built-in item presenter has vertical margins to absorb rounding.
        items.Measure(new Size(args.NewSize.Width, double.PositiveInfinity));
        double tolerance = Math.Min(1, items.Margin.Bottom);
        var mode = items.DesiredSize.Height <= args.NewSize.Height + tolerance
            ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        if (scroll.VerticalScrollBarVisibility != mode)
            scroll.VerticalScrollBarVisibility = mode;
    }

    private static void ConfigureMenuViewport(object? sender, TemplateAppliedEventArgs args)
    {
        if (sender is not ContextMenu menu) return;
        var viewer = menu.GetVisualDescendants().OfType<ScrollViewer>()
            .FirstOrDefault(control => ReferenceEquals(control.TemplatedParent, menu));
        if (viewer == null) return;
        // Start with the entire viewport so the first measure cannot reserve
        // a scroll button before we know the native popup's actual height.
        viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        viewer.SizeChanged += StabilizeMenuViewport;
    }

    internal static void ApplyAuroraMenuStyle(ContextMenu menu, double fontSize, bool launchpad = false)
    {
        menu.SetValue(ThemeVariantScope.RequestedThemeVariantProperty, Avalonia.Styling.ThemeVariant.Light);
        menu.Classes.Add("aurora");
        menu.TemplateApplied += ConfigureMenuViewport;
        menu.Background = launchpad ? GlassTheme.LaunchpadBrush : new SolidColorBrush(Color.Parse("#EBF3F4F5"));
        menu.BorderBrush = new SolidColorBrush(Color.Parse("#BBFFFFFF"));
        menu.Foreground = new SolidColorBrush(Color.Parse("#FF191A1C"));
        menu.FontSize = fontSize;
        menu.Resources["MenuFlyoutPresenterBackground"] = menu.Background;
        menu.Resources["MenuFlyoutPresenterBorderBrush"] = menu.BorderBrush;
        menu.Resources["MenuFlyoutItemBackgroundPointerOver"] = new SolidColorBrush(Color.Parse("#FF2478EB"));
        menu.Resources["MenuFlyoutItemForegroundPointerOver"] = Brushes.White;
    }

    private ContextMenu? _activeMenu;
    private void ShowProtectedMenu(ContextMenu menu,Control target)
    {
        _activeMenu?.Close();_activeMenu=menu;
        HidePreview();ToolTip.SetIsOpen(target,false);
        ApplyAuroraMenuStyle(menu, AuroraOptions.MenuSize);
        // Settle magnification before anchoring the popup, so its position is
        // based on the stationary icon rather than the pointer or shrinking wave.
        ResetWave();
        if(target is Button)
        {
            var dock = _appServices?.DockService.GetDock();
            menu.Placement = WaveVertical
                ? dock?.HorizontalAnchor == DockHorizontalAnchor.RIGHT ? PlacementMode.Left : PlacementMode.Right
                : dock?.VerticalAnchor == DockVerticalAnchor.TOP && dock.BottomFlush == false ? PlacementMode.Bottom : PlacementMode.Top;
            menu.HorizontalOffset = menu.Placement == PlacementMode.Left ? -8 : menu.Placement == PlacementMode.Right ? 8 : 0;
            menu.VerticalOffset = menu.Placement == PlacementMode.Top ? -8 : menu.Placement == PlacementMode.Bottom ? 8 : 0;
        }
        menu.Opened+=(_,_)=>{_openMenus++;if(_autoConfigured)StartSlide(true);};
        menu.Closed+=(_,_)=>{if(ReferenceEquals(_activeMenu,menu))_activeMenu=null;_openMenus=Math.Max(0,_openMenus-1);ScheduleAutoHide();};
        menu.Open(target);
        // Desktop-attached NOACTIVATE owners never lose focus. Give focus only to
        // the native menu popup so normal external clicks can deactivate it.
        // No global mouse hook, capture overlay or activation of the Dock itself.
        if(menu.GetVisualRoot() is Avalonia.Controls.Primitives.PopupRoot popup
            && popup.TryGetPlatformHandle()?.HandleDescriptor=="HWND")
        {
            if(popup.Parent is Avalonia.Controls.Primitives.Popup owner)owner.IsLightDismissEnabled=false;
            EventHandler lost=(_,_)=>menu.Close();
            popup.Deactivated+=lost;
            menu.Closed+=(_,_)=>popup.Deactivated-=lost;
            popup.Activate();
        }
    }
}
