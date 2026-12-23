using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
namespace CedroModernDock.Tests;
public class WindowManagementTests
{
    [Fact]
    public void RunningApplicationActivatesExistingWindowWithoutLaunching()
    {
        var gateway = new Windows { Open = new() { new((IntPtr)10,"Minimized") } };
        var service = new WindowPreviewService(gateway);
        Assert.True(service.TryActivateOrSelect(@"D:\app.exe", _ => throw new Exception("Unexpected selector")));
        Assert.Equal((IntPtr)10, gateway.Activated);
    }
    [Fact]
    public void MultipleWindowsOfferSelectionAndDoNotChooseArbitrarily()
    {
        var gateway = new Windows { Open = new() { new((IntPtr)10,"One"),new((IntPtr)20,"Two") } };
        List<WindowInfo>? offered = null;
        Assert.True(new WindowPreviewService(gateway).TryActivateOrSelect(@"D:\app.exe", items => offered = items));
        Assert.Equal(2, offered!.Count);
        Assert.Equal(IntPtr.Zero, gateway.Activated);
    }
    [Fact]
    public void NoVisibleWindowAllowsNormalLaunch()
        => Assert.False(new WindowPreviewService(new Windows()).TryActivateOrSelect(@"D:\app.exe", _ => throw new Exception()));
    [Fact]
    public void PreviewCloseTargetsOnlySelectedHandle()
    {
        var gateway = new Windows { Open = new() { new((IntPtr)10,"One"),new((IntPtr)20,"Two") } };
        new WindowPreviewService(gateway).Close(gateway.Open[0]);
        Assert.Equal((IntPtr)10, gateway.Closed);
        Assert.Single(gateway.Open);
        Assert.Equal((IntPtr)20,gateway.Open[0].Handle);
    }
    private sealed class Windows : IWindowQueryGateway
    {
        public List<WindowInfo> Open = new(); public IntPtr Activated,Closed;
        public List<WindowInfo> FindOpenWindows(string? path) => Open;
        public List<RunningWindowInfo> FindTaskbarWindows() => new();
        public void Activate(WindowInfo window) => Activated = window.Handle;
        public void Close(WindowInfo window) { Closed = window.Handle; Open.Remove(window); }
    }
}