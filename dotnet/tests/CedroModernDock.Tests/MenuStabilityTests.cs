using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Views;

namespace CedroModernDock.Tests;

public class MenuStabilityTests
{
    [AvaloniaTheory]
    [InlineData(14)]
    [InlineData(24)]
    public void MovingAcrossMenuRowsDoesNotResizeOrRelocateThePopup(double fontSize)
    {
        var target = new Button { Content = "Target", Width = 100, Height = 40 };
        var window = new Window { Width = 800, Height = 600, Content = target };
        var entries = new[]
        {
            new MenuItem { Header = "打开", FontSize = fontSize },
            new MenuItem { Header = "打开文件所在位置", FontSize = fontSize },
            new MenuItem { Header = "复制路径", FontSize = fontSize },
            new MenuItem { Header = "属性", FontSize = fontSize }
        };
        var menu = MainWindow.CreateDockMenu(entries);
        int clicks = 0;
        entries[0].Click += (_, _) => clicks++;
        try
        {
            window.Show(); window.MouseMove(new Point(350, 450));
            menu.Open(target); Settle(window);
            var origin = menu.PointToScreen(default);
            var size = menu.Bounds.Size;
            for (int pass = 0; pass < 3; pass++)
            for (int i = 0; i < entries.Length; i++)
            {
                menu.SelectedIndex = i;
                var point = entries[i].TranslatePoint(new Point(30, 12), window);
                if (point is { } position) window.MouseMove(position);
                Settle(window);
                Assert.Equal(size, menu.Bounds.Size);
                Assert.Equal(origin, menu.PointToScreen(default));
                Assert.True(menu.IsOpen);
            }
            var click = entries[0].TranslatePoint(new Point(30, entries[0].Bounds.Height / 2), window)!.Value;
            window.MouseMove(click); Settle(window);
            Assert.Equal(origin, menu.PointToScreen(default));
            window.MouseDown(click, MouseButton.Left);
            window.MouseUp(click, MouseButton.Left);
            Settle(window);
            Assert.Equal(1, clicks);
            Assert.False(menu.IsOpen);
        }
        finally { menu.Close(); window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false, 14)]
    [InlineData(true, 14)]
    [InlineData(false, 24)]
    [InlineData(true, 24)]
    public void DockRowsStayUnderPointerAcrossRoundingAndOverflow(bool windowList, int fontSize)
    {
        var button = new Button { Content = "Dock", Width = 48, Height = 48 };
        var host = new Window { Width = 900, Height = 720, Content = button };
        var dock = new MainWindow();
        var first = new MenuItem { Header = windowList ? "Projects - 文件资源管理器" : "选项" };
        if (!windowList) first.Items.Add(new MenuItem { Header = "属性" });
        var last = new MenuItem { Header = windowList ? "Google - 文件资源管理器" : "打开" };
        Control middle = windowList ? new MenuItem { Header = "Documents - 文件资源管理器" } : new Separator();
        var menu = MainWindow.CreateDockMenu(first, middle, last);
        foreach (var row in menu.Items.OfType<MenuItem>()) row.FontSize = fontSize;
        int clicks = 0;
        last.Click += (_, _) => clicks++;
        try
        {
            dock.Show();
            host.Show();
            host.MouseMove(new Point(450, 360));
            Settle(host);
            typeof(MainWindow).GetMethod("ShowProtectedMenu",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .Invoke(dock, new object[] { menu, button });
            Settle(host);
            var scroll = menu.GetVisualDescendants().OfType<ScrollViewer>().First();
            double natural = menu.Bounds.Height;
            // Simulate the native popup rounding down by a layout unit.
            menu.Height = natural - 1;
            Settle(host);
            var origin = menu.PointToScreen(default);
            var top = first.PointToScreen(default);
            var bottom = last.PointToScreen(default);
            foreach (int index in new[] { 2, 0, 2, 0, 2 })
            {
                menu.SelectedIndex = index;
                Settle(host);
                Assert.Equal(origin, menu.PointToScreen(default));
                Assert.Equal(top, first.PointToScreen(default));
                Assert.Equal(bottom, last.PointToScreen(default));
                Assert.Equal(0, scroll.Offset.Y);
                Assert.Equal(scroll.Bounds.Height, scroll.Viewport.Height);
            }
            // A real height constraint must still permit scrolling, then release it.
            menu.Height = natural - 18;
            Settle(host);
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            scroll.ScrollToEnd();
            Settle(host);
            Assert.True(scroll.Offset.Y > 0);
            menu.Height = natural - 1;
            Settle(host);
            Assert.Equal(0, scroll.Offset.Y);
            var hit = last.TranslatePoint(new Point(32, last.Bounds.Height / 2), host)!.Value;
            host.MouseMove(hit); Settle(host);
            host.MouseDown(hit, MouseButton.Left);
            host.MouseUp(hit, MouseButton.Left);
            Settle(host);
            Assert.Equal(1, clicks);
            Assert.False(menu.IsOpen);
        }
        finally { menu.Close(); host.Close(); dock.Close(); }
    }


    private static void Settle(Window window)
    {
        for (int i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
    }
}
