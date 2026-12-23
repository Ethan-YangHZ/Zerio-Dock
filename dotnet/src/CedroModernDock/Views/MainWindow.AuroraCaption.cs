using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;

namespace CedroModernDock.Views;

public partial class MainWindow
{
    private readonly DispatcherTimer _auroraCaptionTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private Button? _auroraCaptionTarget;
    private bool _auroraCaptionReady;
    private Rect? _auroraCaptionBounds;
    private AuroraDockOptions AuroraOptions => (DataContext as MainWindowViewModel)?.AuroraOptions ?? AuroraDockOptions.Default;
    private bool AuroraCaptionAllowed => AuroraOptions.HoverLabelsEnabled && !_dockClosed && !_sorting && !_externalDrag
        && _activeMenu == null && _genieAutoHolds == 0
        && VisibilityState is not (DockVisibilityState.Hidden or DockVisibilityState.Hiding or DockVisibilityState.Showing);

    private void InitializeAuroraCaption()
    {
        _auroraCaptionTimer.Tick += (_, _) =>
        {
            _auroraCaptionTimer.Stop();
            _auroraCaptionReady = true;
            UpdateAuroraCaption();
            ApplyMonitorClip();
        };
        AddHandler(PointerMovedEvent, OnAuroraCaptionPointer, RoutingStrategies.Bubble, true);
        PointerEntered += OnAuroraCaptionPointer;
        PointerExited += (_, _) => ClearAuroraCaption();
        AddHandler(PointerPressedEvent, (_, _) => ClearAuroraCaption(), RoutingStrategies.Tunnel, true);
        Closed += (_, _) => ClearAuroraCaption();
    }

    private void OnAuroraCaptionPointer(object? sender, PointerEventArgs args)
    {
        var button = (args.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true);
        if (!AuroraCaptionAllowed || button == null || DockCaptionText(button) == null)
        {
            ClearAuroraCaption();
            return;
        }
        if (ReferenceEquals(_auroraCaptionTarget, button)) return;

        bool replaceVisibleCaption = _auroraCaptionBounds != null;
        ClearAuroraCaption();
        _auroraCaptionTarget = button;
        int delay = AuroraOptions.HoverDelayMilliseconds;
        if (replaceVisibleCaption || delay == 0)
        {
            _auroraCaptionReady = true;
            UpdateAuroraCaption();
            ApplyMonitorClip();
        }
        else
        {
            _auroraCaptionTimer.Interval = TimeSpan.FromMilliseconds(delay);
            _auroraCaptionTimer.Start();
        }
    }

    private static string? DockCaptionText(Button target) => target.DataContext switch
    {
        DockItemViewModel item => item.Label,
        RunningAppViewModel app => app.Label,
        _ when target.Name == "LaunchpadButton" => "启动台",
        _ => null
    };

    private void UpdateAuroraCaption()
    {
        if (!_auroraCaptionReady) return;
        if (!AuroraCaptionAllowed || _auroraCaptionTarget is not { IsEffectivelyVisible: true } target
            || !ReferenceEquals(target.GetVisualRoot(), this) || string.IsNullOrWhiteSpace(DockCaptionText(target)))
        {
            ClearAuroraCaption();
            return;
        }
        if (target.TransformToVisual(this) is not { } transform) return;
        var border = this.FindControl<Border>("AuroraCaption")!;
        var text = this.FindControl<TextBlock>("AuroraCaptionText")!;
        text.FontSize = AuroraOptions.LabelSize;
        text.Text = DockCaptionText(target);
        border.IsVisible = true;
        border.Measure(new Size(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height)));

        var iconBounds = new Rect(target.Bounds.Size).TransformToAABB(transform);
        if (target.DataContext is not MinimizedWindowViewModel &&
            target.GetVisualDescendants().OfType<Image>().FirstOrDefault() is { } image &&
            image.TransformToVisual(this) is { } imageTransform)
            iconBounds = new Rect(image.Bounds.Size).TransformToAABB(imageTransform);
        var size = border.DesiredSize;
        var dock = _appServices?.DockService.GetDock();
        bool negative = WaveVertical ? dock?.HorizontalAnchor == DockHorizontalAnchor.RIGHT
            : dock?.BottomFlush == true || dock?.VerticalAnchor != DockVerticalAnchor.TOP;
        double gap = 29 + 14 * _waveIntensity;
        double left = !WaveVertical ? iconBounds.Center.X - size.Width / 2
            : negative ? iconBounds.Left - size.Width - gap : iconBounds.Right + gap;
        double top = WaveVertical ? iconBounds.Center.Y - size.Height / 2
            : negative ? iconBounds.Top - size.Height - gap : iconBounds.Bottom + gap;
        var bounds = new Rect(
            Math.Clamp(left, 0, Math.Max(0, ClientSize.Width - size.Width)),
            Math.Clamp(top, 0, Math.Max(0, ClientSize.Height - size.Height)), size.Width, size.Height);
        var tip = this.FindControl<Border>("CaptionTip")!;
        var anchor = WaveVertical
            ? new Point(negative ? bounds.Right - 1 : bounds.Left + 1, Math.Clamp(iconBounds.Center.Y, bounds.Top + 9, bounds.Bottom - 9))
            : new Point(Math.Clamp(iconBounds.Center.X, bounds.Left + 12, bounds.Right - 12), negative ? bounds.Bottom - 1 : bounds.Top + 1);
        var shape = new Rect(anchor.X-5.5, anchor.Y-5.5, 11, 11);
        if (_auroraCaptionBounds == bounds && tip.Bounds == shape) return;
        tip.IsVisible = true;
        Canvas.SetLeft(tip, shape.X);
        Canvas.SetTop(tip, shape.Y);
        tip.Arrange(shape);
        _auroraCaptionBounds = bounds;
        Canvas.SetLeft(border, bounds.X);
        Canvas.SetTop(border, bounds.Y);
        border.Arrange(bounds);
    }

    private void ClearAuroraCaption()
    {
        if (_auroraCaptionTarget == null && _auroraCaptionBounds == null) return;
        _auroraCaptionTimer.Stop();
        _auroraCaptionTarget = null;
        _auroraCaptionReady = false;
        bool hadBounds = _auroraCaptionBounds != null;
        _auroraCaptionBounds = null;
        if (this.FindControl<Border>("AuroraCaption") is { } border) border.IsVisible = false;
        if (this.FindControl<Border>("CaptionTip") is { } tip) tip.IsVisible = false;
        if (hadBounds && !_dockClosed) ApplyMonitorClip();
    }
}
