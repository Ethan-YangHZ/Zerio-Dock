using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.VisualTree;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;

namespace CedroModernDock.Views;

public partial class MainWindow
{
    private const double DragThreshold = 6;
    private const double UnpinDropMargin = 12;
    private IPointer? _sortPointer;
    private DockItemViewModel? _sortItem;
    private RunningAppViewModel? _sortApplication;
    private int? _sortPinIndex;
    private Control? _sortContainer;
    private ItemsControl? _sortSection;
    private Point _sortStart;
    private int _sortFrom;
    private int _sortTo;
    private bool _sorting;
    private int _sortPreviewTo = -1;
    private readonly List<(Control Control, Rect Bounds)> _sortSlots = new();

    private void InitializeIconSorting()
    {
        // Tunneling sees input before Button captures it. Leave press/release
        // untouched until the threshold is crossed, preserving normal clicks.
        AddHandler(PointerPressedEvent, OnSortPressed, RoutingStrategies.Tunnel, true);
        AddHandler(PointerMovedEvent, OnSortMoved, RoutingStrategies.Tunnel, true);
        AddHandler(PointerReleasedEvent, OnSortReleased, RoutingStrategies.Tunnel, true);
        AddHandler(PointerCaptureLostEvent, OnSortCaptureLost, RoutingStrategies.Bubble, true);
        AddHandler(KeyDownEvent, OnSortKeyDown, RoutingStrategies.Tunnel, true);
    }

