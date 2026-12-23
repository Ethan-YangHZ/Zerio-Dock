using System.Runtime.InteropServices;
using CedroModernDock.Infrastructure.Windows.Native;

namespace CedroModernDock.Tests;

public sealed class GlassBackdropTests
{
    [Fact] public void NewSurfaceGeometryCommitsPositionAndSizeTogetherBeforeFrameworkResize()
    {
        using var surface=new NativeWindow();using var material=new NativeWindow();
        using var behavior=new GlassBackdropBehavior(material.Handle,surface.Handle);
        for(int i=0;i<12;i++)
        {
            int width=80+i*13;
            behavior.SetSurfaceBounds(10-i,25,width,48);
            GetWindowRect(surface.Handle,out var owner);GetWindowRect(material.Handle,out var actual);
            Assert.Equal((owner.Left+10-i,owner.Top+25,width,48),(actual.Left,actual.Top,actual.Right-actual.Left,actual.Bottom-actual.Top));
            // Late framework positions must not submit the previous width.
            User32.SetWindowPos(material.Handle,IntPtr.Zero,0,0,8,8,0x14);
            GetWindowRect(material.Handle,out actual);Assert.Equal(width,actual.Right-actual.Left);
        }
    }
    [Theory]
    [InlineData(false, -1)]
    [InlineData(true, -1)]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    public void PlatformRaiseCannotPutMaterialAboveIcons(bool topmost, int insertAfter)
    {
        using var surface = new NativeWindow();
        using var material = new NativeWindow();
        User32.SetWindowPos(surface.Handle, new IntPtr(topmost ? -1 : -2), 0, 0, 0, 0, 0x13);
        using var behavior = new GlassBackdropBehavior(material.Handle, surface.Handle);
        User32.SetWindowPos(material.Handle, surface.Handle, 120, 120, 8, 8, 0x10);
        var foreground = GetForegroundWindow();
        for (int i = 0; i < 20; i++)
        {
            Assert.True(User32.SetWindowPos(material.Handle, new IntPtr(insertAfter),
                130 + i, 140 + i, 10 + i, 12 + i, 0x10));
            Assert.Equal(surface.Handle, User32.GetWindow(material.Handle, 3));
        }
        GetWindowRect(material.Handle, out var rect);
        Assert.Equal((149, 159, 29, 31), (rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top));
        Assert.Equal(foreground, GetForegroundWindow());
        Assert.Equal(new IntPtr(-1), User32.SendMessage(material.Handle, 0x84, IntPtr.Zero, IntPtr.Zero));
        Assert.Equal(new IntPtr(3), User32.SendMessage(material.Handle, 0x21, IntPtr.Zero, IntPtr.Zero));
    }

    [Fact]
    public void MaterialFollowsSurfaceWhenItYieldsItsTopmostLayer()
    {
        using var surface = new NativeWindow();
        using var material = new NativeWindow();
        using var behavior = new GlassBackdropBehavior(material.Handle, surface.Handle);
        for (int i = 0; i < 10; i++)
        {
            User32.SetWindowPos(surface.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);
            User32.SetWindowPos(material.Handle, surface.Handle, 0, 0, 0, 0, 0x13);
            User32.SetWindowPos(surface.Handle, new IntPtr(-2), 0, 0, 0, 0, 0x13);
            Assert.Equal(surface.Handle, User32.GetWindow(material.Handle, 3));
            Assert.Equal(0, User32.GetWindowLongPtr(material.Handle,
                Win32Constants.GWL_EXSTYLE).ToInt64() & Win32Constants.WS_EX_TOPMOST);
        }
    }

    [Fact]
    public void DisposingConstraintRestoresNativeWindowPositioning()
    {
        using var surface = new NativeWindow();
        using var material = new NativeWindow();
        var behavior = new GlassBackdropBehavior(material.Handle, surface.Handle);
        behavior.Dispose();
        behavior.Dispose();
        User32.SetWindowPos(surface.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);
        User32.SetWindowPos(material.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);
        Assert.NotEqual(surface.Handle, User32.GetWindow(material.Handle, 3));
    }

