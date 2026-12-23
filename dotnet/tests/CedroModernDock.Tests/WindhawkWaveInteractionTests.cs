using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Persistence;
using CedroModernDock.ViewModels;
using CedroModernDock.Views;

namespace CedroModernDock.Tests;

public sealed class WindhawkWaveInteractionTests
{
    [AvaloniaTheory][InlineData(false)][InlineData(true)]
    public async Task TransparentAnimationRoomDoesNotTriggerWaveAndLeavingSurfaceRestoresIcons(bool vertical)
    {
        using var f=new Fixture(vertical);f.StopIndicatorPolling();
        var surface=f.Window.FindControl<Border>("DockSurface")!;
        Point Outside()=>vertical?new Point(surface.Bounds.Left-4,surface.Bounds.Center.Y):new Point(surface.Bounds.Center.X,surface.Bounds.Top-4);
        foreach(var outside in new[]{Outside(),new Point(surface.Bounds.Left+.1,surface.Bounds.Top+.1),new Point(surface.Bounds.Right+4,surface.Bounds.Center.Y),new Point(surface.Bounds.Center.X,surface.Bounds.Bottom+4)})
        {
            f.Window.MouseMove(outside);await f.Animate(10);
            Assert.All(f.Buttons(),b=>Assert.Equal(1,f.Scale(b),4));Assert.False(f.Window.WaveFramePending);
        }
        var button=f.Buttons()[4];f.Window.MouseMove(f.StableCenter(button));await f.Animate(40);Assert.True(f.Scale(button)>1.1);
        f.Window.MouseMove(Outside());await f.Animate(40);Assert.All(f.Buttons(),b=>Assert.Equal(1,f.Scale(b),4));
        Assert.False(f.Window.WaveFramePending);
    }
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BackgroundTracksMagnifiedEndIconsAndReturnsWithoutMovingLayout(bool vertical)
    {
        using var f=new Fixture(vertical);
        var surface=f.Window.FindControl<Border>("DockSurface");Assert.NotNull(surface);
        var original=surface.Bounds;var position=f.Window.Position;var size=f.Window.ClientSize;
        foreach(var button in new[]{f.Window.FindControl<Button>("LaunchpadButton")!,f.Buttons()[^1]})
        {
            f.Window.MouseMove(f.StableCenter(button));
            for(int frame=0;frame<24;frame++)
            {
                await f.Animate(1);
                foreach(var icon in f.Buttons().Prepend(f.Window.FindControl<Button>("LaunchpadButton")!))
                {
                    var bounds=new Rect(icon.Bounds.Size).TransformToAABB(icon.TransformToVisual(f.Window)!.Value);
                    Assert.True(vertical?bounds.Top>=surface.Bounds.Top-.5&&bounds.Bottom<=surface.Bounds.Bottom+.5
                        :bounds.Left>=surface.Bounds.Left-.5&&bounds.Right<=surface.Bounds.Right+.5,$"{bounds} outside {surface.Bounds}");
                }
                Assert.Equal(vertical?original.Width:original.Height,vertical?surface.Bounds.Width:surface.Bounds.Height);
                Assert.Equal(position,f.Window.Position);Assert.Equal(size,f.Window.ClientSize);
            }
            Assert.True(vertical?surface.Bounds.Height>original.Height:surface.Bounds.Width>original.Width);
        }
        f.Window.MouseMove(new Point(-100,-100));await f.Animate(40);
        Assert.Equal(original,surface.Bounds);
    }
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void WaveAddsTransparentRoomWithoutChangingBackgroundSizeOrScreenAnchor(bool vertical)
    {
        using var f = new Fixture(vertical, waveEnabled: false);
        Size original = f.Bar.Bounds.Size;
        Point originalScreen = f.BackgroundScreenOrigin();
        f.Dock.GetDock().AuroraOptions = f.Dock.GetDock().EffectiveAuroraOptions with { MagnificationEnabled = true };
        f.Vm.UpdateDockUI(); f.Settle();
        Assert.Equal(original, f.Bar.Bounds.Size);
        Assert.InRange(Math.Abs(f.BackgroundScreenOrigin().X - originalScreen.X), 0, 1);
        Assert.InRange(Math.Abs(f.BackgroundScreenOrigin().Y - originalScreen.Y), 0, 1);
        Assert.True(f.Window.ClientSize.Width > f.Bar.Bounds.Width);
        Assert.True(f.Window.ClientSize.Height > f.Bar.Bounds.Height);
        if (!vertical)
        {
            var screen = f.Window.Screens.Primary!;
            Assert.InRange(Math.Abs(f.BackgroundScreenOrigin().Y + f.Bar.Bounds.Height * f.Window.RenderScaling - screen.Bounds.Bottom), 0, 1);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HoverMagnifiesNeighborsAndMovesThemWithoutMovingOrRemeasuringDock(bool vertical)
    {
        using var f = new Fixture(vertical);
        var buttons = f.Buttons(); var position = f.Window.Position;
        var size = f.Window.ClientSize; var barSize = f.Bar.Bounds.Size;
        f.Window.MouseMove(f.Center(buttons[4]));
        await f.Animate();
        Assert.True(f.Scale(buttons[4]) > 1.1);
        Assert.True(f.Scale(buttons[3]) > 1.01);
        Assert.True(f.Scale(buttons[5]) > 1.01);
        Assert.True(Math.Abs(f.Offset(buttons[3], vertical)) > 0.1 || Math.Abs(f.Offset(buttons[5], vertical)) > 0.1);
        for (int i = 0; i < 10; i++)
        {
            f.Window.MouseMove(f.Center(buttons[i]));
            await f.Animate(4);
            Assert.Equal(position, f.Window.Position);
            Assert.Equal(size, f.Window.ClientSize);
            Assert.Equal(barSize, f.Bar.Bounds.Size);
        }
        Assert.Empty(f.Launches.Labels);
    }

    [AvaloniaFact]
    public async Task PointerExitRestoresScaleOffsetsAndStopsRequestingFrames()
    {
        using var f = new Fixture();
        f.Window.MouseMove(f.Center(f.Buttons()[4])); await f.Animate();
        Assert.True(f.Scale(f.Buttons()[4]) > 1.1);
        f.Window.MouseMove(new Point(-100, -100)); await f.Animate();
        Assert.All(f.Buttons(), b => { Assert.Equal(1, f.Scale(b), 4); Assert.Equal(0, f.Offset(b, false), 3); });
        Assert.False(f.Window.WaveFramePending);
        await f.Animate(3);
        Assert.False(f.Window.WaveFramePending);
    }

    [AvaloniaFact]
    public async Task DisablingWaveRestoresTransformsAndOriginalCompactLayout()
    {
        using var f = new Fixture();
        f.Window.MouseMove(f.Center(f.Buttons()[4])); await f.Animate();
        Assert.True(f.Scale(f.Buttons()[4]) > 1.1);
        f.Dock.GetDock().AuroraOptions = f.Dock.GetDock().EffectiveAuroraOptions with { MagnificationEnabled = false }; f.Vm.UpdateDockUI(); f.Settle();
        Assert.All(f.Buttons(), b => { Assert.Equal(1, f.Scale(b), 4); Assert.Equal(0, f.Offset(b, false), 3); });
        Assert.False(f.Window.WaveFramePending);
        Assert.True(f.Window.ClientSize.Width>=f.Bar.Bounds.Width);
        Assert.True(f.Window.ClientSize.Height>=f.Bar.Bounds.Height+18);
    }

    [AvaloniaFact]
    public async Task MagnifiedTranslatedHitTargetLaunchesItsOwnApplication()
    {
        using var f = new Fixture();
        var button = f.Buttons()[4];
        f.Window.MouseMove(f.Center(button)); await f.Animate();
        Assert.True(f.Scale(button) > 1.1);
        // The point is obtained from the visual transform, not the original layout slot.
        var transformedCenter = f.Center(button);
        f.Window.MouseDown(transformedCenter, MouseButton.Left);
        f.Window.MouseUp(transformedCenter, MouseButton.Left);
        // Window lookup is asynchronous; wait for its observable launch result.
        for(int attempt=0;f.Launches.Labels.Count==0&&attempt<100;attempt++){await Task.Delay(10);f.Settle();}
        Assert.Equal(new[] { "App4" }, f.Launches.Labels);
        Assert.Equal("App4", f.Repository.Load().Items[4].Label);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DragSuspendsWavePreservesAnchorAndSavesOrderWithoutLaunch(bool vertical)
    {
        using var f = new Fixture(vertical);
        var buttons = f.Buttons();
        f.Window.MouseMove(f.Center(buttons[2])); await f.Animate();
        Assert.True(f.Scale(buttons[2]) > 1.1);
        var start = f.Center(buttons[2]);
        // Drag insertion uses stable layout slots once the wave is suspended.
        var target = f.StableCenter(buttons[7]); var position = f.Window.Position;
        f.Window.MouseDown(start, MouseButton.Left); f.Window.MouseMove(target);
        Assert.All(buttons, b => Assert.Equal(1, f.Scale(b), 4));
        Assert.False(f.Window.WaveFramePending);
        Assert.Equal(position, f.Window.Position);
        f.Window.MouseUp(target, MouseButton.Left); f.Settle();
        Assert.Empty(f.Launches.Labels);
        Assert.NotEqual("App2", f.Repository.Load().Items[2].Label);
        Assert.Equal(f.Vm.Items.Select(i => i.Item.Label), f.Repository.Load().Items.Select(i => i.Label));
        var moved = f.Buttons().Single(b => ((DockItemViewModel)b.DataContext!).Item.Label == "App2");
        f.Window.MouseMove(f.Center(moved)); await f.Animate();
        Assert.True(f.Scale(moved) > 1.1);
        var point = f.Center(moved);
        f.Window.MouseDown(point, MouseButton.Left); f.Window.MouseUp(point, MouseButton.Left);
        // Window lookup is asynchronous; wait for its observable launch result.
        for(int attempt=0;f.Launches.Labels.Count==0&&attempt<100;attempt++){await Task.Delay(10);f.Settle();}
        Assert.Equal(new[] { "App2" }, f.Launches.Labels);
    }

    [AvaloniaFact]
    public async Task ContextMenuOnWaveIconKeepsApplicationActionsAndDoesNotLaunchOrReorder()
    {
        using var f = new Fixture(); var labels = f.Repository.Load().Items.Select(i => i.Label).ToArray();
        var button = f.Buttons()[4]; f.Window.MouseMove(f.Center(button)); await f.Animate();
        ContextMenu? opened = null;
        using var subscription = MenuBase.OpenedEvent.AddClassHandler<ContextMenu>((menu, _) => opened = menu);
        var point = f.Center(button);
        f.Window.MouseDown(point, MouseButton.Right); f.Window.MouseUp(point, MouseButton.Right);
        for (int i = 0; opened == null && i < 50; i++) { await Task.Delay(10); f.Settle(); }
        Assert.NotNull(opened);
        Assert.Equal(PlacementMode.AnchorAndGravity,opened.Placement);
        Assert.Equal(Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.Top,opened.PlacementAnchor);
        Assert.Equal(Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.Top,opened.PlacementGravity);
        Assert.True(opened.VerticalOffset<0);
        Assert.False(ToolTip.GetIsOpen(button));
        Assert.Contains(opened.Items.OfType<MenuItem>(), item => Equals(item.Header, f.Services.LocalizationService.Text("dock.menu.unpin")));
        Assert.Empty(f.Launches.Labels); Assert.Equal(labels, f.Repository.Load().Items.Select(i => i.Label));
        Assert.All(f.Buttons().Where(b=>b.GetVisualDescendants().OfType<Image>().Any()),b=>{var t=b.GetVisualDescendants().OfType<Image>().Single().RenderTransform as TranslateTransform;Assert.Equal(0,t?.Y??0);Assert.Equal(0,t?.X??0);});
        opened.Close();
    }

    [AvaloniaFact]
    public void AllWaveSettingsPersistAndReloadWithoutChangingExistingUserSettings()
    {
        using var f = new Fixture();
        var before = f.Repository.Load();
        var vm = new SettingsViewModel(f.Services, f.Vm.UpdateDockUI);
        vm.Initialize();
        vm.AuroraMagnificationEnabled = false; vm.AuroraMagnificationEnabled = true;
        vm.AuroraMagnification = 165;
        var reopenedDock = new DockService(f.Repository);
        var wave = reopenedDock.GetDock().EffectiveAuroraOptions;
        Assert.True(wave.MagnificationEnabled); Assert.Equal(165, wave.MagnificationPercent);
        var after = f.Repository.Load();
        Assert.Equal(before.Items.Select(i => i.Label), after.Items.Select(i => i.Label));
        Assert.Equal(before.Language, after.Language); Assert.Equal(before.BottomFlush, after.BottomFlush);
        Assert.Equal(before.PositioningMode, after.PositioningMode); Assert.Equal(before.AutoHide?.Enabled, after.AutoHide?.Enabled);
        Assert.Equal("", vm.DockMaterialSaveError);
        var positioning = new DockPositioningService(reopenedDock, new ScreenProvider());
        var services = new AppServices(reopenedDock, new DockAppearanceService(reopenedDock), positioning,
            new DockItemActionService(f.Launches, f.Launches, f.Launches), new WindowPreviewService(new NoWindows()), new NoIcons(), new LocalizationService(reopenedDock));
        var reopenedSettings = new SettingsViewModel(services, () => { });
        reopenedSettings.Initialize();
        Assert.True(reopenedSettings.AuroraMagnificationEnabled); Assert.Equal(165, reopenedSettings.AuroraMagnification);
        reopenedSettings.Shutdown(); vm.Shutdown();
    }

    [AvaloniaFact]
    public async Task RuntimeAppsOccupyTheMiddleAreaWithASeparatorAndWithoutOverlap()
    {
        using var f = new Fixture();

        f.Vm.UpdateDockUI();
        f.Windows.Snapshot=new(){new RunningWindowInfo(new IntPtr(4242), "Running application", @"D:\test\running.exe")};
        f.Vm.ApplyRunningWindows(f.Windows.Snapshot);
        f.Settle();
        var separator = f.Window.FindControl<Image>("WaveSeparatorHorizontal")!;
        Assert.True(separator.IsVisible);
        var pinned = f.Buttons()[9];
        f.Window.MouseMove(f.StableCenter(pinned)); await f.Animate(40);
        var running = f.Window.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext is RunningAppViewModel);
        Assert.True(f.Scale(pinned) > 1.1);
        Assert.True(f.Scale(running) > 1.01);
        var controls = f.Window.GetVisualDescendants().OfType<Control>()
            .Where(c => c.IsVisible && (c is Button b && (b.Name == "LaunchpadButton" || b.DataContext is DockItemViewModel or RunningAppViewModel) || ReferenceEquals(c, separator)))
            .Select(c => new Rect(c.Bounds.Size).TransformToAABB(c.TransformToVisual(f.Window)!.Value))
            .OrderBy(rect => rect.Left).ToArray();
        for (int i = 1; i < controls.Length; i++)
            Assert.True(controls[i - 1].Right <= controls[i].Left + 0.1, $"Visual bounds overlap: {controls[i - 1]} and {controls[i]}.");
        Assert.Empty(f.Launches.Labels);
    }
    [AvaloniaFact]
    public async Task AutoHideResetsWaveAndRevealAllowsNewHoverAnimation()
    {
        using var f = new Fixture();
        var button = f.Buttons()[4];
        f.Window.MouseMove(f.Center(button));
        f.Dock.GetDock().AutoHide = new() { Enabled = true, HideDelay = 0, ShowDelay = 0, HideDuration = 0, ShowDuration = 0 };
        f.Vm.UpdateDockUI(); f.Settle();
        f.Window.MouseMove(f.StableCenter(button)); await f.Animate(40);
        Assert.True(f.Scale(button) > 1.1);
        f.Window.MouseMove(new Point(-100, -100)); await f.Animate(4);
        Assert.Equal(DockVisibilityState.Hidden, f.Window.VisibilityState);
        Assert.All(f.Buttons(), b => Assert.Equal(1, f.Scale(b), 4));
        Assert.False(f.Window.WaveFramePending);
        // The headless backend has no native edge sensor; use its existing edge state.
        typeof(MainWindow).GetField("_edgePointer", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(f.Window, true);
        typeof(MainWindow).GetMethod("RefreshAutoHide", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(f.Window, null);
        await f.Animate(4);
        Assert.Equal(DockVisibilityState.Visible, f.Window.VisibilityState);
        f.Window.MouseMove(f.StableCenter(button)); await f.Animate(40);
        Assert.True(f.Scale(button) > 1.1);
    }

    [AvaloniaFact]
    public void MagnificationPaddingKeepsVisibleBackgroundAtBottomCenter()
    {
        using var f = new Fixture();
        foreach (var enabled in new[]{true,false,true})
        {
            f.Dock.GetDock().AuroraOptions = f.Dock.GetDock().EffectiveAuroraOptions with { MagnificationEnabled = enabled };
            f.Vm.UpdateDockUI(); f.Settle();
            var origin = f.BackgroundScreenOrigin();
            var bounds = f.Window.Screens.Primary!.Bounds;
            var bar = f.Window.FindControl<Border>("DockBar")!;
            Assert.InRange(Math.Abs(origin.X + bar.Bounds.Width*f.Window.RenderScaling/2 - (bounds.X+bounds.Width/2d)),0,1.5);
            Assert.InRange(Math.Abs(origin.Y + bar.Bounds.Height*f.Window.RenderScaling - bounds.Bottom),0,1.5);
        }
    }
    [AvaloniaFact]
    public async Task VerticalIndicatorSwapKeepsStableIconGeometryAndHoverScale()
    {
        using var f = new Fixture(vertical: true);
        // This geometry test owns running status. The empty query fixture's
        // periodic snapshots must not clear those indicators during animation.
        f.Vm.Shutdown(); f.Settle();
        // Center vertically so monitor-edge fitting cannot legitimately reduce the requested peak.
        f.Dock.GetDock().VerticalAnchor = DockVerticalAnchor.MIDDLE;
        f.Vm.Items[0].IsRunning = true; f.Settle();
        var button = f.Buttons()[4];
        var originalCenter = f.StableCenter(button); var originalSize = f.Bar.Bounds.Size;
        f.Window.MouseMove(originalCenter); await f.Animate(40);
        {
        var cachedIcons = (System.Collections.IEnumerable)typeof(MainWindow).GetField("_waveIcons", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(f.Window)!;
        var cachedIcon = cachedIcons.Cast<object>().Single(icon => ReferenceEquals(icon.GetType().GetField("Control")!.GetValue(icon), button));
        var cachedBounds = (Rect)cachedIcon.GetType().GetField("Bounds")!.GetValue(cachedIcon)!;
        Assert.Equal(f.StableCenter(button).X, cachedBounds.Center.X, 4);
        Assert.Equal(f.StableCenter(button).Y, cachedBounds.Center.Y, 4);
        Assert.InRange(f.Scale(button), 1.79, 1.8001);
        }
        f.Window.MouseMove(new Point(-100, -100)); await f.Animate(40);
        f.Vm.Items[0].IsRunning = false; f.Vm.Items[9].IsRunning = true; f.Settle();
        Assert.Equal(originalSize, f.Bar.Bounds.Size);
        var changedCenter = f.StableCenter(button);
        Assert.Equal(originalCenter.Y, changedCenter.Y);
        f.Window.MouseMove(changedCenter); await f.Animate(40);
        {
        var cachedIcons = (System.Collections.IEnumerable)typeof(MainWindow).GetField("_waveIcons", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(f.Window)!;
        var cachedIcon = cachedIcons.Cast<object>().Single(icon => ReferenceEquals(icon.GetType().GetField("Control")!.GetValue(icon), button));
        var cachedBounds = (Rect)cachedIcon.GetType().GetField("Bounds")!.GetValue(cachedIcon)!;
        Assert.Equal(f.StableCenter(button).X, cachedBounds.Center.X, 4);
        Assert.Equal(f.StableCenter(button).Y, cachedBounds.Center.Y, 4);
        Assert.InRange(f.Scale(button), 1.79, 1.8001);
        }
        Assert.Empty(f.Launches.Labels);
    }
    [AvaloniaFact]
    public async Task LongDockFitsAllIconsAndPreservesWaveWithoutScrolling()
    {
        using var f = new Fixture();
        for (int i = 10; i < 60; i++)
            f.Dock.AddItem(new DockProgramItemModel($"App{i}", $@"D:\test\{i}.exe"));
        f.Vm.UpdateDockUI(); f.Settle();
        var viewport = f.Window.FindControl<ScrollViewer>("DockViewport")!;
        Assert.True(viewport.Extent.Width <= viewport.Viewport.Width + 0.1);
        Assert.True(f.Vm.DisplayScale < 1);
        foreach (var hovered in new[] { f.Buttons()[0], f.Buttons()[30], f.Buttons()[^1] })
        {
            f.Window.MouseMove(f.StableCenter(hovered)); await f.Animate(40);
            Assert.True(f.Scale(hovered) > 1.05);
            foreach (var button in f.Buttons())
            {
                var image = button.GetVisualDescendants().OfType<Image>().First();
                var bounds = new Rect(image.Bounds.Size).TransformToAABB(image.TransformToVisual(f.Window)!.Value);
                var surface=f.Window.FindControl<Border>("DockSurface")!;
                Assert.True(bounds.Left>=surface.Bounds.Left-.1&&bounds.Right<=surface.Bounds.Right+.1);
                Assert.True(surface.Bounds.Left>=-.1 && surface.Bounds.Right<=f.Window.ClientSize.Width+.1);
            }
            Assert.Equal(default, viewport.Offset);
        }
        Assert.Empty(f.Launches.Labels);
        Assert.Equal(60, f.Repository.Load().Items.Count);
    }

    [AvaloniaTheory]
    [InlineData(false)] [InlineData(true)]
    public void RunningApplicationsShareTheFitAndRecoverWithoutSavingReducedSizes(bool vertical)
    {
        using var f = new Fixture(vertical); f.StopIndicatorPolling();

        f.Vm.ApplyRunningWindows(Enumerable.Range(0, 80).Select(i =>
            new RunningWindowInfo(new IntPtr(5000 + i), $"Running{i}", $@"D:\test\running{i}.exe",IsMinimized:true)).ToList());
        f.Settle();
        Assert.Equal(80, f.Vm.RunningApps.Count); Assert.Equal(80, f.Vm.MinimizedWindows.Count);
        Assert.True(f.Vm.DisplayScale < 1);
        Assert.All(f.Vm.RunningApps, item => Assert.Equal(f.Vm.DisplayIconSize, item.IconSize));
        var viewport = f.Window.FindControl<ScrollViewer>("DockViewport")!;
        Assert.True(viewport.Extent.Width <= viewport.Viewport.Width + 0.1);
        Assert.True(viewport.Extent.Height <= viewport.Viewport.Height + 0.1);
        f.Vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>()); f.Settle();
        Assert.Equal(1, f.Vm.DisplayScale);
        Assert.Equal(32, f.Vm.IconsSize);
        Assert.Equal(32, f.Repository.Load().IconsSize);
    }
    [AvaloniaFact]
    public void DockHoverShowsOnlyNameAboveEveryIconWithoutBackgroundOrClipping()
    {
        using var f = new Fixture();

        f.Vm.UpdateDockUI();
        f.Windows.Snapshot=new(){new RunningWindowInfo(new IntPtr(4242), "Running application", @"D:\test\running.exe")};
        f.Vm.ApplyRunningWindows(f.Windows.Snapshot);
        f.Settle(); f.Vm.Shutdown();
        var running = f.Window.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext is RunningAppViewModel);
        var buttons = f.Buttons().Append(running).Prepend(f.Window.FindControl<Button>("LaunchpadButton")!).ToArray();
        foreach (var button in buttons)
        {
            f.Window.MouseMove(f.StableCenter(button)); f.Settle();
            var label=button.DataContext switch{DockItemViewModel pinned=>pinned.Label,RunningAppViewModel app=>app.Label,_=>"启动台"};
            Assert.Equal(label,ToolTip.GetTip(button));
            Assert.Equal(PlacementMode.Top,ToolTip.GetPlacement(button));
            Assert.True(ToolTip.GetVerticalOffset(button)<0);
            var presenter = button.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First();
            Assert.True(presenter.Background is null || presenter.Background is ISolidColorBrush brush && brush.Color.A == 0,
                "Hover must not paint a button rectangle: " + button.Name);
            foreach (var ancestor in button.GetVisualAncestors().OfType<Control>().Where(c => c != f.Window))
                Assert.False(ancestor.ClipToBounds, "Wave expansion is clipped by " + ancestor.GetType().Name);
        }
    }
    [AvaloniaFact]
    public void LaunchpadKeepsAccessibleNameAndPathWithoutAnExtraHoverBubble()
    {
        using var f = new Fixture(); f.Vm.Shutdown();
        f.Dock.GetDock().Launchpad = new LaunchpadModel { Migrated = true,
            Entries = new() { new DockFolderItemModel("Example", @"D:\test\example.lnk") { EntryId = "example-id" } } };
        var launchpad = new LaunchpadWindow(f.Services);
        try
        {
            launchpad.Show(); f.Settle(); launchpad.Refresh(); f.Settle();
            var entry = launchpad.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext is DockItemViewModel);
            Assert.Equal("Example" + Environment.NewLine + @"D:\test\example.lnk", Avalonia.Automation.AutomationProperties.GetHelpText(entry));
            Assert.Null(ToolTip.GetTip(entry));
        }
        finally { launchpad.Close(); }
    }
    [AvaloniaTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task ClickingBouncesOnlyItsImageWithoutChangingDockOrNeighborLayout(bool vertical)
    {
        using var f=new Fixture(vertical,waveEnabled:false);

        var buttons=f.Buttons();var clicked=buttons[4];
        var image=clicked.GetVisualDescendants().OfType<Image>().Single();
        var position=f.Window.Position;var windowSize=f.Window.ClientSize;var barSize=f.Bar.Bounds.Size;
        var point=f.Center(clicked);f.Window.MouseDown(point,MouseButton.Left);f.Window.MouseUp(point,MouseButton.Left);
        await f.Animate(6);
        var jump=Assert.IsType<TranslateTransform>(image.RenderTransform);
        Assert.True(vertical?jump.X>0.5:jump.Y < -0.5);
        Assert.All(buttons.Where(b=>b!=clicked),b=>{
            var other=b.GetVisualDescendants().OfType<Image>().Single().RenderTransform as TranslateTransform;
            Assert.Equal(0,other?.X??0);Assert.Equal(0,other?.Y??0);
        });
        Assert.Equal(position,f.Window.Position);Assert.Equal(windowSize,f.Window.ClientSize);Assert.Equal(barSize,f.Bar.Bounds.Size);
        Assert.Equal(new[]{"App4"},f.Launches.Labels);
        await f.Animate(40);
        Assert.Equal(0,jump.X);Assert.Equal(0,jump.Y);
        Assert.Equal(position,f.Window.Position);Assert.Equal(windowSize,f.Window.ClientSize);
    }
    [AvaloniaTheory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task AuroraBouncePaintsTheEntireIconBeyondTheGlassEdge(bool vertical, bool far)
    {
        using var f = new Fixture(vertical, waveEnabled:false);
        f.StopIndicatorPolling();
        var dock = f.Dock.GetDock();
        dock.AuroraOptions = new() { IconSize = 33, Gap = 10, MagnificationEnabled = false };
        dock.BottomFlush = !vertical && far;
        dock.HorizontalAnchor = vertical ? (far ? DockHorizontalAnchor.RIGHT : DockHorizontalAnchor.LEFT) : DockHorizontalAnchor.MIDDLE;
        dock.VerticalAnchor = vertical ? DockVerticalAnchor.MIDDLE : far ? DockVerticalAnchor.DOWN : DockVerticalAnchor.TOP;
        f.Vm.UpdateDockUI();
        f.Settle();
        var button = f.Buttons()[4];
        var image = button.GetVisualDescendants().OfType<Image>().Single();
        image.Source = new DrawingImage
        {
            Drawing = new GeometryDrawing { Brush = Brushes.Magenta, Geometry = new RectangleGeometry(new Rect(0,0,33,33)) }
        };
        f.Settle();
        var surface = f.Window.FindControl<Border>("DockSurface")!;
        var resting = surface.Bounds;
        var point = f.Center(button);
        f.Window.MouseDown(point, MouseButton.Left);
        f.Window.MouseUp(point, MouseButton.Left);
        await f.Animate(22);
        var bounds = new Rect(image.Bounds.Size).TransformToAABB(image.TransformToVisual(f.Window)!.Value);
        var sample = vertical
            ? new Point(far ? bounds.Left + 2 : bounds.Right - 2, bounds.Center.Y)
            : new Point(bounds.Center.X, far ? bounds.Top + 2 : bounds.Bottom - 2);
        Assert.Equal(resting, surface.Bounds);
        Assert.False(resting.Contains(sample), $"Icon {bounds} should clear glass {resting}");
        // A transformed rectangle can be correct while the template clips the pixels.
        using var frame = f.Window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        using var bytes = new MemoryStream();
        frame.Save(bytes);
        using var pixels = SkiaSharp.SKBitmap.Decode(bytes.ToArray());
        var color = pixels.GetPixel((int)(sample.X*f.Window.RenderScaling),(int)(sample.Y*f.Window.RenderScaling));
        var clips = image.GetVisualAncestors().OfType<Control>().Where(c => c.ClipToBounds).Select(c => c.GetType().Name);
        Assert.True(color.Red>240 && color.Blue>240 && color.Green<15 && color.Alpha>240,
            $"At {sample} expected magenta, got {color}. Clipping ancestors: {string.Join(", ", clips)}");
        await f.Animate(24);
        Assert.Equal(resting, surface.Bounds);
        Assert.Equal(point, image.TranslatePoint(new Point(image.Bounds.Width/2,image.Bounds.Height/2),f.Window)!.Value);
    }

    [AvaloniaFact]
    public void GenieRestoreKeepsItsStartRectangleWhenTheThumbnailSlotIsRemoved()
    {
        using var f=new Fixture(waveEnabled:false);

        f.Windows.Snapshot=new(){new((IntPtr)4242,"Minimized application",@"D:\test\running.exe",IsMinimized:true)};
        f.Vm.ApplyRunningWindows(f.Windows.Snapshot);f.Settle();
        var button=f.Window.GetVisualDescendants().OfType<Button>().Single(b=>b.DataContext is MinimizedWindowViewModel);
        var thumbnail=button.GetVisualDescendants().OfType<Border>().Single(b=>b.Name=="WindowThumbnail");
        var origin=thumbnail.PointToScreen(default);
        var prepare=typeof(MainWindow).GetMethod("PrepareWindowGenieLayout",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!;
        var target=Assert.IsType<WindowZoomRect>(prepare.Invoke(f.Window,new object?[]{button,(IntPtr)4242,false}));
        f.Settle();
        Assert.Empty(f.Vm.MinimizedWindows);
        Assert.Null(button.GetVisualRoot());
        Assert.Equal(origin.X,target.X);Assert.Equal(origin.Y,target.Y);
        Assert.True(target.Width>0&&target.Height>0);
    }
    [AvaloniaFact]
    public async Task DragDoesNotBounceOrLaunchIcons()
    {
        using var f=new Fixture(waveEnabled:false);var buttons=f.Buttons();
        var point=f.Center(buttons[2]);f.Window.MouseDown(point,MouseButton.Left);f.Window.MouseMove(f.StableCenter(buttons[6]));f.Window.MouseUp(f.StableCenter(buttons[6]),MouseButton.Left);
        await f.Animate(8);
        Assert.Empty(f.Launches.Labels);
        Assert.All(f.Buttons().Where(b=>b.GetVisualDescendants().OfType<Image>().Any()),b=>{var t=b.GetVisualDescendants().OfType<Image>().Single().RenderTransform as TranslateTransform;Assert.Equal(0,t?.Y??0);Assert.Equal(0,t?.X??0);});
    }
    [AvaloniaFact]
    public async Task ClickBounceComposesWithHoverAndStopsWhenReducedMotionIsEnabled()
    {
        using var f=new Fixture();var button=f.Buttons()[4];
        f.Window.MouseMove(f.Center(button));await f.Animate(30);
        double scale=f.Scale(button);var transform=button.RenderTransform;
        var point=f.Center(button);f.Window.MouseDown(point,MouseButton.Left);f.Window.MouseUp(point,MouseButton.Left);await f.Animate(6);
        var image=button.GetVisualDescendants().OfType<Image>().Single();var jump=Assert.IsType<TranslateTransform>(image.RenderTransform);
        Assert.True(jump.Y < -0.5);Assert.Same(transform,button.RenderTransform);Assert.InRange(f.Scale(button),scale-0.01,scale+0.01);
        typeof(MainWindow).GetField("_systemReduceMotion",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.SetValue(f.Window,true);
        await f.Animate(2);Assert.Equal(0,jump.Y);
        point=f.Center(button);f.Window.MouseDown(point,MouseButton.Left);f.Window.MouseUp(point,MouseButton.Left);await f.Animate(3);Assert.Equal(0,jump.Y);
    }
    [AvaloniaTheory]
    [InlineData(false,false)] [InlineData(false,true)] [InlineData(true,false)] [InlineData(true,true)]
    public async Task BounceMovesInwardAndFitsWindowAtEveryDockEdge(bool vertical,bool farEdge)
    {
        using var f=new Fixture(vertical,waveEnabled:false);
        var model=f.Dock.GetDock();model.BottomFlush=!vertical&&farEdge;
        model.VerticalAnchor=farEdge?DockVerticalAnchor.DOWN:DockVerticalAnchor.TOP;
        model.HorizontalAnchor=vertical?(farEdge?DockHorizontalAnchor.RIGHT:DockHorizontalAnchor.LEFT):DockHorizontalAnchor.MIDDLE;
        f.Vm.UpdateDockUI();f.Settle();var button=f.Buttons()[4];var image=button.GetVisualDescendants().OfType<Image>().Single();
        var point=f.Center(button);f.Window.MouseDown(point,MouseButton.Left);f.Window.MouseUp(point,MouseButton.Left);await f.Animate(9);
        var jump=Assert.IsType<TranslateTransform>(image.RenderTransform);double offset=vertical?jump.X:jump.Y;
        Assert.True(farEdge?offset < -0.5:offset > 0.5);
        var bounds=new Rect(image.Bounds.Size).TransformToAABB(image.TransformToVisual(f.Window)!.Value);
        Assert.True(bounds.Left>=-0.1&&bounds.Top>=-0.1&&bounds.Right<=f.Window.ClientSize.Width+0.1&&bounds.Bottom<=f.Window.ClientSize.Height+0.1);
    }
    [AvaloniaFact]
    public async Task RunningIconAlsoBouncesAndRapidClicksDoNotAccumulateOrKeepFramesAlive()
    {
        using var f=new Fixture(waveEnabled:false);f.Vm.UpdateDockUI();
        f.Windows.Snapshot=new(){new((IntPtr)4242,"Running application",@"D:\test\running.exe")};f.Vm.ApplyRunningWindows(f.Windows.Snapshot);f.Settle();
        var button=f.Window.GetVisualDescendants().OfType<Button>().Single(b=>b.DataContext is RunningAppViewModel);
        var image=button.GetVisualDescendants().OfType<Image>().Single();var position=f.Window.Position;
        for(int i=0;i<3;i++)
        {
            var point=f.Center(button);f.Window.MouseDown(point,MouseButton.Left);f.Window.MouseUp(point,MouseButton.Left);await f.Animate(5);
            var jump=Assert.IsType<TranslateTransform>(image.RenderTransform);Assert.InRange(jump.Y,-14,-0.1);
        }
        await f.Animate(40);var final=Assert.IsType<TranslateTransform>(image.RenderTransform);Assert.Equal(0,final.Y);
        Assert.False((bool)typeof(MainWindow).GetField("_clickBounceFramePending",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(f.Window)!);
        Assert.Equal(3,f.Launches.Labels.Count);Assert.Equal(position,f.Window.Position);
    }
    [AvaloniaTheory][InlineData(false)][InlineData(true)]
    public async Task MaximumHoverScaleAndClickHopRemainInsideTheRenderSurface(bool vertical)
    {
        using var f=new Fixture(vertical);
        f.Dock.GetDock().VerticalAnchor=DockVerticalAnchor.MIDDLE;f.Vm.UpdateDockUI();
        f.Windows.Snapshot=new(){new((IntPtr)400,"Pinned app",@"D:\test\4.exe")};f.Vm.ApplyRunningWindows(f.Windows.Snapshot);f.Settle();
        var button=f.Buttons()[4];var image=button.GetVisualDescendants().OfType<Image>().Single();
        f.Window.MouseMove(f.Center(button));await f.Animate(40);
        var point=f.Center(button);f.Window.MouseDown(point,MouseButton.Left);f.Window.MouseUp(point,MouseButton.Left);await f.Animate(9);
        Assert.InRange(f.Scale(button),1.79,1.8001);
        var bounds=new Rect(image.Bounds.Size).TransformToAABB(image.TransformToVisual(f.Window)!.Value);
        Assert.InRange(bounds.Top,0,f.Window.ClientSize.Height);Assert.InRange(bounds.Left,0,f.Window.ClientSize.Width);
        Assert.True(bounds.Right<=f.Window.ClientSize.Width+0.1&&bounds.Bottom<=f.Window.ClientSize.Height+0.1);
    }
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClickingThenMovingWithinTheSameIconKeepsTheHoverWave(bool vertical)
    {
        using var f = new Fixture(vertical);
        f.StopIndicatorPolling();
        var buttons = f.Buttons();
        var clicked = buttons[4];
        f.Window.MouseMove(f.StableCenter(clicked)); await f.Animate(40);
        var scales = buttons.Select(f.Scale).ToArray();
        Assert.True(scales[4] > 1.1);
        Assert.True(scales[3] > 1.01 && scales[5] > 1.01);
        var position = f.Window.Position; var windowSize = f.Window.ClientSize;
        var point = f.Center(clicked);
        f.Window.MouseDown(point, MouseButton.Left);
        f.Window.MouseUp(point, MouseButton.Left);
        // Tiny natural mouse movement after release is still a hover, not a new wave entrance.
        f.Window.MouseMove(point + (vertical ? new Vector(0, 1) : new Vector(1, 0)));
        for (int i = 3; i <= 5; i++)
            Assert.True(f.Scale(buttons[i]) >= scales[i] - 0.03, "A completed click must not collapse the existing hover wave.");
        await f.Animate(6);
        var jump = Assert.IsType<TranslateTransform>(clicked.GetVisualDescendants().OfType<Image>().Single().RenderTransform);
        Assert.True(Math.Abs(vertical ? jump.X : jump.Y) > 0.5);
        // Window lookup is asynchronous; wait for its observable launch result.
        for(int attempt=0;f.Launches.Labels.Count==0&&attempt<100;attempt++){await Task.Delay(10);f.Settle();}
        Assert.Equal(new[] { "App4" }, f.Launches.Labels);
        Assert.Equal(position, f.Window.Position); Assert.Equal(windowSize, f.Window.ClientSize);
        f.Window.MouseMove(new Point(-100, -100)); await f.Animate(40);
        Assert.All(buttons, b => Assert.Equal(1, f.Scale(b), 4));
        Assert.False(f.Window.WaveFramePending);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnchangedDockRefreshKeepsTheHoveredIconAndNeighborsMagnified(bool vertical)
    {
        using var f = new Fixture(vertical);
        f.StopIndicatorPolling();
        var buttons = f.Buttons();
        f.Window.MouseMove(f.StableCenter(buttons[4])); await f.Animate(40);
        var scales = buttons.Select(f.Scale).ToArray();
        Assert.True(scales[4] > 1.1);
        var position = f.Window.Position; var size = f.Window.ClientSize;
        f.Vm.UpdateDockUI(); f.Settle();
        for (int i = 3; i <= 5; i++)
            Assert.True(f.Scale(buttons[i]) >= scales[i] - 0.03, "Refreshing unchanged settings must preserve an active hover wave.");
        Assert.Equal(position, f.Window.Position); Assert.Equal(size, f.Window.ClientSize);
        Assert.Empty(f.Launches.Labels);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunningIndicatorRefreshDoesNotCollapseTheHoverWave(bool vertical)
    {
        using var f = new Fixture(vertical);
        f.StopIndicatorPolling();
        var buttons = f.Buttons();
        f.Window.MouseMove(f.StableCenter(buttons[4])); await f.Animate(40);
        var scales = buttons.Select(f.Scale).ToArray();
        Assert.True(scales[4] > 1.1);
        var position = f.Window.Position; var size = f.Window.ClientSize;
        f.Vm.Items[4].IsRunning = true; f.Settle();
        for (int i = 3; i <= 5; i++)
            Assert.True(f.Scale(buttons[i]) >= scales[i] - 0.03, "Adding a running indicator must update geometry without collapsing the hover wave.");
        Assert.Equal(position, f.Window.Position); Assert.Equal(size, f.Window.ClientSize);
        Assert.Empty(f.Launches.Labels);
    }
    private sealed class BounceTestWindow:MainWindow
    {
        public double BounceTime;
        protected override double ClickBounceNow=>BounceTime;
    }
    private sealed class Fixture : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "cedro-wave-tests-" + Guid.NewGuid().ToString("N"));
        public JsonDockRepository Repository { get; }
        public DockService Dock { get; }
        public AppServices Services { get; }
        public MainWindowViewModel Vm { get; }
        public MainWindow Window { get; }
        public Border Bar => Window.FindControl<Border>("DockBar")!;
        public LaunchRecorder Launches { get; } = new();
        public NoWindows Windows {get;}=new();
        public Fixture(bool vertical = false, bool waveEnabled = true)
        {
            Repository = new JsonDockRepository(Path.Combine(_directory, "config.json"));
            Repository.Save(new DockModel
            {
                IconsSize = 32, SpacingBetweenIcons = 5,
                BottomFlush = !vertical, VerticalAnchor = DockVerticalAnchor.DOWN, HorizontalAnchor = DockHorizontalAnchor.MIDDLE,
                AuroraOptions = new() { MagnificationEnabled = waveEnabled, MagnificationPercent = 180, IconSize = 32, Gap = 5 },
                Items = Enumerable.Range(0, 10).Select(i => (DockItem)new DockProgramItemModel($"App{i}", $@"D:\test\{i}.exe")).ToList()
            });
            Dock = new DockService(Repository);
            Dock.GetDock().VerticalDock = vertical;
            Services = new AppServices(Dock, new DockAppearanceService(Dock), new DockPositioningService(Dock, new ScreenProvider()),
                new DockItemActionService(Launches, Launches, Launches), new WindowPreviewService(Windows), new NoIcons(), new LocalizationService(Dock));
            Vm = new MainWindowViewModel(Services);
            Window = new BounceTestWindow { DataContext = Vm }; Window.SetAppServices(Services);
            typeof(MainWindow).GetField("_ordinaryForeground", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(Window, true);
            Window.Show(); Vm.UpdateDockUI(); Settle();
        }
        public void StopIndicatorPolling()
        {
            // Keep commands alive while this fixture owns the running-indicator state.
            var cancellation = (CancellationTokenSource?)typeof(MainWindowViewModel)
                .GetField("_indicatorCts", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .GetValue(Vm);
            cancellation?.Cancel();
            Settle();
        }
        public Button[] Buttons() => Window.GetVisualDescendants().OfType<Button>().Where(b => b.DataContext is DockItemViewModel).ToArray();
        public Point Center(Button button) => button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), Window)!.Value;
        public Point StableCenter(Button button) => button.GetVisualParent()!.TranslatePoint(button.Bounds.Center, Window)!.Value;
        public Point BackgroundScreenOrigin()
        {
            var p = Bar.TranslatePoint(default, Window)!.Value;
            return new Point(Window.Position.X + p.X * Window.RenderScaling, Window.Position.Y + p.Y * Window.RenderScaling);
        }
        public double Scale(Button button) => (button.RenderTransform as TransformGroup)?.Children.OfType<ScaleTransform>().Single().ScaleX ?? 1;
        public double Offset(Button button, bool vertical)
        {
            var transform = (button.RenderTransform as TransformGroup)?.Children.OfType<TranslateTransform>().Single();
            return vertical ? transform?.Y ?? 0 : transform?.X ?? 0;
        }
        public void Settle() { Dispatcher.UIThread.RunJobs(); Window.UpdateLayout(); Dispatcher.UIThread.RunJobs(); Window.UpdateLayout(); }
        public async Task Animate(int frames = 30)
        {
            // Production smoothing uses elapsed time; a synthetic render tick alone advances no real time.
            for (int i = 0; i < frames; i++) { await Task.Delay(16); ((BounceTestWindow)Window).BounceTime+=0.016; AvaloniaHeadlessPlatform.ForceRenderTimerTick(1); Settle(); }
        }
        public void Dispose() { Window.Close(); Vm.Shutdown(); Directory.Delete(_directory, true); }
    }
    private sealed class ScreenProvider : IScreenBoundsProvider
    { public ScreenBounds GetPrimaryScreenBounds() => new(0, 0, 1920, 1080); }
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
        public List<RunningWindowInfo> Snapshot {get;set;}=new();
        public List<RunningWindowInfo> FindTaskbarWindows() => Snapshot.ToList();
        public void Activate(WindowInfo info) { }
        public void Close(WindowInfo info) { }
    }
    private sealed class LaunchRecorder : IProgramLauncher, IFolderLauncher, IWindowsModuleLauncher
    {
        public List<string> Labels { get; } = new();
        public bool Launch(string path, string label) { Labels.Add(label); return true; }
        void IFolderLauncher.Launch(string path, string label) => Labels.Add(label);
        void IWindowsModuleLauncher.Launch(string module, string label) => Labels.Add(label);
    }
}
