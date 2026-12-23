using Avalonia;
using Avalonia.Headless.XUnit;
using CedroModernDock.Infrastructure.Windows.Native;
using CedroModernDock.Views;
using System.Runtime.InteropServices;

namespace CedroModernDock.Tests;

public sealed class DockTopmostTests
{
    [AvaloniaFact]
    public void MainDockKeepsTopmostWithoutActivatingWhenMovedOrResized()
    {
        var dock = new MainWindow();
        try
        {
            dock.Show();
            Assert.True(dock.Topmost);
            Assert.False(dock.ShowActivated);
            Assert.False(dock.ShowInTaskbar);
            dock.Position = new PixelPoint(120, 120);
            dock.Width = 300;
            dock.UpdateLayout();
            Assert.True(dock.Topmost);
        }
        finally { dock.Close(); }
    }

    [Fact]
    public void NativeDockStartsAsUnownedTopmostToolWindow()
    {
        using var window = new NativeWindow();
        using var behavior = new DockWindowBehavior(window.Handle);
        behavior.Apply();
        Assert.Equal(IntPtr.Zero, GetParent(window.Handle));
        Assert.True(window.Topmost);
        var style = User32.GetWindowLongPtr(window.Handle, Win32Constants.GWL_EXSTYLE).ToInt64();
        Assert.NotEqual(0, style & Win32Constants.WS_EX_NOACTIVATE);
        Assert.NotEqual(0, style & Win32Constants.WS_EX_TOOLWINDOW);
        Assert.Equal(0, style & Win32Constants.WS_EX_APPWINDOW);
    }

    [Fact]
    public void OrdinaryForegroundRepairsLostTopmostAwayFromTaskbar()
    {
        using var window = new NativeWindow();
        using var behavior = new DockWindowBehavior(window.Handle);
        behavior.SetOverlayMode(true);
        Assert.True(window.Topmost);
        // Simulate a platform positioning operation losing the native flag.
        User32.SetWindowPos(window.Handle, new IntPtr(-2), 0, 0, 0, 0,
            Win32Constants.SWP_NOACTIVATE | Win32Constants.SWP_NOMOVE | Win32Constants.SWP_NOSIZE);
        Assert.False(window.Topmost);
        behavior.YieldToShell(false);
        Assert.True(window.Topmost);
    }

    [Fact]
    public void ShellYieldDoesNotRaiseDockUntilOrdinaryApplicationReturns()
    {
        using var window = new NativeWindow();
        using var behavior = new DockWindowBehavior(window.Handle);
        behavior.SetOverlayMode(true);
        behavior.YieldToShell(true);
        Assert.False(window.Topmost);
        behavior.BringOverlayForward();
        Assert.False(window.Topmost);
        behavior.YieldToShell(false);
        Assert.True(window.Topmost);
    }

