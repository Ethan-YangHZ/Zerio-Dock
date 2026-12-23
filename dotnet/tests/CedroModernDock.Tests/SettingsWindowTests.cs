using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Headless.XUnit;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Adapters;
using CedroModernDock.Infrastructure.Windows.Persistence;
using CedroModernDock.ViewModels;
using CedroModernDock.Views;

[assembly: AvaloniaTestApplication(typeof(CedroModernDock.Tests.SettingsTestApp))]
namespace CedroModernDock.Tests;

public sealed class SettingsTestApp : Application
{
    public override void Initialize()
    {
        Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<SettingsTestApp>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing=false });
}

public class SettingsWindowTests
{
    [AvaloniaFact]
    public void AboutUsesZerioRepositoryAndOpensEmptyAcknowledgements()
    {
        using var fixture = new Fixture();
        var window = fixture.Open();
        var tabs = window.FindControl<TabControl>("SettingsPages")!;
        tabs.SelectedIndex = 3;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var vm = (SettingsViewModel)window.DataContext!;
        Assert.Empty(vm.SettingsSectionSubtitle);
        Assert.Equal("https://github.com/Ethan-YangHZ/Zerio-Dock", SettingsViewModel.RepositoryUri.AbsoluteUri);
        var texts = window.GetVisualDescendants().OfType<TextBlock>().Select(x => x.Text).ToArray();
        Assert.Contains("github.com/Ethan-YangHZ/Zerio-Dock ↗", texts);
        Assert.Contains(vm.ProjectVersion, texts);
        Assert.DoesNotContain(texts, text => text?.Contains("原作者") == true);
        AcknowledgementsWindow.Open(window, fixture.LastServices!.LocalizationService);
        Dispatcher.UIThread.RunJobs();
        var dialog = Assert.Single(window.OwnedWindows.OfType<AcknowledgementsWindow>());
        Assert.Equal("致谢", dialog.Title);
        Assert.Empty(Assert.IsType<Grid>(dialog.Content).Children);
        dialog.Close();
        tabs.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.NotEmpty(vm.SettingsSectionSubtitle);
    }

    [AvaloniaFact]
    public void FixedDockTransparencyDoesNotChangeLaunchpad()
    {
        using var f=new Fixture();var w=f.Open();
        Assert.Equal(80,f.Repository.Load().EffectiveAuroraOptions.Transparency);
        var launcher=new LaunchpadWindow(f.LastServices!);
        try
        {
            launcher.ApplyTheme();
            var surface=launcher.FindControl<Border>("LaunchpadSurface")!;
            var brush=Assert.IsType<Avalonia.Media.LinearGradientBrush>(surface.Background);
            Assert.Equal(new byte[]{185,183},brush.GradientStops.Select(stop=>stop.Color.A));
            Assert.Equal(1,launcher.FindControl<TextBox>("SearchBox")!.Opacity);
        }finally{launcher.Close();}
        w.Close();var again=f.Open();Assert.Null(again.FindControl<Slider>("AuroraTransparencySlider"));
        var unchanged=new LaunchpadWindow(f.LastServices!);
        try
        {
            unchanged.ApplyTheme();
            var fixedBrush=Assert.IsType<Avalonia.Media.LinearGradientBrush>(unchanged.FindControl<Border>("LaunchpadSurface")!.Background);
            Assert.Equal(new byte[]{185,183},fixedBrush.GradientStops.Select(stop=>stop.Color.A));
        }finally{unchanged.Close();}
        again.Close();
    }

