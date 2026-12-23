using System;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using CedroModernDock.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using CedroModernDock.Core.Application;

namespace CedroModernDock.Views;

public partial class MainWindow
{
    private bool _layoutPositionPending;
    private bool _positionQueued;
    private bool _committingDockLayout, _resizeAnchorQueued;
    private bool _dockClosed;
    private readonly DispatcherTimer _positionAnimation = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch _positionAnimationClock = new();
    private PixelPoint _animationFrom;
    private PixelPoint _animationTarget;
    private Size _anchoredSize;

    private void InitializeDockLayout()
    {
        _positionAnimation.Tick += (_, _) =>
        {
            if (_sorting || _dockClosed || _appServices == null)
            {
                StopPositionAnimation();
                return;
            }
            double progress = Math.Min(1, _positionAnimationClock.Elapsed.TotalMilliseconds / 140);
            double eased = 1 - Math.Pow(1 - progress, 3);
            Position = new PixelPoint(
                (int)Math.Round(_animationFrom.X + (_animationTarget.X - _animationFrom.X) * eased),
                (int)Math.Round(_animationFrom.Y + (_animationTarget.Y - _animationFrom.Y) * eased));
            if (progress >= 1){StopPositionAnimation();_dockBehavior?.BringOverlayForward();}
        };
    }

    private void StopPositionAnimation()
    {
        _positionAnimation.Stop();
        _positionAnimationClock.Reset();
    }

