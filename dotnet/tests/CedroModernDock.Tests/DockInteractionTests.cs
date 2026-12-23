using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Persistence;
using CedroModernDock.ViewModels;
using CedroModernDock.Views;

namespace CedroModernDock.Tests;

public class DockInteractionTests
{
    [AvaloniaTheory]
    [InlineData(0, 9, false)]
    [InlineData(9, 0, false)]
    [InlineData(3, 4, false)]
    [InlineData(4, 3, false)]
    [InlineData(2, 7, false)]
    [InlineData(1, 8, true)]
    [InlineData(8, 1, true)]
    public void PointerDragReordersAndPersistsWithoutLaunching(int from, int to, bool vertical)
    {
        using var f = new Fixture(vertical);
        var expected = f.Dock.GetItems().Select(i => i.Label).ToList();
        string dragged = expected[from];
        expected.RemoveAt(from);
        expected.Insert(to, dragged);
        var buttons = f.Buttons();
        var start = buttons[from].TranslatePoint(new Point(buttons[from].Bounds.Width / 2, buttons[from].Bounds.Height / 2), f.Window)!.Value;
        var end = buttons[to].TranslatePoint(new Point(buttons[to].Bounds.Width / 2, buttons[to].Bounds.Height / 2), f.Window)!.Value;
        var position = f.Window.Position;
        f.Window.MouseDown(start, MouseButton.Left);
        f.Window.MouseMove(end);
        Assert.Equal(position, f.Window.Position);
        f.Window.MouseUp(end, MouseButton.Left);
        f.Settle();
        Assert.Equal(expected, f.Vm.Items.Select(i => i.Item.Label));
        Assert.Equal(expected, new DockService(f.Repository).GetItems().Select(i => i.Label));
        Assert.Equal(0, f.Launches.Count);
        Assert.Equal(position, f.Window.Position);
        // A second drag in the same instance exercises restored capture and visuals.
        var reversed = f.Buttons();
        start = reversed[to].TranslatePoint(new Point(reversed[to].Bounds.Width / 2, reversed[to].Bounds.Height / 2), f.Window)!.Value;
        end = reversed[from].TranslatePoint(new Point(reversed[from].Bounds.Width / 2, reversed[from].Bounds.Height / 2), f.Window)!.Value;
        f.Window.MouseDown(start, MouseButton.Left);
        f.Window.MouseMove(end);
        f.Window.MouseUp(end, MouseButton.Left);
        f.Settle();
        Assert.Equal(Enumerable.Range(0, 10).Select(i => $"App{i}"), f.Repository.Load().Items.Select(i => i.Label));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReleasingDraggedPinOutsideTheDockRemovesOnlyThatPin(bool outsideWindow)
    {
        using var f = new Fixture();
        var button = f.Buttons()[2];
        var start = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), f.Window)!.Value;
        var surface = f.Window.FindControl<Border>("DockSurface")!;
        var outside = new Point(start.X, outsideWindow ? -24 : surface.Bounds.Top - 24);
        var expected = f.Dock.GetItems().Where((_, index) => index != 2).Select(item => item.Label).ToArray();

        f.Window.MouseDown(start, MouseButton.Left);
        f.Window.MouseMove(outside);
        Assert.Equal(10, f.Repository.Load().Items.Count);
        f.Window.MouseUp(outside, MouseButton.Left);
        f.Settle();