    [AvaloniaFact]
    public void OnlyGenieIsAvailableAndLockedControlsAreAbsent()
    {
        using var f = new Fixture();
        var w = f.Open();
        w.FindControl<TabControl>("SettingsPages")!.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        foreach (var name in new[] { "GenieAnimationToggle", "WindowAnimationModePicker", "AuroraTransparencySlider",
                 "AuroraRadiusSlider", "AuroraLensSlider", "AuroraReflowSlider" })
            Assert.Null(w.FindControl<Control>(name));
        var details = w.FindControl<StackPanel>("ThemeSettings")!;
        Assert.Single(details.GetVisualDescendants().OfType<NumericUpDown>());
        Assert.NotNull(w.FindControl<ToggleSwitch>("MinimizeIntoAppIconToggle"));
        w.Close();
    }
    [AvaloniaFact]
    public void SettingsMinimizesToTaskbarAndReopensInItsPreviousState()
    {
        using var fixture=new Fixture();var initial=fixture.Open();initial.Close();var owner=new Window();owner.Show();
        try
        {
            SettingsWindow.Open(fixture.LastServices!,owner,()=>{});
            var settings=(SettingsWindow)typeof(SettingsWindow).GetField("_instance",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!.GetValue(null)!;
            try
            {
                Assert.True(settings.ShowInTaskbar);
                settings.WindowState = WindowState.Minimized;
                Assert.Equal(WindowState.Minimized, settings.WindowState);
                SettingsWindow.Open(fixture.LastServices!, owner, () => {});
                Assert.Equal(WindowState.Normal, settings.WindowState);
                settings.WindowState = WindowState.Maximized;
                settings.WindowState = WindowState.Minimized;
                Assert.Equal(WindowState.Minimized, settings.WindowState);
                SettingsWindow.Open(fixture.LastServices!, owner, () => {});
                Assert.Equal(WindowState.Maximized, settings.WindowState);
                Assert.Same(settings,typeof(SettingsWindow).GetField("_instance",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!.GetValue(null));
            }
            finally{settings.Close();}
        }
        finally{owner.Close();}
    }
    [AvaloniaFact]
    public void LaunchpadShortcutRecordingPersistsIndependentlyAndCancelsSafely()
    {
        using var fixture=new Fixture();var window=fixture.Open();var vm=(SettingsViewModel)window.DataContext!;
        Assert.NotNull(window.FindControl<Button>("RecordLaunchpadShortcutButton"));Assert.Equal("Alt+C",vm.LaunchpadShortcutDisplay);
        vm.BeginLaunchpadShortcutRecording();Assert.True(fixture.LastServices!.RevealControl.IsRecording);Assert.True(fixture.LastServices.LaunchpadControl.IsRecording);
        window.RaiseEvent(new KeyEventArgs{RoutedEvent=InputElement.KeyDownEvent,Key=Key.L,KeyModifiers=KeyModifiers.Control|KeyModifiers.Alt});
        Assert.False(vm.IsRecordingShortcut);Assert.False(fixture.LastServices.LaunchpadControl.IsRecording);
        Assert.Equal("Ctrl+Alt+L",fixture.Repository.Load().LaunchpadShortcut);Assert.Equal("Ctrl+Alt+D",fixture.Repository.Load().RevealShortcut);
        vm.BeginLaunchpadShortcutRecording();window.RaiseEvent(new KeyEventArgs{RoutedEvent=InputElement.KeyDownEvent,Key=Key.Escape});
        Assert.Equal("Ctrl+Alt+L",vm.LaunchpadShortcutDisplay);window.Close();
        var reopened=fixture.Open();var next=(SettingsViewModel)reopened.DataContext!;Assert.Equal("Ctrl+Alt+L",next.LaunchpadShortcutDisplay);
        next.ClearLaunchpadShortcut();Assert.Equal("",fixture.Repository.Load().LaunchpadShortcut);reopened.Close();
    }
    [AvaloniaFact]
    public void ShortcutRecordingPersistsAndTracksLiveLockWithoutChangingAppearance()
    {
        using var fixture=new Fixture();var window=fixture.Open();var vm=(SettingsViewModel)window.DataContext!;
        var tabs=window.FindControl<TabControl>("SettingsPages")!;tabs.SelectedIndex=2;
        Assert.Equal("快捷键",Avalonia.Automation.AutomationProperties.GetName((TabItem)tabs.Items[2]!));
        Assert.NotNull(window.FindControl<Slider>("AuroraIconSizeSlider"));
        vm.BeginShortcutRecording();
        window.RaiseEvent(new KeyEventArgs{RoutedEvent=InputElement.KeyDownEvent,Key=Key.F8,KeyModifiers=KeyModifiers.Control|KeyModifiers.Alt});
        Assert.False(vm.IsRecordingShortcut);Assert.Equal("Ctrl+Alt+F8",fixture.Repository.Load().RevealShortcut);
        fixture.LastServices!.RevealControl.SetBlocked(true);Assert.Contains("禁止唤出",vm.ShortcutStatus);
        Assert.Equal("Ctrl+Alt+F8",vm.ShortcutDisplay);window.Close();
        var reopened=fixture.Open();Assert.Equal("Ctrl+Alt+F8",((SettingsViewModel)reopened.DataContext!).ShortcutDisplay);
        Assert.Equal(24,fixture.Repository.Load().IconsSize);reopened.Close();
    }
    [AvaloniaFact]
    public void CancelRecordingDoesNotSaveAndClearRestoresReveal()
    {
        using var fixture=new Fixture();var window=fixture.Open();var vm=(SettingsViewModel)window.DataContext!;
        vm.BeginShortcutRecording();window.RaiseEvent(new KeyEventArgs{RoutedEvent=InputElement.KeyDownEvent,Key=Key.Escape});
        Assert.False(vm.IsRecordingShortcut);Assert.Equal("Ctrl+Alt+D",fixture.Repository.Load().RevealShortcut);
        fixture.LastServices!.RevealControl.SetBlocked(true);vm.ClearRevealShortcut();
        Assert.False(fixture.LastServices.RevealControl.IsRevealBlocked);Assert.Equal("",fixture.Repository.Load().RevealShortcut);window.Close();
    }
    [AvaloniaFact]
    public void MinimizeIntoAppIconSavesIndependentlyOfAnimation()
    {
        using var fixture = new Fixture();
        var window = fixture.Open();
        var toggle = window.FindControl<ToggleSwitch>("MinimizeIntoAppIconToggle")!;
        Assert.False(toggle.IsChecked);
        Dispatcher.UIThread.RunJobs();
        Assert.True(toggle.IsEffectivelyEnabled);
        toggle.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(fixture.Repository.Load().MinimizeIntoAppIcon);
        window.Close();
        var reopened = fixture.Open().FindControl<ToggleSwitch>("MinimizeIntoAppIconToggle")!;
        Assert.True(reopened.IsChecked);
        reopened.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        Assert.False(fixture.Repository.Load().MinimizeIntoAppIcon);
    }

    [AvaloniaFact]
    public void BounceCanBeSwitchedOffWithoutChangingMotionParameters()
    {
        using var f = new Fixture();
        var w = f.Open();
        w.FindControl<ToggleSwitch>("LaunchBounceToggle")!.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        w.Close();
        var saved = f.Repository.Load().EffectiveAuroraOptions;
        Assert.False(saved.LaunchBounceEnabled);
        Assert.Equal(700, saved.BounceMilliseconds);
        Assert.Equal(75, saved.BounceHeight);
        Assert.Equal(500, saved.GenieMilliseconds);
        Assert.False(f.Open().FindControl<ToggleSwitch>("LaunchBounceToggle")!.IsChecked);
    }
    [AvaloniaFact]
    public void NavigationHasFourPagesAndStartsOnGeneral()
    {
        using var fixture = new Fixture();
        var window = fixture.Open();
        var navigation = window.FindControl<TabControl>("SettingsPages");
        Assert.NotNull(navigation);
        Assert.Equal(4, navigation.Items.Count);
        Assert.Null(window.FindControl<TabItem>("SystemTrayPage"));
        Assert.Equal(0, navigation.SelectedIndex);
        Assert.Null(window.FindControl<ToggleSwitch>("RunningAppsToggle"));
        Assert.Null(window.FindControl<ToggleSwitch>("VerticalDockToggle"));
        Assert.Null(window.FindControl<ToggleSwitch>("AutoHideToggle"));
        window.Close();
    }

    [AvaloniaFact]
    public void BoundControlsPersistAndReloadWithoutChangingItemsOrSchema()
    {
        using var fixture = new Fixture();
        var window = fixture.Open();
        window.FindControl<Slider>("AuroraIconSizeSlider")!.Value = 48;
        Dispatcher.UIThread.RunJobs();
        window.Close();

        var stored = fixture.Repository.Load();
        Assert.False(stored.VerticalDock);
        Assert.Equal(48, stored.EffectiveAuroraOptions.IconSize);
        Assert.Equal(20, stored.EffectiveAuroraOptions.Radius);
        Assert.IsType<DockSettingsItemModel>(Assert.Single(stored.Items));

        var reopened = fixture.Open();
        Assert.Equal(48, reopened.FindControl<Slider>("AuroraIconSizeSlider")!.Value);
        reopened.Close();
    }

    [AvaloniaFact]
    public void EverySettingsPageUsesTheCanvasForItsCards()
    {
        using var f = new Fixture();
        var window = f.Open();
        var tabs = window.FindControl<TabControl>("SettingsPages")!;
        for (var page = 0; page < tabs.Items.Count; page++)
        {
            tabs.SelectedIndex = page;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var cards = tabs.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("card")).ToList();
            Assert.Equal(2, cards.Count);
            Assert.All(cards, card => Assert.Equal(Avalonia.Media.Colors.White, ((Avalonia.Media.ISolidColorBrush)card.Background!).Color));
        }
    }

    [AvaloniaFact]
    public void GeneralSettingsUseTheCanvasAndSimplifiedChinese()
    {
        using var f = new Fixture();
        var w = f.Open();
        Assert.Null(w.FindControl<ComboBox>("LanguageSelector"));
        Assert.Equal("常规", ((SettingsViewModel)w.DataContext!).SettingsSectionTitle);
        var cards = w.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("card")).ToList();
        Assert.Equal(2, cards.Count);
        Assert.All(cards, b => Assert.Equal(Avalonia.Media.Colors.White, ((Avalonia.Media.ISolidColorBrush)b.Background!).Color));
        w.Close();
    }

