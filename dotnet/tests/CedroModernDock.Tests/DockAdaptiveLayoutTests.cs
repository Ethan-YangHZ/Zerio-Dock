using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
using CedroModernDock.Views;

namespace CedroModernDock.Tests;

public class DockAdaptiveLayoutTests
{
    [AvaloniaTheory]
    [InlineData(false, 80)]
    [InlineData(true, 80)]
    [InlineData(false, 200)]
    public void CrowdedDockFitsEveryIconAndRestoresConfiguredSizeAfterRemoval(bool vertical, int count)
    {
        var vm = new MainWindowViewModel { IconsSize = 64, Spacing = 8, IsVerticalDock = vertical };
        for (int i = 0; i < count; i++)
            vm.Items.Add(new DockItemViewModel(new DockProgramItemModel($"App{i}", $"app{i}.exe"), $"App{i}", vm.LaunchCommand));
        var window = new MainWindow { DataContext = vm };
        try
        {
            window.Show(); Settle(window);
            var bar = window.FindControl<Border>("DockBar")!;
            var images = window.GetVisualDescendants().OfType<Button>()
                .Where(b => b.DataContext is DockItemViewModel || b.Name == "LaunchpadButton")
                .Select(b => b.GetVisualDescendants().OfType<Image>().First()).ToArray();
            Assert.Equal(count + 1, images.Length);
            foreach (var image in images)
            {
                var point = image.TranslatePoint(default, bar)!.Value;
                Assert.InRange(point.X, -0.1, bar.Bounds.Width - image.Bounds.Width + 0.1);
                Assert.InRange(point.Y, -0.1, bar.Bounds.Height - image.Bounds.Height + 0.1);
            }
            var screen = window.Screens.Primary!;
            Assert.True(window.ClientSize.Width * window.RenderScaling <= screen.WorkingArea.Width + 1);
            Assert.True(window.ClientSize.Height * window.RenderScaling <= screen.WorkingArea.Height + 1);
            Assert.True(images[0].Bounds.Width < 64);
            Assert.Equal(64, vm.IconsSize);
            while (vm.Items.Count > 2) vm.Items.RemoveAt(vm.Items.Count - 1);
            Settle(window);
            Assert.Equal(1, vm.DisplayScale);
            Assert.Equal(64, window.FindControl<Button>("LaunchpadButton")!.GetVisualDescendants().OfType<Image>().First().Width, 2);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void ContextMenuUsesRoundedTranslucentSurfaceAndNativeBlurHint()
    {
        var button = new Button { Content = "Open" };
        var window = new Window { Content = button, Width = 300, Height = 200 };
        var menu = MainWindow.CreateDockMenu(new MenuItem { Header = "打开" }, new MenuItem { Header = "设置" });
        try
        {
            window.Show(); menu.Open(button); Settle(window);
            Assert.True(menu.CornerRadius.TopLeft >= 14);
            Assert.True(menu.Background is IGradientBrush || menu.Background is ISolidColorBrush { Color.A: < 240 });
            // Headless uses an overlay host; the real HWND blur/region is checked
            // on the desktop, while this exercises the actual menu template.
            if (menu.GetVisualRoot() is PopupRoot popup)
                Assert.Contains(WindowTransparencyLevel.AcrylicBlur, popup.TransparencyLevelHint);
            Assert.Equal(2, menu.Items.Count);
        }
        finally { menu.Close(); window.Close(); }
    }

    private static void Settle(Window window)
    {
        for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
    }
}