    [Fact]
    public void NativeHideCloaksTheMaterialBeforeItsVisibilityNotificationAndShowReleasesIt()
    {
        using var surface = new NativeWindow();
        using var material = new NativeWindow();
        bool? cloakedAtHide = null;
        SubclassProc probe = (hwnd, message, wParam, lParam, id, data) =>
        {
            if (message == 0x0018 && wParam == IntPtr.Zero)
                cloakedAtHide = DwmThumbnailInterop.IsCloaked(hwnd);
            return DefSubclassProc(hwnd, message, wParam, lParam);
        };
        Assert.True(SetWindowSubclass(material.Handle, probe, new UIntPtr(0x50524F42), IntPtr.Zero));
        try
        {
            using var behavior = new GlassBackdropBehavior(material.Handle, surface.Handle);
            for (int i = 0; i < 3; i++)
            {
                User32.ShowWindow(material.Handle, 4); // SW_SHOWNOACTIVATE
                Assert.True(User32.IsWindowVisible(material.Handle));
                Assert.False(DwmThumbnailInterop.IsCloaked(material.Handle));
                User32.ShowWindow(material.Handle, 0);
                Assert.True(cloakedAtHide ?? false);
                Assert.True(DwmThumbnailInterop.IsCloaked(material.Handle));
                // Position/order repairs after hiding must not uncloak the acrylic.
                User32.SetWindowPos(surface.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);
                Assert.True(DwmThumbnailInterop.IsCloaked(material.Handle));
            }
        }
        finally { RemoveWindowSubclass(material.Handle, probe, new UIntPtr(0x50524F42)); }
        GC.KeepAlive(probe);
    }
    [Fact]
    public void SuppressionPrecedesFrameworkHideAndWindowPositionShowCanReleaseIt()
    {
        using var surface = new NativeWindow();
        using var material = new NativeWindow();
        using var behavior = new GlassBackdropBehavior(material.Handle, surface.Handle);
        User32.SetWindowPos(material.Handle, surface.Handle, 145, 156, 12, 14, 0x50);
        var foreground = GetForegroundWindow();
        behavior.SuppressPresentation();
        behavior.SuppressPresentation();
        Assert.True(User32.IsWindowVisible(material.Handle));
        Assert.True(DwmThumbnailInterop.IsCloaked(material.Handle));
        GetWindowRect(material.Handle, out var before);
        Assert.Equal((145, 156, 12, 14), (before.Left, before.Top, before.Right - before.Left, before.Bottom - before.Top));
        User32.SetWindowPos(material.Handle, surface.Handle, 0, 0, 0, 0, 0x93);
        Assert.True(DwmThumbnailInterop.IsCloaked(material.Handle));
        User32.SetWindowPos(material.Handle, surface.Handle, 160, 170, 12, 14, 0x50);
        Assert.False(DwmThumbnailInterop.IsCloaked(material.Handle));
        Assert.Equal(surface.Handle, User32.GetWindow(material.Handle, 3));
        Assert.Equal(foreground, GetForegroundWindow());
        behavior.SuppressPresentation();
        behavior.Dispose();
        Assert.False(DwmThumbnailInterop.IsCloaked(material.Handle));
    }
    [Theory]
    [InlineData(100, 1700)]
    [InlineData(-2000, -900)]
    public void PlatformResizeCannotReturnGlassToItsPreviousShownPosition(int hiddenX, int hiddenY)
    {
        using var surface = new NativeWindow();
        using var material = new NativeWindow();
        using var behavior = new GlassBackdropBehavior(material.Handle, surface.Handle);
        behavior.SetSurfaceBounds(12, 40, 90, 50);
        User32.SetWindowPos(surface.Handle, IntPtr.Zero, hiddenX, hiddenY, 120, 120, 0x14);
        for (int i = 0; i < 3; i++)
        {
            User32.SetWindowPos(material.Handle, new IntPtr(-1), 120, 120, 91, 51, 0x10);
            GetWindowRect(material.Handle, out var rect);
            Assert.Equal((hiddenX + i + 12, hiddenY + i + 40, 90, 50),
                (rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top));
            User32.SetWindowPos(surface.Handle, IntPtr.Zero, hiddenX + i + 1, hiddenY + i + 1, 0, 0, 0x15);
            GetWindowRect(material.Handle, out rect);
            Assert.Equal((hiddenX + i + 13, hiddenY + i + 41), (rect.Left, rect.Top));
        }
    }
    private sealed class NativeWindow : IDisposable
    {
        public IntPtr Handle { get; } = User32.CreateWindowEx(0, "STATIC", "Glass order regression",
            0x80000000, 120, 120, 8, 8, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        public NativeWindow() => Assert.NotEqual(IntPtr.Zero, Handle);
        public void Dispose() => User32.DestroyWindow(Handle);
    }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    private delegate IntPtr SubclassProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, IntPtr data);
    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc proc, UIntPtr id, IntPtr data);
    [DllImport("comctl32.dll")] private static extern bool RemoveWindowSubclass(IntPtr hwnd, SubclassProc proc, UIntPtr id);
    [DllImport("comctl32.dll")] private static extern IntPtr DefSubclassProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
}