    [AvaloniaTheory]
    [InlineData(720, 520)]
    [InlineData(1050, 800)]
    [InlineData(1280, 900)]
    public void EveryPageFitsWidthAndCanScrollAtCommonWindowSizes(double width, double height)
    {
        using var fixture = new Fixture();
        var window = fixture.Open();
        window.Width = width;
        window.Height = height;
        var navigation = window.FindControl<TabControl>("SettingsPages")!;
        for (int page = 0; page < navigation.Items.Count; page++)
        {
            navigation.SelectedIndex = page;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            foreach (var scroll in window.GetVisualDescendants().OfType<ScrollViewer>()
                         .Where(s => s.IsEffectivelyVisible))
                Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 1,
                    $"Page {page} horizontal overflow at {width}: {scroll.Extent} / {scroll.Viewport}");
        }
        window.Close();
    }

    [AvaloniaFact]
    public void PositionIsLockedToBottomCenterAndKeepsSettingsItemProtected()
    {
        using var fixture = new Fixture();
        var window = fixture.Open();
        var vm = (SettingsViewModel)window.DataContext!;
        var tabs = window.FindControl<TabControl>("SettingsPages")!;
        tabs.SelectedIndex = 3;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("关于", vm.SettingsSectionTitle);
        Assert.Null(window.FindControl<RadioButton>("StaticModeRadio"));
        Assert.Null(window.FindControl<RadioButton>("DynamicModeRadio"));
        var positioned = fixture.Repository.Load();
        Assert.True(positioned.BottomFlush);
        Assert.Equal(DockPositioningMode.STATIC, positioned.PositioningMode);
        Assert.Equal(DockVerticalAnchor.DOWN, positioned.VerticalAnchor);
        Assert.Equal(DockHorizontalAnchor.MIDDLE, positioned.HorizontalAnchor);
        vm.SelectedItemIndex = 0;
        Assert.False(vm.CanRemove);
        Assert.Null(window.FindControl<ListBox>("ItemsList"));
        Dispatcher.UIThread.RunJobs();
        window.Close();
    }

    [AvaloniaFact]
    public void KeyboardCanNavigateAndOperateSwitch()
    {
        using var fixture = new Fixture();
        var window = fixture.Open();
        var tabs = window.FindControl<TabControl>("SettingsPages")!;
        var first = (TabItem)tabs.Items[0]!;
        Assert.Equal("常规", Avalonia.Automation.AutomationProperties.GetName(first));
        first.Focus();
        window.KeyPressQwerty(Avalonia.Input.PhysicalKey.ArrowDown, Avalonia.Input.RawInputModifiers.None);
        window.KeyReleaseQwerty(Avalonia.Input.PhysicalKey.ArrowDown, Avalonia.Input.RawInputModifiers.None);
        Assert.Equal(1, tabs.SelectedIndex);
        tabs.SelectedIndex = 0;
        var toggle = window.FindControl<ToggleSwitch>("DockAutoHideToggle")!;
        toggle.Focus();
        window.KeyPressQwerty(Avalonia.Input.PhysicalKey.Space, Avalonia.Input.RawInputModifiers.None);
        window.KeyReleaseQwerty(Avalonia.Input.PhysicalKey.Space, Avalonia.Input.RawInputModifiers.None);
        Assert.True(fixture.Repository.Load().AutoHide!.IsActive);
        window.Close();
    }
    [AvaloniaFact]
    public void SettingsUsesTheNativeWindowFrameAndLightTheme()
    {
        using var fixture = new Fixture();
        var window = fixture.Open();
        Assert.True(window.ShowInTaskbar);
        Assert.False(window.ExtendClientAreaToDecorationsHint);
        Assert.Equal(Avalonia.Styling.ThemeVariant.Light, window.ActualThemeVariant);
        window.Close();
    }
    [AvaloniaFact]
    public void AutoHideOnlyExposesMasterSwitchAndPreservesFixedTimingOnReopen()
    {
        using var fixture = new Fixture();
        var window = fixture.Open();
        Assert.Null(window.FindControl<Expander>("AutoHideDetails"));
        Assert.Null(window.FindControl<NumericUpDown>("AutoHideFullscreenShowDelay"));
        var toggle = window.FindControl<ToggleSwitch>("DockAutoHideToggle")!;
        Assert.False(toggle.IsChecked);
        toggle.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        window.Close();

        var stored = fixture.Repository.Load().AutoHide!;
        Assert.True(stored.IsActive);
        Assert.Equal(0, stored.ShowDelay);
        Assert.Equal(300, stored.HideDelay);
        Assert.Equal(300, stored.EffectiveShowDuration);
        Assert.Equal(300, stored.EffectiveHideDuration);
        Assert.True(stored.AnimationsEnabled);
        Assert.True(stored.WholeEdge);
        Assert.Equal(50, stored.RevealHeight);
        Assert.Equal(400, stored.FullscreenShowDelay);

        var reopened = fixture.Open();
        var reopenedToggle = reopened.FindControl<ToggleSwitch>("DockAutoHideToggle")!;
        Assert.True(reopenedToggle.IsChecked);
        reopenedToggle.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        reopened.Close();
        stored = fixture.Repository.Load().AutoHide!;
        Assert.False(stored.IsActive);
        Assert.Equal(400, stored.FullscreenShowDelay);
    }
    [AvaloniaFact]
    public void BindingBeforeInitializationLoadsEntireSnapshotWithoutSavingItBack()
    {
        using var fixture = new Fixture();
        var model = fixture.Repository.Load();
        model.AutoHide = new() { Enabled = true, WholeEdge = true, ShowDelay = 900, HideDelay = 1800, ShowDuration = 310, HideDuration = 410 };
        model.AuroraOptions = new() { MagnificationEnabled = true, MagnificationPercent = 160 };
        model.TrayDock = new() { Enabled = true, HorizontalMargin = 37, IconSize = 30 };
        fixture.Repository.SaveChecked(model);
        var window = fixture.Open();
        Assert.True(window.FindControl<ToggleSwitch>("DockAutoHideToggle")!.IsChecked);
        Assert.True(window.FindControl<ToggleSwitch>("AuroraMagnificationEnabledControl")!.IsChecked);
        Assert.Equal(160, window.FindControl<NumericUpDown>("AuroraMagnificationControl")!.Value);
        Assert.Equal(0, fixture.Repository.Load().AutoHide!.ShowDelay);
        Assert.Equal(37, fixture.Repository.Load().TrayDock!.HorizontalMargin); // Preserve legacy data for rollback.
        window.Close();
    }
    [AvaloniaFact]
    public void RemovedPanelsAreAbsentAndInspectorDetailDefaultsAreConsistent()
    {
        using var fixture = new Fixture(); var window = fixture.Open();
        Assert.Null(window.FindControl<ListBox>("ItemsList"));
        Assert.Null(window.FindControl<ToggleSwitch>("DesktopSyncToggle"));
        Assert.Null(window.FindControl<Expander>("WaveDetails"));
        Assert.Null(window.FindControl<Expander>("SurfaceDetails"));
        Assert.Null(window.FindControl<Expander>("AuroraDetails"));
        Assert.Null(window.FindControl<ToggleSwitch>("LaunchpadSpringToggle"));
        Assert.Null(window.FindControl<Expander>("TintDetails"));
        Assert.NotNull(window.FindControl<ToggleSwitch>("StartMenuToggle")); window.Close();
    }
    [AvaloniaFact]
    public void ExternalChangesRefreshAllGroupsWithoutWritingBackOrDuplicatingStartMenu()
    {
        using var fixture = new Fixture(); var window = fixture.Open(); var vm = (SettingsViewModel)window.DataContext!;
        var dock = fixture.LastServices!.DockService.GetDock();
        dock.AutoHide = new(){Enabled=true,WholeEdge=true,ShowDelay=920};
        dock.AuroraOptions = new(){MagnificationEnabled=true,MagnificationPercent=170,IconSize=53}; dock.TrayDock=new(){Enabled=true,IconSize=32};

        dock.Items.Add(new DockWindowsModuleItemModel("Start Menu","start"));
        vm.RefreshExternalItems();
        Assert.True(window.FindControl<ToggleSwitch>("DockAutoHideToggle")!.IsChecked);
        Assert.True(window.FindControl<ToggleSwitch>("AuroraMagnificationEnabledControl")!.IsChecked);
        Assert.Equal(53,vm.AuroraIconSize); Assert.True(vm.StartMenuEnabled);
        Assert.False(fixture.Repository.Load().AutoHide!.IsActive); // Refresh must not persist external state.
        vm.StartMenuEnabled=false; Assert.Empty(dock.Items.OfType<DockWindowsModuleItemModel>());
        vm.StartMenuEnabled=true; vm.StartMenuEnabled=true; Assert.Single(dock.Items.OfType<DockWindowsModuleItemModel>());
        window.Close();
    }
    [AvaloniaFact]
    public void AuroraIsTheOnlyDockMaterialAndItsOptionsPersist()
    {
        using var fixture=new Fixture();var window=fixture.Open();
        window.FindControl<TabControl>("SettingsPages")!.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.Null(window.FindControl<ComboBox>("DockMaterialPicker"));
        Assert.Equal("主题", window.FindControl<TextBlock>("ThemeHeading")!.Text);
        Assert.Null(window.FindControl<Control>("IconControlsPane"));
        window.UpdateLayout();
        var details = window.FindControl<StackPanel>("ThemeSettings")!;
        Assert.True(details.IsEffectivelyVisible);
        Assert.Empty(details.GetVisualAncestors().OfType<Expander>());
        Assert.DoesNotContain(details.GetVisualDescendants().OfType<Button>(), b=>Equals(b.Content, "恢复默认设置"));
        Assert.DoesNotContain(details.GetVisualDescendants().OfType<TextBlock>(), b=>b.Text?.Contains("固定应用") == true);
        Assert.True(window.FindControl<Slider>("AuroraIconSizeSlider")!.Bounds.Width > 300);
        var settings = Assert.IsType<SettingsViewModel>(window.DataContext);
        settings.AuroraMagnification = 224;
        window.FindControl<Slider>("AuroraIconSizeSlider")!.Value = 53;
        window.FindControl<Slider>("AuroraGapSlider")!.Value = 10;
        var options = fixture.Repository.Load().EffectiveAuroraOptions;
        Assert.True(options.RunningIndicatorsEnabled);
        Assert.Equal(224, options.MagnificationPercent);
        Assert.Equal(53, options.IconSize);
        Assert.Equal(80, options.Transparency);
        Assert.Equal(20, options.Radius);
        Assert.Equal(10, options.Gap);
        Assert.Equal(220, options.Reflow);
        Assert.Equal(14, options.MenuSize);
        Assert.Equal(100, options.Lens);
        Assert.Equal(90, options.HoverDelayMilliseconds);
        Assert.Null(window.FindControl<ToggleSwitch>("GlassCaptureCompatibleToggle"));
        Assert.Null(window.FindControl<ComboBox>("LaunchpadThemePicker"));window.Close();
    }
    [AvaloniaFact] public void SettingsOpenedFromTopmostDockHasNoOwnerAndIsNotTopmost()
    {
        using var fixture=new Fixture();var initial=fixture.Open();initial.Close();var owner=new Window{Topmost=true};owner.Show();
        try{SettingsWindow.Open(fixture.LastServices!,owner,()=>{});var settings=(SettingsWindow)typeof(SettingsWindow).GetField("_instance",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!.GetValue(null)!;
            try{Assert.Null(settings.Owner);Assert.False(settings.Topmost);}finally{settings.Close();}}
        finally{owner.Close();}
    }
    [AvaloniaFact]
    public void AppearanceKeepsBothIconControlsWithoutThePreview()
    {
        using var fixture=new Fixture();var window=fixture.Open();
        window.FindControl<TabControl>("SettingsPages")!.SelectedIndex=1;
        Dispatcher.UIThread.RunJobs();window.UpdateLayout();
        Assert.Null(window.FindControl<Control>("DockAppearancePreview"));
        var layout = window.FindControl<Grid>("AppearanceLayout")!;
        Assert.Equal(new Size(870, 744), window.ClientSize);
        Assert.Single(layout.ColumnDefinitions);
        window.Width = 1120;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Assert.Equal(2, layout.ColumnDefinitions.Count);
        var size=window.FindControl<Slider>("AuroraIconSizeSlider")!;Assert.NotNull(size);
        var spacing = window.FindControl<Slider>("AuroraGapSlider")!;
        Assert.NotNull(spacing);
        size.Value = 51;
        spacing.Value = 12;
        Dispatcher.UIThread.RunJobs();
        var stored = fixture.Repository.Load();
        Assert.Equal(51, stored.EffectiveAuroraOptions.IconSize);
        Assert.Equal(12, stored.EffectiveAuroraOptions.Gap);
        Assert.Equal(51,((SettingsViewModel)window.DataContext!).AuroraIconSize);
        window.Width=720;Dispatcher.UIThread.RunJobs();window.UpdateLayout();
        Assert.Single(layout.ColumnDefinitions);
        window.Close();
    }
    [AvaloniaFact]
    public void NarrowInspectorKeepsNumericValuesOutsideTheScrollbarLane()
    {
        using var fixture=new Fixture();var window=fixture.Open();window.Width=720;
        window.FindControl<TabControl>("SettingsPages")!.SelectedIndex=1;
        Dispatcher.UIThread.RunJobs();window.UpdateLayout();Dispatcher.UIThread.RunJobs();window.UpdateLayout();
        var slider=window.FindControl<Slider>("AuroraIconSizeSlider")!;
        var row=Assert.IsType<Grid>(slider.Parent);var value=row.Children.OfType<TextBlock>().Last();
        var scroll=slider.FindAncestorOfType<ScrollViewer>()!;
        double right=value.TranslatePoint(new Point(value.Bounds.Width,0),scroll)!.Value.X;
        Assert.True(right<=scroll.Bounds.Width-12,$"Value reaches {right} but scrollbar lane starts at {scroll.Bounds.Width-12}.");
        window.Close();
    }
    [AvaloniaFact]
    public void AuroraSliderSupportsDraggingAndKeyboardSteps()
    {
        using var fixture = new Fixture();
        var window = fixture.Open();
        window.FindControl<TabControl>("SettingsPages")!.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        var slider = window.FindControl<Slider>("AuroraIconSizeSlider")!;
        slider.Value = 30;
        var thumb = slider.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Thumb>().Single();
        var start = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), window)!.Value;
        var end = slider.TranslatePoint(new Point(slider.Bounds.Width / 2, slider.Bounds.Height / 2), window)!.Value;
        window.MouseMove(start);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(end);
        window.MouseUp(end, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(48, fixture.Repository.Load().EffectiveAuroraOptions.IconSize);
        slider.Focus();
        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        Assert.Equal(49, fixture.Repository.Load().EffectiveAuroraOptions.IconSize);
        window.Close();
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "CedroSettingsTests", Guid.NewGuid().ToString("N"));
        private readonly List<SettingsWindow> _windows = new();
        public JsonDockRepository Repository { get; }
        public AppServices? LastServices { get; private set; }
        public Fixture()
        {
            Repository = new JsonDockRepository(Path.Combine(_directory, "config.json"));
            var model = new DockModel { Language = SupportedLanguage.ZH_CN };
            model.LoadDefaultItems();
            Repository.Save(model);
        }
        public SettingsWindow Open()
        {
            var dock = new DockService(Repository);
            var position = new DockPositioningService(dock);
            var services = new AppServices(dock, new DockAppearanceService(dock), position,
                new DockItemActionService(new WindowsProgramLauncher(), new WindowsFolderLauncher(), new WindowsModuleLauncher()),
                new WindowPreviewService(new Win32WindowQueryGateway()), new EmptyIcons(), new LocalizationService(dock));
            LastServices = services;
            var vm = new SettingsViewModel(services, () => { });

            var window = new SettingsWindow { DataContext = vm };
            vm.Initialize();
            _windows.Add(window);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            return window;
        }
        public void Dispose()
        {
            foreach (var window in _windows.Where(w => w.IsVisible)) window.Close();
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }
    }
    private sealed class EmptyIcons : IIconGateway
    {
        public string? ResolveProgramIcon(string path) => null;
        public string? ResolveFolderIcon(string path) => null;
        public void CacheProgramIcon(string path) { }
        public void CacheFolderIcon(string path) { }
    }
}