    [AvaloniaFact]
    public void MainDockRestoresTopmostAfterShellAndFullscreenWithoutClick()
    {
        var dock = new MainWindow();
        try
        {
            dock.Show();
            var context = typeof(MainWindow).GetMethod("OnForegroundContext",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            void Foreground(ForegroundContext value) => context.Invoke(dock, new object[] { value });
            Foreground(new(true, false, false));
            Assert.True(dock.Topmost);
            Foreground(new(null, true, false));
            Assert.False(dock.Topmost);
            Foreground(new(true, false, false));
            Assert.True(dock.Topmost);
            Foreground(new(true, false, true));
            Assert.True(dock.Topmost); // Fullscreen applications must still allow Dock reveal.
            Foreground(new(true, false, false));
            Assert.True(dock.Topmost);
            Assert.False(dock.ShowActivated);
        }
        finally { dock.Close(); }
    }
    [Fact]
    public void ForegroundNotificationKeepsDockAboveOtherTopmostApplications()
    {
        using var dock = new NativeWindow();
        using var application = new NativeWindow();
        using var behavior = new DockWindowBehavior(dock.Handle);
        behavior.SetOverlayMode(true);
        User32.SetWindowPos(application.Handle, new IntPtr(-1), 0, 0, 0, 0,
            Win32Constants.SWP_NOACTIVATE | Win32Constants.SWP_NOMOVE | Win32Constants.SWP_NOSIZE);
        Assert.True(dock.Topmost); // A topmost flag alone is insufficient here.
        Assert.True(Precedes(application.Handle, dock.Handle));
        behavior.YieldToShell(false);
        Assert.True(Precedes(dock.Handle, application.Handle));
    }

    [Fact]
    public void PlatformStyleRefreshCannotExposeDockInTaskSwitcher()
    {
        using var window = new NativeWindow();
        using var behavior = new DockWindowBehavior(window.Handle); behavior.Apply();
        User32.SetWindowLongPtr(window.Handle, -20, new IntPtr(Win32Constants.WS_EX_APPWINDOW));
        var style = User32.GetWindowLongPtr(window.Handle, -20).ToInt64();
        Assert.NotEqual(0, style & Win32Constants.WS_EX_TOOLWINDOW);
        Assert.NotEqual(0, style & Win32Constants.WS_EX_NOACTIVATE);
        Assert.Equal(0, style & Win32Constants.WS_EX_APPWINDOW);
    }
    [Fact]
    public void ShellHideCannotHideDockAndDisposeStillAllowsNormalHide()
    {
        using var window = new NativeWindow();
        using var behavior = new DockWindowBehavior(window.Handle); behavior.Apply();
        User32.ShowWindow(window.Handle, 4);
        User32.ShowWindow(window.Handle, 0);
        Assert.True(User32.IsWindowVisible(window.Handle));
        behavior.Dispose();
        User32.ShowWindow(window.Handle, 0);
        Assert.False(User32.IsWindowVisible(window.Handle));
    }
    [Fact]
    public void AuxiliaryWindowRemainsExcludedWithoutChangingActivationOrTopmost()
    {
        using var window = new NativeWindow();
        using var behavior = new TaskSwitcherWindowBehavior(window.Handle);
        User32.SetWindowLongPtr(window.Handle, -20, new IntPtr(Win32Constants.WS_EX_APPWINDOW));
        var style = User32.GetWindowLongPtr(window.Handle, -20).ToInt64();
        Assert.NotEqual(0, style & Win32Constants.WS_EX_TOOLWINDOW);
        Assert.Equal(0, style & (Win32Constants.WS_EX_APPWINDOW | Win32Constants.WS_EX_NOACTIVATE | Win32Constants.WS_EX_TOPMOST));
        behavior.Dispose();
        User32.SetWindowLongPtr(window.Handle, -20, new IntPtr(Win32Constants.WS_EX_APPWINDOW));
        Assert.NotEqual(0, User32.GetWindowLongPtr(window.Handle, -20).ToInt64() & Win32Constants.WS_EX_APPWINDOW);
    }
    private static bool Precedes(IntPtr first, IntPtr second)
    {
        for (var h = User32.GetWindow(second, 3); h != IntPtr.Zero; h = User32.GetWindow(h, 3))
            if (h == first) return true;
        return false;
    }
    private sealed class NativeWindow : IDisposable
    {
        // A hidden popup exercises real Win32 styles without taking focus or
        // covering the user's desktop. Its bounds never overlap the taskbar.
        public IntPtr Handle { get; } = User32.CreateWindowEx(0, "STATIC", "Cedro topmost regression",
            0x80000000, 120, 120, 8, 8, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        public bool Topmost => (User32.GetWindowLongPtr(Handle, Win32Constants.GWL_EXSTYLE).ToInt64() & Win32Constants.WS_EX_TOPMOST) != 0;
        public NativeWindow() { Assert.NotEqual(IntPtr.Zero, Handle); }
        public void Dispose() => User32.DestroyWindow(Handle);
    }

    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr hwnd);
}
