using System.Runtime.InteropServices;
using CedroModernDock.Infrastructure.Windows.Native;

namespace CedroModernDock.Tests;

public class ThumbnailInputTests
{
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, -1)]
    public void PreviewReceivesClicksWhileAnimationSurfaceRemainsTransparent(bool transparent, int expected)
    {
        using var source = new NativeSource();
        using var thumbnail = new ThumbnailWindow(source.Handle, -12000, -12000, 144, 81, inputTransparent: transparent);
        Assert.Equal((IntPtr)expected, SendMessage(thumbnail.Handle, 0x0084, IntPtr.Zero, IntPtr.Zero));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void NativeClickReachesTheSelectedPreviewExactlyOnce(bool transparent, int expected)
    {
        using var source = new NativeSource();
        using var thumbnail = new ThumbnailWindow(source.Handle, -12000, -12000, 144, 81, inputTransparent: transparent);
        int clicks = 0;
        thumbnail.Clicked = () => clicks++;
        var point = (IntPtr)((10 << 16) | 10);
        SendMessage(thumbnail.Handle, 0x0202, IntPtr.Zero, point); // stray release
        SendMessage(thumbnail.Handle, 0x0201, IntPtr.Zero, point);
        SendMessage(thumbnail.Handle, 0x0202, IntPtr.Zero, point);
        SendMessage(thumbnail.Handle, 0x0202, IntPtr.Zero, point);
        Assert.Equal(expected, clicks);
        Assert.Equal((IntPtr)3, SendMessage(thumbnail.Handle, 0x0021, IntPtr.Zero, IntPtr.Zero));
    }

    [Fact]
    public void NativeHoverKeepsPreviewAliveAndLeavingCancelsPendingClick()
    {
        using var source = new NativeSource();
        using var thumbnail = new ThumbnailWindow(source.Handle, -12000, -12000, 144, 81);
        int entered = 0, exited = 0, clicks = 0;
        thumbnail.PointerEntered = () => entered++;
        thumbnail.PointerExited = () => exited++;
        thumbnail.Clicked = () => clicks++;
        SendMessage(thumbnail.Handle, 0x0200, IntPtr.Zero, IntPtr.Zero);
        SendMessage(thumbnail.Handle, 0x0200, IntPtr.Zero, IntPtr.Zero);
        SendMessage(thumbnail.Handle, 0x0201, IntPtr.Zero, IntPtr.Zero);
        SendMessage(thumbnail.Handle, 0x02a3, IntPtr.Zero, IntPtr.Zero);
        SendMessage(thumbnail.Handle, 0x0202, IntPtr.Zero, IntPtr.Zero);
        Assert.Equal(1, entered);
        Assert.Equal(1, exited);
        Assert.Equal(0, clicks);
    }

    [Fact]
    public void SelectedPreviewCanBeDestroyedByItsOwnClickCallback()
    {
        using var source = new NativeSource();
        using var thumbnail = new ThumbnailWindow(source.Handle, -12000, -12000, 144, 81, owner: source.Handle);
        Assert.Equal(source.Handle, GetWindow(thumbnail.Handle, 4)); // GW_OWNER
        thumbnail.Clicked = thumbnail.Dispose;
        SendMessage(thumbnail.Handle, 0x0201, IntPtr.Zero, IntPtr.Zero);
        SendMessage(thumbnail.Handle, 0x0202, IntPtr.Zero, IntPtr.Zero);
        Assert.False(IsWindow(thumbnail.Handle));
        thumbnail.Dispose();
    }

    [Fact]
    public void ClosingThePopupOwnerAlsoReleasesItsNativeThumbnail()
    {
        using var source = new NativeSource();
        using var owner = new NativeSource();
        using var thumbnail = new ThumbnailWindow(source.Handle, -12000, -12000, 144, 81, owner: owner.Handle);
        owner.Dispose();
        Assert.False(IsWindow(thumbnail.Handle));
        thumbnail.Dispose();
    }

    private sealed class NativeSource : IDisposable
    {
        public IntPtr Handle { get; } = CreateWindowEx(0, "STATIC", "Zerio preview input regression", 0x80000000,
            -12000, -12000, 160, 100, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        public void Dispose() => DestroyWindow(Handle);
    }

    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(uint extended, string cls, string title, uint style,
        int x, int y, int w, int h, IntPtr owner, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
}
