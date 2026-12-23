using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Infrastructure.Windows.Native;

namespace CedroModernDock.Views;

/// <summary>Native backdrop and clipping for menu popup windows, without an extra overlay.</summary>
internal sealed class GlassMenu
{
    private static readonly ConditionalWeakTable<PopupRoot, GlassMenu> Surfaces = new();
    private readonly PopupRoot _popup;
    private (int Width, int Height, int Radius) _clip;
    private bool _failed;

    public static void Attach(ContextMenu menu)
    {
        menu.Opened += (_, _) => Apply(menu);
        menu.AddHandler(MenuItem.SubmenuOpenedEvent, (_, args) =>
        {
            if (args.Source is not MenuItem item) return;
            Dispatcher.UIThread.Post(() =>
            {
                foreach (var popup in item.GetVisualDescendants().OfType<Popup>().Where(p => p.IsOpen))
                    if (popup.Child is { } child) Apply(child);
            });
        });
    }

    private static void Apply(Control control)
    {
        if (control.GetVisualRoot() is PopupRoot popup)
            Surfaces.GetValue(popup, root => new GlassMenu(root)).Refresh();
    }

    private GlassMenu(PopupRoot popup)
    {
        _popup = popup;
        popup.Background = Brushes.Transparent;
        popup.TransparencyBackgroundFallback = popup.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light
            ? GlassTheme.LaunchpadFallback : GlassTheme.FallbackBrush;
        popup.TransparencyLevelHint = new[] { WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.Transparent };
        popup.LayoutUpdated += (_, _) => Refresh();
    }

    private void Refresh()
    {
        if (_failed || _popup.TryGetPlatformHandle() is not { HandleDescriptor: "HWND" } handle) return;
        int width = (int)Math.Ceiling(_popup.ClientSize.Width * _popup.RenderScaling);
        int height = (int)Math.Ceiling(_popup.ClientSize.Height * _popup.RenderScaling);
        int radius = (int)Math.Round(16 * _popup.RenderScaling);
        if (width <= 0 || height <= 0 || _clip == (width, height, radius)) return;
        var region = CreateRoundRectRgn(0, 0, width + 1, height + 1, radius * 2, radius * 2);
        if (region == IntPtr.Zero) { _failed = true; return; }
        if (User32.SetWindowRgn(handle.Handle, region, true) == 0)
        { DeleteObject(region); _failed = true; return; }
        _clip = (width, height, radius);
    }

    [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr region);
}