    private void OnPinnedItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // A collection refresh/reorder is not a minimize gesture. The native
        // minimize event explicitly starts the existing incoming flight.
        if (_sortItem != null||_sortApplication!=null) FinishSort(false);
        QueueDockPosition();
    }

    private void OnDockViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if(e.PropertyName==nameof(MainWindowViewModel.WindowIconHandles)&&sender is MainWindowViewModel known)
            _minimizeInterceptor?.UpdateTargets(known.WindowIconHandles);
        if(e.PropertyName is nameof(MainWindowViewModel.DockCornerRadius) or nameof(MainWindowViewModel.DockBackground))
        {
            _glassSurface?.Refresh();
        }
        if (e.PropertyName == nameof(MainWindowViewModel.AuroraOptions))
        {
            ClearAuroraCaption();
            ResetWave();
            CancelClickBounces();
            QueueDockPosition();
        }
        if (e.PropertyName is nameof(MainWindowViewModel.IsVerticalDock)
            or nameof(MainWindowViewModel.IconsSize) or nameof(MainWindowViewModel.Spacing))
        {
            if (_sortItem != null) FinishSort(false);
            QueueDockPosition();
        }
    }

    private void QueueDockPosition()
    {
        if (_dockClosed) return;
        if(DataContext is MainWindowViewModel known)_minimizeInterceptor?.UpdateTargets(known.WindowIconHandles);
        _layoutPositionPending = true;
        if (_sorting || _positionQueued) return;
        CaptureDockMorph();
        _positionQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            try{CommitPendingGenieLayout();}
            finally
            {
                _positionQueued=false;
                if(_layoutPositionPending&&!_dockClosed&&!_sorting)QueueDockPosition();
            }
        }, DispatcherPriority.Background);
    }
    // Flush a pending model transaction before presenting a window sheet. This
    // runs the same layout path, not a second resize or a screen refresh.
    private void CommitPendingGenieLayout()
    {
            if (!_layoutPositionPending||_committingDockLayout||_dockClosed || _sorting) return;
            _committingDockLayout=true;
            _layoutPositionPending=false;
            try
            {
            // All collection and appearance updates queued in this UI turn
            // share one measurement. Render-only hover/drag transforms do not
            // change ClientSize and therefore never move the anchored window.
            var screen = (_autoConfigured?Screens.ScreenFromPoint(_visibleAnchor):Screens.ScreenFromWindow(this)) ?? Screens.Primary;
            if (screen != null)
            {
                MaxWidth = Math.Max(60, screen.WorkingArea.Width / RenderScaling);
                MaxHeight = Math.Max(60, screen.WorkingArea.Height / RenderScaling);
            }
            FitDockToAvailableSize(new Size(MaxWidth, MaxHeight));
            UpdateLayout();
            ApplyDockPosition();
            if (_waveDirty) RebuildWaveGeometry();
            StartDockMorph();
            UpdateWaveSurface();
            _layoutCommitSerial++;TraceDockLayout("layout.commit");
            if(_waveInside)QueueWaveFrame();
            }
            finally
            {
                _committingDockLayout=false;
                UpdateMinimizedThumbnails();
            }
    }

    internal void FitDockToAvailableSize(Size available)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        var bar = this.FindControl<Border>("DockBar")!;
        // Toggling grouped windows can change the fitted scale in one frame.
        // Dividing previously rounded margins by that scale drifts by pixels.
        var naturalPadding = WavePaddingAtScale(1);
        int pinned=vm.AppItems.Count, recent=vm.RunningApps.Count, right=vm.FolderItems.Count+vm.MinimizedWindows.Count+vm.TerminalItems.Count;
        int separators=(recent>0?1:0)+(right>0?1:0);
        int count = 1 + pinned + recent + right;
        double margins = 2 * Math.Clamp(vm.IconsSize / 3d, 9, 22);
        double along = margins + count * vm.IconsSize + (count - 1 + separators) * vm.Spacing + separators;
        double across = margins + vm.IconsSize;
        double naturalWidth = (vm.IsVerticalDock ? across : along) +
            naturalPadding.Left + naturalPadding.Right;
        double naturalHeight = (vm.IsVerticalDock ? along : across) +
            naturalPadding.Top + naturalPadding.Bottom;
        double scale = Math.Min(1, Math.Min(Math.Max(1, available.Width - 2) / Math.Max(1, naturalWidth),
            Math.Max(1, available.Height - 2) / Math.Max(1, naturalHeight)));
        // Compute from configured geometry rather than rounded, constrained
        // measurements: reading our own previous output creates a resize loop.
        if (Math.Abs(scale - vm.DisplayScale) > 0.00001) { CancelClickBounces(); ResetWave(); }
        vm.SetDisplayScale(scale);
        ConfigureWaveLayout();
        // Content geometry changes inside a stable native swapchain. Resizing
        // the HWND on every window count change can retire a still-visible frame.
        bar.MaxWidth=Math.Max(1,available.Width-_wavePadding.Left-_wavePadding.Right);
        bar.MaxHeight=Math.Max(1,available.Height-_wavePadding.Top-_wavePadding.Bottom);
        double hostWidth=vm.IsVerticalDock?Math.Min(available.Width,Math.Ceiling(naturalWidth)+2):available.Width;
        double hostHeight=vm.IsVerticalDock?available.Height:Math.Min(available.Height,Math.Ceiling(naturalHeight)+2);
        if(!double.IsFinite(hostWidth))hostWidth=Math.Max(ClientSize.Width,naturalWidth);
        if(!double.IsFinite(hostHeight))hostHeight=Math.Max(ClientSize.Height,naturalHeight);
        _dockMorphTargetSize=new Size(Math.Floor(hostWidth*RenderScaling)/RenderScaling,Math.Floor(hostHeight*RenderScaling)/RenderScaling);
        Width=_dockMorphTargetSize.Width;Height=_dockMorphTargetSize.Height;
        UpdateLayout();
        if (this.FindControl<ScrollViewer>("DockViewport") is { } viewport) viewport.Offset = default;
    }

    private void OnDockWheel(object? sender, Avalonia.Input.PointerWheelEventArgs e)
    {
        if (_sorting || sender is not ScrollViewer viewport || DataContext is not MainWindowViewModel vm) return;
        if (vm.IsVerticalDock) viewport.Offset = new Vector(viewport.Offset.X, viewport.Offset.Y - e.Delta.Y * 60);
        else viewport.Offset = new Vector(viewport.Offset.X - (e.Delta.X != 0 ? e.Delta.X : e.Delta.Y) * 60, viewport.Offset.Y);
        e.Handled = true;
    }
    private void OnDockSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if(_committingDockLayout||_dockMorphMeasuring||_dockMorphActive)return;
        // A native resize acknowledgement may arrive after the commit callback.
        // It confirms our requested geometry; it is not another layout request.
        if(_dockMorphTargetSize.Width>0&&Math.Abs(e.NewSize.Width-_dockMorphTargetSize.Width)<1/RenderScaling
            &&Math.Abs(e.NewSize.Height-_dockMorphTargetSize.Height)<1/RenderScaling)
        {
            // The final arrange can change the bar's local origin. Re-anchor
            // after that arrange without measuring/restarting the same reflow.
            if(!_resizeAnchorQueued)
            {
                _resizeAnchorQueued=true;
                Dispatcher.UIThread.Post(()=>
                {
                    _resizeAnchorQueued=false;
                    if(_dockClosed||_sorting||_committingDockLayout||_dockMorphActive)return;
                    ApplyDockPosition();UpdateWaveSurface();ScheduleAutoHide();
                },DispatcherPriority.Background);
            }
            return;
        }
        if (_sortItem != null) FinishSort(false);
        QueueDockPosition();
    }
    private void OnDockScreenChanged(object? sender, EventArgs e)
    {
        if (_sortItem != null) FinishSort(false);
        QueueDockPosition();
    }

    private void ApplyDockPosition(bool force = false)
    {
        if (_appServices == null || _sorting || _dockClosed) return;
        var service = _appServices.PositioningService;
        _dockBehavior?.SetOverlayMode(true);
        var screen = force
            ? Screens.Primary
            : (_autoConfigured?Screens.ScreenFromPoint(_visibleAnchor):Screens.ScreenFromWindow(this)) ?? Screens.Primary;
        var waveBar=this.FindControl<Border>("DockBar");
        double layoutWidth=waveBar?.Bounds.Width??ClientSize.Width,layoutHeight=waveBar?.Bounds.Height??ClientSize.Height;
        (double X, double Y) position;
        if (screen != null)
        {
            var area = screen.Bounds;
            position = DockPositioningService.BottomCenter(layoutWidth, layoutHeight,
                new ScreenBounds(area.X, area.Y, area.Width, area.Height), RenderScaling);
        }
        else
        {
            position = service.ResolvePosition(layoutWidth, layoutHeight);
        }
        var barOrigin=waveBar?.TranslatePoint(default,this)??new Point(_wavePadding.Left,_wavePadding.Top);
        var target = new PixelPoint((int)(position.X-barOrigin.X*RenderScaling), (int)(position.Y-barOrigin.Y*RenderScaling));
        if(ApplyAutoHideAnchor(target))return;
        if(_dockMorphMeasuring){StopPositionAnimation();Position=target;_anchoredSize=ClientSize;return;}
        bool sizeChanged = _anchoredSize != ClientSize;
        _anchoredSize = ClientSize;
        if (_positionAnimation.IsEnabled && target == _animationTarget) return;
        StopPositionAnimation();
        if (Position == target) return;
        // A short, finite movement uses one precomputed target. No screen/size
        // recalculation occurs on animation ticks, and hover/pure reorder never
        // starts a movement. Native headless tests use the final position directly.
        if (!force && sizeChanged
            && this.TryGetPlatformHandle()?.HandleDescriptor == "HWND")
        {
            _animationFrom = Position;
            _animationTarget = target;
            _positionAnimationClock.Restart();
            _positionAnimation.Start();
        }
        else {Position = target;_dockBehavior?.BringOverlayForward();}
    }
}