        Assert.Equal(expected, f.Repository.Load().Items.Select(item => item.Label));
        Assert.Equal(expected, f.Vm.Items.Select(item => item.Label));
        Assert.Equal(0, f.Launches.Count);
    }

    [AvaloniaFact]
    public void DraggingOutsideAndBackIntoTheDockStillReorders()
    {
        using var f = new Fixture();
        var buttons = f.Buttons();
        var start = buttons[0].TranslatePoint(new Point(buttons[0].Bounds.Width / 2, buttons[0].Bounds.Height / 2), f.Window)!.Value;
        var target = buttons[2].TranslatePoint(new Point(buttons[2].Bounds.Width / 2, buttons[2].Bounds.Height / 2), f.Window)!.Value;
        var surface = f.Window.FindControl<Border>("DockSurface")!;
        var outside = new Point(start.X, surface.Bounds.Top - 24);

        f.Window.MouseDown(start, MouseButton.Left);
        f.Window.MouseMove(outside);
        f.Window.MouseMove(target);
        f.Window.MouseUp(target, MouseButton.Left);
        f.Settle();

        Assert.Equal(10, f.Repository.Load().Items.Count);
        Assert.Equal("App0", f.Repository.Load().Items[2].Label);
        Assert.Equal(0, f.Launches.Count);
    }

    [AvaloniaFact]
    public void ClickAndSmallMovementStillLaunchAndRightClickDoesNotReorder()
    {
        using var f = new Fixture();
        var button = f.Buttons()[2];
        var start = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), f.Window)!.Value;
        f.Window.MouseDown(start, MouseButton.Left);
        f.Window.MouseMove(start + new Vector(2, 1));
        f.Window.MouseUp(start + new Vector(2, 1), MouseButton.Left);
        Assert.Equal(1, f.Launches.Count);
        f.Window.MouseDown(start, MouseButton.Right);
        f.Window.MouseMove(start + new Vector(100, 0));
        f.Window.MouseUp(start + new Vector(100, 0), MouseButton.Right);
        Assert.Equal(1, f.Launches.Count);
        Assert.Equal("App2", f.Repository.Load().Items[2].Label);
    }

    [AvaloniaFact]
    public void AddRemoveAndResizeUseStableMeasuredContentAndKeepExistingControls()
    {
        using var f = new Fixture();
        var original = f.Vm.Items.ToArray();
        var bar=f.Window.FindControl<Border>("DockBar")!;
        var initialWidth = bar.Bounds.Width;
        f.Dock.AddItem(new DockProgramItemModel("New", @"D:\test\new.exe"));
        f.Vm.UpdateDockUI();
        f.Settle();
        Assert.True(bar.Bounds.Width > initialWidth);
        Assert.Same(original[0], f.Vm.Items[0]);
        var addedWidth = bar.Bounds.Width;
        f.Dock.RemoveItem(10);
        f.Vm.UpdateDockUI();
        f.Settle();
        Assert.Equal(initialWidth, bar.Bounds.Width, 2);
        f.Services.AppearanceService.SetIconsSize(64);
        f.Vm.UpdateDockUI();
        f.Settle();
        Assert.True(bar.Bounds.Width > addedWidth);
        Assert.All(f.Vm.Items, vm => Assert.Equal(64, vm.IconSize));
        var position = f.Window.Position;
        var size = f.Window.ClientSize;
        var button = f.Buttons()[4];
        f.Window.MouseMove(button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), f.Window)!.Value);
        f.Settle();
        Assert.Equal(size, f.Window.ClientSize);
        Assert.Equal(position, f.Window.Position);
    }

    [AvaloniaFact]
    public void EscapeCancelsDragAndTheNextClickStillLaunches()
    {
        using var f = new Fixture();
        var buttons = f.Buttons();
        Point start = buttons[0].TranslatePoint(new Point(16, 16), f.Window)!.Value;
        Point end = new(start.X, f.Window.FindControl<Border>("DockSurface")!.Bounds.Top - 24);
        f.Window.MouseDown(start, MouseButton.Left);
        f.Window.MouseMove(end);
        f.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        f.Window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        f.Window.MouseUp(end, MouseButton.Left);
        Assert.Equal("App0", f.Repository.Load().Items[0].Label);
        Assert.Equal(10, f.Repository.Load().Items.Count);
        Assert.Equal(0, f.Launches.Count);
        f.Window.MouseDown(start, MouseButton.Left);
        f.Window.MouseUp(start, MouseButton.Left);
        Assert.Equal(1, f.Launches.Count);
    }

    [AvaloniaFact]
    public void CollectionChangeDuringDragCancelsSafelyAndRecenters()
    {
        using var f = new Fixture();
        var buttons = f.Buttons();
        Point start = buttons[0].TranslatePoint(new Point(16, 16), f.Window)!.Value;
        Point end = buttons[6].TranslatePoint(new Point(16, 16), f.Window)!.Value;
        f.Window.MouseDown(start, MouseButton.Left);
        f.Window.MouseMove(end);
        f.Dock.AddItem(new DockFolderItemModel("Folder", @"D:\test"));
        f.Vm.UpdateDockUI();
        f.Window.MouseUp(end, MouseButton.Left);
        f.Settle();
        Assert.Equal("App0", f.Repository.Load().Items[0].Label);
        Assert.Equal(11, f.Vm.Items.Count);
        Assert.Equal(0, f.Launches.Count);
        f.AssertCentered();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void MultipleAddsRemovesAndSpacingKeepBottomCenter(bool vertical)
    {
        using var f = new Fixture(vertical);
        f.AssertCentered();
        for (int i = 0; i < 4; i++)
        {
            f.Dock.AddItem(new DockProgramItemModel($"Extra{i}", $@"D:\test\extra{i}.exe"));
            f.Vm.UpdateDockUI();
            f.Settle();
            f.AssertCentered();
        }
        for (int i = 0; i < 4; i++)
        {
            f.Dock.RemoveItem(f.Dock.GetItems().Count - 1);
            f.Vm.UpdateDockUI();
            f.Settle();
            f.AssertCentered();
        }
        f.Services.AppearanceService.SetSpacingBetweenIcons(12);
        f.Vm.UpdateDockUI();
        f.Settle();
        f.AssertCentered();
        f.Dock.GetDock().SetDockPosition(123,456);
        f.Dock.AddItem(new DockProgramItemModel("Extra", @"D:\test\free.exe"));
        f.Vm.UpdateDockUI();
        f.Settle();
        f.AssertCentered();
    }

    [AvaloniaFact]
    public void SystemAndSettingsItemsCanBeSortedWithoutLosingTheirCommands()
    {
        using var f = new Fixture();
        f.Dock.AddItem(new DockSettingsItemModel());
        f.Dock.AddItem(new DockWindowsModuleItemModel("This PC", "This PC"));
        f.Vm.UpdateDockUI();
        f.Settle();
        var settings = f.Vm.Items[10];
        f.Vm.MoveDockItem(settings, 0);
        int settingsOpened = 0;
        f.Vm.OpenSettingsAction = () => settingsOpened++;
        settings.ClickCommand.Execute(settings);
        Assert.Equal(1, settingsOpened);
        var module = f.Vm.Items[^1];
        f.Vm.MoveDockItem(module, 0);
        module.ClickCommand.Execute(module);
        Assert.Equal(1, f.Launches.Count);
        Assert.IsType<DockWindowsModuleItemModel>(f.Repository.Load().Items[0]);
        Assert.IsType<DockSettingsItemModel>(f.Repository.Load().Items[1]);
    }
    [AvaloniaFact]
    public void FailedOrderSaveLeavesBothLiveAndStoredOrderIntact()
    {
        using var f = new Fixture();
        var expected = f.Dock.GetItems().ToArray();
        using (var locked = File.Open(f.ConfigPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var error = Record.Exception(() => f.Vm.MoveDockItem(f.Vm.Items[0], 9));
            Assert.True(error is IOException or UnauthorizedAccessException);
            Assert.Equal(expected, f.Dock.GetItems());
            Assert.Equal(expected, f.Vm.Items.Select(i => i.Item));
        }
        Assert.Equal(expected.Select(i => i.Label), f.Repository.Load().Items.Select(i => i.Label));
    }
    [AvaloniaFact]
    public void RealSizeChangeDuringVerticalDragCancelsTheStaleSlots()
    {
        using var f = new Fixture(vertical: true);
        var buttons = f.Buttons();
        var start = buttons[1].TranslatePoint(new Point(16, 16), f.Window)!.Value;
        var end = buttons[7].TranslatePoint(new Point(16, 16), f.Window)!.Value;
        f.Window.MouseDown(start, MouseButton.Left);
        f.Window.MouseMove(end);
        f.Services.AppearanceService.SetIconsSize(f.Vm.IconsSize + 8);
        f.Vm.UpdateDockUI();
        f.Settle();
        f.Window.MouseUp(end, MouseButton.Left);
        f.Settle();
        Assert.Equal(Enumerable.Range(0, 10).Select(i => $"App{i}"), f.Repository.Load().Items.Select(i => i.Label));
        Assert.Equal(0, f.Launches.Count);
        f.AssertCentered();
    }
    [AvaloniaFact]
    public async Task BlankAndProgramContextMenusRemainDistinct()
    {
        using var f=new Fixture();ContextMenu? opened=null;
        using var subscription=MenuBase.OpenedEvent.AddClassHandler<ContextMenu>((menu,_)=>opened=menu);
        var iconRequest=new ContextRequestedEventArgs { Source=f.Buttons()[0] };
        f.Buttons()[0].RaiseEvent(iconRequest);
        for(int attempt=0;opened==null&&attempt<100;attempt++){await Task.Delay(10);f.Settle();}
        Assert.NotNull(opened);Assert.True(iconRequest.Handled);Assert.Contains(opened.Items.OfType<MenuItem>(), item => Equals(item.Header,f.Services.LocalizationService.Text("dock.menu.unpin")));opened.Close();
        int settingsOpened=0;f.Vm.OpenSettingsAction=()=>settingsOpened++;
        var blankRequest=new ContextRequestedEventArgs { Source=f.Window.FindControl<Border>("DockBar") };
        f.Window.FindControl<Border>("DockBar")!.RaiseEvent(blankRequest);f.Settle();
        Assert.True(blankRequest.Handled);Assert.NotNull(opened);
        var entries=opened.Items.OfType<MenuItem>().ToArray();
        Assert.Equal(new[]{f.Services.LocalizationService.Text("dock.menu.taskManager"),f.Services.LocalizationService.Text("dock.menu.taskbarSettings"),"刷新图标","添加 Windows 模块…",f.Services.LocalizationService.Text("dock.menu.settings")},entries.Select(e=>e.Header!.ToString()));
        entries[4].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(1,settingsOpened);Assert.Equal(0,f.Launches.Count);opened.Close();
    }
    [AvaloniaFact]
    public void ShellEntryContextKeepsFileActionsWithoutFolderCustomization()
    {
        using var f=new Fixture();var folder=new DockFolderItemModel("Private folder",Path.GetTempPath());
        f.Dock.AddItem(folder);f.Vm.UpdateDockUI();f.Settle();ContextMenu? opened=null;
        using var subscription=MenuBase.OpenedEvent.AddClassHandler<ContextMenu>((menu,_)=>opened=menu);
        var request=new ContextRequestedEventArgs { Source=f.Buttons().Last() };
        f.Buttons().Last().RaiseEvent(request);f.Settle();
        Assert.True(request.Handled);Assert.NotNull(opened);
        var entries=opened.Items.OfType<MenuItem>().ToArray();
        Assert.DoesNotContain(entries,e=>Equals(e.Header,f.Services.LocalizationService.Text("dock.menu.changeIcon")));
        Assert.DoesNotContain(entries,e=>Equals(e.Header,f.Services.LocalizationService.Text("dock.menu.resetIcon")));
        Assert.Contains(entries,e=>Equals(e.Header,f.Services.LocalizationService.Text("dock.menu.openLocation")));
        Assert.DoesNotContain(entries,e=>Equals(e.Header,f.Services.LocalizationService.Text("dock.menu.taskManager")));
        Assert.Equal(0,f.Launches.Count);opened.Close();
    }
    [AvaloniaFact]
    public void LegacyCoordinatesNeverOverrideTheBottomAnchor()
    {
        using var f=new Fixture();
        var dock=f.Dock.GetDock();
        dock.SetDockPosition(123,234);
        dock.PositioningMode=DockPositioningMode.DYNAMIC;
        dock.BottomFlush=false;
        f.Repository.Save(dock);
        var loaded=f.Repository.Load();
        Assert.True(loaded.BottomFlush);
        Assert.Equal(DockPositioningMode.STATIC,loaded.PositioningMode);
        Assert.Equal((0,0,0,0),(loaded.TopSpacing,loaded.BottomSpacing,loaded.LeftSpacing,loaded.RightSpacing));
    }
    [AvaloniaFact]
    public async Task HiddenDockReturnsToItsVisibleBottomAnchor()
    {
        using var f=new Fixture();
        f.Dock.GetDock().AutoHide=new(){Enabled=true,HideDelay=5000,AnimationSpeed=0};f.Vm.UpdateDockUI();f.Settle();
        var visible=f.Window.StableDockPosition;
        typeof(MainWindow).GetMethod("StartSlide",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.Invoke(f.Window,new object[]{false});
        await Task.Delay(250);f.Settle();Assert.Equal(DockVisibilityState.Hidden,f.Window.VisibilityState);
        Assert.Equal(visible,f.Window.StableDockPosition);
        f.Dock.GetDock().AutoHide=DockAutoHideModel.CreateFixedProfile(enabled: false);f.Vm.UpdateDockUI();f.Settle();
        Assert.Equal(visible,f.Window.Position);
        f.AssertCentered();
    }
    [AvaloniaTheory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    public void BottomCenterUsesPhysicalMonitorBounds(double scale)
    {
        var bounds = new ScreenBounds(-1920,-200,1920,1080);
        var (x,y) = DockPositioningService.BottomCenter(640,64,bounds,scale);
        Assert.Equal(-960,x+320*scale);
        Assert.Equal(880,y+64*scale);
    }
    [AvaloniaFact]
    public async Task SensorHoverPreventsHideTimer()
    {
        using var f=new Fixture();f.Dock.GetDock().AutoHide=new(){Enabled=true,HideDelay=30,AnimationSpeed=0};f.Vm.UpdateDockUI();f.Settle();
        typeof(MainWindow).GetField("_edgePointer",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.SetValue(f.Window,true);
        await Task.Delay(180);f.Settle();Assert.Equal(DockVisibilityState.Visible,f.Window.VisibilityState);
    }
    [AvaloniaFact]
    public void AuroraGlassRemainsEnabledAndKeepsAnimationPaddingTransparent()
    {
        using var f=new Fixture();
        var glass=(GlassSurface)typeof(MainWindow).GetField("_glassSurface",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(f.Window)!;
        foreach(int size in new[]{24,35,48})
        {
            f.Dock.GetDock().AuroraOptions = new() { IconSize = size };f.Vm.UpdateDockUI();f.Settle();
            Assert.True(glass.IsEnabled);
            Assert.True(f.Window.FindControl<AuroraFloor>("AuroraMaterial")!.IsVisible);
            var surface = f.Window.FindControl<Border>("DockSurface")!;
            var tint = Assert.IsType<Avalonia.Media.LinearGradientBrush>(surface.Background);
            Assert.Equal(3, tint.GradientStops.Count);
            Assert.Equal(new[]{WindowTransparencyLevel.Transparent},f.Window.TransparencyLevelHint);
            Assert.Equal(20,surface.CornerRadius.TopLeft);
            Assert.Empty(f.Window.GetVisualDescendants().OfType<ExperimentalAcrylicBorder>());
        }
    }
    private sealed class Fixture : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "cedro-dock-tests-" + Guid.NewGuid().ToString("N"));
        public string ConfigPath => Path.Combine(_directory, "config.json");
        public JsonDockRepository Repository { get; }
        public DockService Dock { get; }
        public AppServices Services { get; }
        public MainWindowViewModel Vm { get; }
        public MainWindow Window { get; }
        public LaunchRecorder Launches { get; } = new();
        public Fixture(bool vertical = false)
        {
            Repository = new JsonDockRepository(Path.Combine(_directory, "config.json"));
            Repository.Save(new DockModel
            {
                IconsSize = 32, SpacingBetweenIcons = 5,
                Items = Enumerable.Range(0, 10).Select(i => (DockItem)new DockProgramItemModel($"App{i}", $@"D:\test\{i}.exe")).ToList()
            });
            Dock = new DockService(Repository);
            Dock.GetDock().VerticalDock = vertical;
            Services = new AppServices(Dock, new DockAppearanceService(Dock), new DockPositioningService(Dock, new ScreenProvider()),
                new DockItemActionService(Launches, Launches, Launches), new WindowPreviewService(new NoWindows()), new NoIcons(), new LocalizationService(Dock));
            Vm = new MainWindowViewModel(Services);
            Window = new MainWindow { DataContext = Vm };
            Window.SetAppServices(Services);
            // These motion tests run with a visible ordinary application on the target screen.
            typeof(MainWindow).GetField("_ordinaryForeground",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.SetValue(Window,true);
            Window.Show();
            Vm.UpdateDockUI();
            Settle();
        }
        public void AssertCentered()
        {
            var area = Window.Screens.Primary!.Bounds;
            var bar = Window.FindControl<Border>("DockBar")!;
            var origin = bar.TranslatePoint(default,Window)!.Value;
            var center = Window.Position.X + (origin.X + bar.Bounds.Width/2) * Window.RenderScaling;
            var bottom = Window.Position.Y + (origin.Y + bar.Bounds.Height) * Window.RenderScaling;
            Assert.InRange(Math.Abs(center - (area.X + area.Width/2d)),0,1.5);
            Assert.InRange(Math.Abs(bottom - area.Bottom),0,1.5);
        }
        public Button[] Buttons() => Window.GetVisualDescendants().OfType<Button>().Where(b => b.DataContext is DockItemViewModel).ToArray();
        public void Settle() { Dispatcher.UIThread.RunJobs(); Window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); Window.UpdateLayout(); }
        public void Dispose() { Window.Close(); Vm.Shutdown(); Directory.Delete(_directory, true); }
    }
    private sealed class ScreenProvider : IScreenBoundsProvider
    {
        public ScreenBounds GetPrimaryScreenBounds() => new(0, 0, 1920, 1080);
    }
    private sealed class NoIcons : IIconGateway
    {
        public string? ResolveProgramIcon(string path) => null;
        public string? ResolveFolderIcon(string path) => null;
        public void CacheProgramIcon(string path) { }
        public void CacheFolderIcon(string path) { }
    }
    private sealed class NoWindows : IWindowQueryGateway
    {
        public List<WindowInfo> FindOpenWindows(string? path) => new();
        public List<RunningWindowInfo> FindTaskbarWindows() => new();
        public void Activate(WindowInfo info) { }
        public void Close(WindowInfo info) { }
    }
    private sealed class LaunchRecorder : IProgramLauncher, IFolderLauncher, IWindowsModuleLauncher
    {
        public int Count { get; private set; }
        public bool Launch(string path, string label) { Count++; return true; }
        void IFolderLauncher.Launch(string path, string label) => Count++;
        void IWindowsModuleLauncher.Launch(string module, string label) => Count++;
    }
}