    private void OnSortPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed
            || !e.Pointer.IsPrimary || DataContext is not MainWindowViewModel vm) return;
        var button = (e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true);
        var item=button?.DataContext as DockItemViewModel;
        var application=button?.DataContext as RunningAppViewModel;
        if (item != null && MainWindowViewModel.IsTerminalItem(item)) return;
        if(item==null&&(application==null||application is MinimizedWindowViewModel))return;
        var items = button.FindAncestorOfType<ItemsControl>();
        var panel = items?.ItemsPanelRoot;
        if (panel == null) return;
        var container = panel.Children.FirstOrDefault(c => ReferenceEquals(c.DataContext, (object?)item??application));
        if (container == null) return;
        if (_positionAnimation.IsEnabled) _layoutPositionPending = true;
        StopPositionAnimation();
        _sortPointer = e.Pointer;
        _sortItem = item;
        _sortApplication=application;_sortPinIndex=null;
        _sortContainer = container;
        _sortSection = items;
        _sortStart = e.GetPosition(this);
        _sortFrom = _sortTo = panel.Children.IndexOf(container);
    }

    private void OnSortMoved(object? sender, PointerEventArgs e)
    {
        if (_sortPointer != e.Pointer || _sortContainer == null || (_sortItem == null&&_sortApplication==null)
            || DataContext is not MainWindowViewModel vm) return;
        Vector delta = e.GetPosition(this) - _sortStart;
        if (!_sorting)
        {
            if (delta.Length < DragThreshold) return;
            var panel = _sortSection?.ItemsPanelRoot;
            if (panel == null) return;
            ResetWave();
            CancelClickBounces();
            _sortPreviewTo = -1;
            _sortSlots.Clear();
            foreach (var child in panel.Children)
                _sortSlots.Add((child, child.Bounds));
            // Capture transfers away from the pressed Button, clearing its
            // pressed state so releasing a drag cannot launch the application.
            _sorting = true;
            e.Pointer.Capture(this);
            HidePreview();
            var button = _sortContainer.GetVisualDescendants().OfType<Button>().FirstOrDefault();
            if (button != null) ToolTip.SetIsOpen(button, false);
            _sortContainer.ZIndex = 1;
            _sortContainer.Opacity = 0.82;
        }
        if (_sortFrom < 0 || _sortFrom >= _sortSlots.Count) { FinishSort(false); return; }
        if(_sortApplication!=null)
        {
            _sortContainer.RenderTransform=TransformOperations.Parse($"translate({delta.X.ToString(System.Globalization.CultureInfo.InvariantCulture)}px, {delta.Y.ToString(System.Globalization.CultureInfo.InvariantCulture)}px)");
            var pinned=this.FindControl<ItemsControl>("PinnedItems")!;
            var origin=pinned.TranslatePoint(default,this)??default;
            var region=new Rect(origin,new Size(Math.Max(12,pinned.Bounds.Width),Math.Max(12,pinned.Bounds.Height))).Inflate(10);
            _sortPinIndex=region.Contains(e.GetPosition(this))?DropInsertion(e.GetPosition(this),out _):null;
            var marker=this.FindControl<Border>("DropMarker")!;marker.IsVisible=_sortPinIndex!=null;
            if(_sortPinIndex!=null)
            {
                DropInsertion(e.GetPosition(this),out var point);
                marker.Width=vm.IsVerticalDock?vm.DisplayIconSize+8:3;marker.Height=vm.IsVerticalDock?3:vm.DisplayIconSize+8;
                marker.RenderTransform=new TranslateTransform(point.X,point.Y);
            }
            e.Handled=true;return;
        }
        bool vertical = vm.IsVerticalDock;
        var original = _sortSlots[_sortFrom].Bounds;
        double center = vertical ? original.Center.Y + delta.Y : original.Center.X + delta.X;
        _sortTo = IsOutsideDock(e.GetPosition(this)) ? _sortFrom : Enumerable.Range(0, _sortSlots.Count)
            .MinBy(i => Math.Abs(center - (vertical ? _sortSlots[i].Bounds.Center.Y : _sortSlots[i].Bounds.Center.X)));
        double advance = (vertical ? original.Height : original.Width) + vm.Spacing;
        for (int i = 0; i < _sortSlots.Count; i++)
        {
            var child = _sortSlots[i].Control;
            if (i == _sortFrom)
            {
                child.RenderTransform = TransformOperations.Parse($"translate({delta.X.ToString(System.Globalization.CultureInfo.InvariantCulture)}px, {delta.Y.ToString(System.Globalization.CultureInfo.InvariantCulture)}px)");
                continue;
            }
            if (_sortPreviewTo == _sortTo) continue;
            // Animate only when the insertion slot changes; no layout rebuild
            // and no screen repositioning is performed on pointer movement.
            double offset = _sortTo > _sortFrom && i > _sortFrom && i <= _sortTo ? -advance
                : _sortTo < _sortFrom && i >= _sortTo && i < _sortFrom ? advance : 0;
            child.Transitions ??= new Transitions
            {
                new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(140) }
            };
            var transform = TransformOperations.Parse(vertical
                ? $"translate(0px, {offset.ToString(System.Globalization.CultureInfo.InvariantCulture)}px)"
                : $"translate({offset.ToString(System.Globalization.CultureInfo.InvariantCulture)}px, 0px)");
            if (!Equals(child.RenderTransform, transform)) child.RenderTransform = transform;
        }
        _sortPreviewTo = _sortTo;
        e.Handled = true;
    }

    private void OnSortReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_sortPointer != e.Pointer || e.InitialPressMouseButton != MouseButton.Left) return;
        bool wasSorting = _sorting;
        bool droppedOutside = wasSorting && IsOutsideDock(e.GetPosition(this));
        var item = _sortItem;
        FinishSort(wasSorting && !droppedOutside);
        if (droppedOutside && item != null && item.Item is not DockFolderItemModel { DesktopSourcePath: not null })
            ChangePin(item.Item, null, item.Label);
        if (wasSorting) e.Handled = true;
    }

    private bool IsOutsideDock(Point position)
    {
        // The transparent render window extends past the visible plate. Use
        // the plate plus a small cushion so a reorder near the rim stays safe.
        var surface = this.FindControl<Border>("DockSurface");
        return surface is { Bounds.Width: > 0, Bounds.Height: > 0 }
            && !surface.Bounds.Inflate(UnpinDropMargin).Contains(position);
    }

    private void OnSortCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        // The first transfer (Button -> Window) bubbles from the Button.
        // Only cancellation of the Window's own capture cancels the reorder.
        if (_sorting && ReferenceEquals(e.Source, this)) FinishSort(false);
    }

    private void OnSortKeyDown(object? sender, KeyEventArgs e)
    {
        if (_sorting && e.Key == Key.Escape) { FinishSort(false); e.Handled = true; }
    }

    private void FinishSort(bool commit)
    {
        var item = _sortItem;
        var application=_sortApplication;var pinIndex=_sortPinIndex;
        var pointer = _sortPointer;
        var wasSorting = _sorting;
        _sorting = false;
        if(wasSorting)_waveDirty=true;
        ScheduleAutoHide();
        _sortItem = null;
        _sortApplication=null;_sortPinIndex=null;
        this.FindControl<Border>("DropMarker")!.IsVisible=false;
        _sortPointer = null;
        _sortContainer = null;
        _sortSection = null;
        foreach (var (control, _) in _sortSlots)
        {
            // Avoid animating an old offset on a container moved by Items.Move.
            control.Transitions = null;
            control.ClearValue(RenderTransformProperty);
            control.ClearValue(OpacityProperty);
            control.ClearValue(ZIndexProperty);
        }
        _sortSlots.Clear();
        if (wasSorting) pointer?.Capture(null);
        if(commit&&application!=null&&pinIndex!=null)ChangePin(null,application.ExecutablePath,application.Label,application.WindowIdentity,pinIndex);
        if (commit && item != null && DataContext is MainWindowViewModel vm)
        {
            try { vm.MoveSectionItem(item, _sortTo); }
            catch (Exception ex)
            {
                UpdateStatus($"Could not save icon order: {ex.Message}");
                if (this.TryGetPlatformHandle()?.HandleDescriptor == "HWND" && _appServices != null)
                    System.Windows.Forms.MessageBox.Show(
                        _appServices.LocalizationService.Text("dialog.iconOrderSaveFailed.message"),
                        _appServices.LocalizationService.Text("dialog.iconOrderSaveFailed.title"),
                        System.Windows.Forms.MessageBoxButtons.OK, System.Windows.Forms.MessageBoxIcon.Warning);
            }
        }
        if (_layoutPositionPending) QueueDockPosition();
    }
}
