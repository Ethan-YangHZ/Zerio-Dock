using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
namespace CedroModernDock.Tests;
public class WindowToggleTests
{
    [Theory][InlineData(true)][InlineData(false)]
    public void ARepeatedTransitionCallbackExecutesOnlyOneNativeWindowOperation(bool minimize)
    {
        var gateway=new Gateway{Foreground=minimize?(IntPtr)10:(IntPtr)99};
        new WindowPreviewService(gateway).ToggleOrSelect(gateway.Windows,_=>throw new Exception(),gateway.Foreground,
            (_,_,apply)=>{apply();apply();});
        Assert.Equal(1,gateway.Operations);
        Assert.Equal((IntPtr)10,minimize?gateway.Minimized:gateway.Activated);
    }
    [Fact] public void ClickingForegroundWindowMinimizesWithoutClosing()
    {
        var gateway = new Gateway { Foreground = (IntPtr)10 };
        var service = new WindowPreviewService(gateway);
        Assert.True(service.TryToggleOrSelect("app.exe", _ => throw new Exception()));
        Assert.Equal((IntPtr)10, gateway.Minimized);
        Assert.Equal(IntPtr.Zero, gateway.Activated);
    }
    [Fact] public void MinimizedWindowRestoresEvenIfForegroundHandleIsStale()
    {
        var gateway = new Gateway { Foreground = (IntPtr)10, Iconic = true };
        new WindowPreviewService(gateway).TryToggleOrSelect("app.exe", _ => throw new Exception());
        Assert.Equal((IntPtr)10, gateway.Activated);
        Assert.Equal(IntPtr.Zero, gateway.Minimized);
    }
    [Fact] public void CoveredWindowActivatesWithoutMinimizingAnotherApp()
    {
        var gateway = new Gateway { Foreground = (IntPtr)99 };
        new WindowPreviewService(gateway).TryToggleOrSelect("app.exe", _ => throw new Exception());
        Assert.Equal((IntPtr)10, gateway.Activated);
        Assert.Equal(IntPtr.Zero, gateway.Minimized);
    }
    [Fact] public void MultipleWindowsMinimizeOnlyForegroundMember()
    {
        var gateway = new Gateway { Foreground = (IntPtr)20, Windows = new() { new((IntPtr)10,"One"), new((IntPtr)20,"Two") } };
        new WindowPreviewService(gateway).TryToggleOrSelect("app.exe", _ => throw new Exception("Wrong selector"));
        Assert.Equal((IntPtr)20, gateway.Minimized);
        Assert.Equal(IntPtr.Zero, gateway.Activated);
    }
    [Fact] public void MultipleCoveredWindowsOfferExistingPreview()
    {
        var gateway = new Gateway { Foreground = (IntPtr)99, Windows = new() { new((IntPtr)10,"One"), new((IntPtr)20,"Two") } };
        List<WindowInfo>? offered = null;
        new WindowPreviewService(gateway).TryToggleOrSelect("app.exe", items => offered=items);
        Assert.Equal(2, offered!.Count);
        Assert.Equal(IntPtr.Zero, gateway.Activated);
        Assert.Equal(IntPtr.Zero, gateway.Minimized);
    }
    [Fact] public void NoWindowsAllowsNormalLaunch()
    {
        Assert.False(new WindowPreviewService(new Gateway { Windows = new() }).TryToggleOrSelect("app.exe", _ => throw new Exception()));
    }
    [Fact] public void SlowWindowLookupPreservesTheClickTimeForeground()
    {
        var gateway=new Gateway{Foreground=(IntPtr)10};
        gateway.DuringQuery=()=>gateway.Foreground=(IntPtr)99;
        new WindowPreviewService(gateway).TryToggleOrSelect("arbitrary.exe",_=>throw new Exception());
        Assert.Equal((IntPtr)10,gateway.Minimized);
        Assert.Equal(IntPtr.Zero,gateway.Activated);
    }
    [Fact] public void ApplicationRestoreIsUsedWhenNoTaskbarWindowExists()
    {
        var gateway=new BackgroundGateway();
        Assert.True(new WindowPreviewService(gateway).TryToggleOrSelect(@"D:\Apps\Chat\chat.exe",_=>throw new Exception("Only one existing main window")));
        Assert.Equal((IntPtr)74,gateway.Activated);
        Assert.Empty(gateway.FindTaskbarWindows());
    }
    [Fact] public async Task AsyncDockLookupExcludesHiddenPlaceholdersAndRestoresSeparately()
    {
        var service=new WindowPreviewService(new BackgroundGateway());
        var windows=await service.FindOpenWindowsAsync(@"D:\Apps\Chat\chat.exe");
        Assert.Empty(windows);
        Assert.Equal(BackgroundApplicationRestoreResult.Restored,await service.RestoreBackgroundApplicationAsync(@"D:\Apps\Chat\chat.exe"));
        Assert.Empty(service.LoadPreview(new CedroModernDock.Core.Models.DockProgramItemModel("Chat",@"D:\Apps\Chat\chat.exe")));
    }
    [Theory][InlineData(true)][InlineData(false)]
    public void DockTransitionDefersNativeOperationAndRetainsSelectedWindow(bool minimize)
    {
        var gateway=new Gateway{Foreground=minimize?(IntPtr)10:(IntPtr)99};
        Action? apply=null; bool? direction=null; WindowInfo? selected=null;
        new WindowPreviewService(gateway).ToggleOrSelect(gateway.Windows,_=>throw new Exception(),gateway.Foreground,
            (window,shrinking,operation)=>{selected=window;direction=shrinking;apply=operation;});
        Assert.Equal((IntPtr)10,selected!.Handle);Assert.Equal(minimize,direction);
        Assert.Equal(IntPtr.Zero,gateway.Minimized);Assert.Equal(IntPtr.Zero,gateway.Activated);
        apply!();
        Assert.Equal((IntPtr)10,minimize?gateway.Minimized:gateway.Activated);
    }
    [Fact] public void WindowSelectionDoesNotAnimateUntilAWindowIsChosen()
    {
        var gateway=new Gateway{Foreground=(IntPtr)99,Windows=new(){new((IntPtr)10,"One"),new((IntPtr)20,"Two")}};
        bool selected=false;
        new WindowPreviewService(gateway).ToggleOrSelect(gateway.Windows,_=>selected=true,gateway.Foreground,
            (_,_,_)=>throw new Exception("No window selected yet"));
        Assert.True(selected);
    }
    private sealed class BackgroundGateway:IWindowQueryGateway
    {
        public IntPtr Activated;
        public List<WindowInfo> FindOpenWindows(string? path)=>new();
        public BackgroundApplicationRestoreResult RestoreBackgroundApplication(string? path)
        {Activated=(IntPtr)74;return BackgroundApplicationRestoreResult.Restored;}
        public List<RunningWindowInfo> FindTaskbarWindows()=>new();
        public void Activate(WindowInfo window)=>Activated=window.Handle;
        public void Close(WindowInfo window)=>throw new Exception("Do not close a background application");
    }
    private sealed class Gateway : IWindowQueryGateway, IWindowStateGateway
    {
        public List<WindowInfo> Windows = new() { new((IntPtr)10,"App") };
        public IntPtr Foreground, Activated, Minimized;
        public int Operations;
        public bool Iconic; public Action? DuringQuery;
        public List<WindowInfo> FindOpenWindows(string? path) { DuringQuery?.Invoke(); return Windows; }
        public List<RunningWindowInfo> FindTaskbarWindows() => new();
        public IntPtr GetForegroundWindow() => Foreground;
        public bool IsMinimized(WindowInfo window) => Iconic;
        public void Minimize(WindowInfo window) {Operations++;Minimized=window.Handle;}
        public void Activate(WindowInfo window) {Operations++;Activated=window.Handle;}
        public void Close(WindowInfo window) => throw new Exception("Toggle must never close.");
    }
}
