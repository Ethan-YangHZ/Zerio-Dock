using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Domain;
using CedroModernDock.Infrastructure.Windows.Native;

namespace CedroModernDock.Views;

internal sealed class ApplicationOverview : Window
{
    private const int PageSize = 12;
    private readonly IReadOnlyList<WindowInfo> _windows;
    private readonly Func<WindowInfo, bool> _minimized;
    private readonly Action<WindowInfo> _select;
    private readonly UniformGrid _tiles = new();
    private readonly TextBlock _counter = new() { VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White };
    private readonly Button _previous = new() { Content = "上一页" };
    private readonly Button _next = new() { Content = "下一页" };
    private readonly List<(Border Area, IntPtr Source)> _sources = new();
    private readonly List<IntPtr> _thumbnails = new();
    private int _page;
    private bool _queued, _closed;

    public ApplicationOverview(string label, IReadOnlyList<WindowInfo> windows, Func<WindowInfo,bool> minimized, Action<WindowInfo> select)
    {
        _windows = windows;
        _minimized = minimized;
        _select = select;
        Title = label + " · 显示所有窗口";
        SystemDecorations = SystemDecorations.None;
        CanResize = false;
        Topmost = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brush.Parse("#CE101720");
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Margin = new Thickness(32,22) };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(10,0,10,12) };
        header.Children.Add(new TextBlock { Text = Title, FontSize = 21, FontWeight = FontWeight.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        var done = new Button { Content = "完成" };
        done.Click += (_,_) => Close();
        _previous.Click += (_,_) => SetPage(_page - 1);
        _next.Click += (_,_) => SetPage(_page + 1);
        controls.Children.Add(_previous);
        controls.Children.Add(_counter);
        controls.Children.Add(_next);
        controls.Children.Add(done);
        Grid.SetColumn(controls,1);
        header.Children.Add(controls);
        root.Children.Add(header);
        Grid.SetRow(_tiles,1);
        root.Children.Add(_tiles);
        Content = root;
        SetPage(0);
        SizeChanged += (_,_) => QueueThumbnails();
        Opened += (_,_) => QueueThumbnails();
        Deactivated += (_,_) => { if (!_closed && IsVisible) Close(); };
        KeyDown += (_,e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.PageDown) SetPage(_page + 1);
            else if (e.Key == Key.PageUp) SetPage(_page - 1);
        };
        PointerPressed += (_, e) =>
        {
            if (e.Source is Visual v && !v.GetSelfAndVisualAncestors().OfType<Button>().Any()) Close();
        };
    }

    public void ShowOn(Window dock)
    {
        var screen = dock.Screens.ScreenFromWindow(dock) ?? dock.Screens.Primary;
        if (screen != null)
        {
            var area = screen.WorkingArea;
            Position = area.Position;
            Width = area.Width / screen.Scaling;
            Height = area.Height / screen.Scaling;
        }
        Show();
        Activate();
    }

    private void SetPage(int page)
    {
        if (page < 0 || page * PageSize >= _windows.Count) return;
        _page = page;
        ReleaseThumbnails();
        _sources.Clear();
        _tiles.Children.Clear();
        var slice = _windows.Skip(page * PageSize).Take(PageSize).ToArray();
        _tiles.Columns = (int)Math.Ceiling(Math.Sqrt(slice.Length));
        _tiles.Rows = (slice.Length + _tiles.Columns - 1) / _tiles.Columns;
        _previous.IsVisible = _next.IsVisible = _windows.Count > PageSize;
        _previous.IsEnabled = page > 0;
        _next.IsEnabled = (page + 1) * PageSize < _windows.Count;
        _counter.Text = _windows.Count > PageSize ? $"{page+1} / {(_windows.Count+PageSize-1)/PageSize}" : $"{_windows.Count} 个窗口";
        foreach (var window in slice)
        {
            var title = string.IsNullOrWhiteSpace(window.Title) ? "无标题窗口" : window.Title;
            var grid = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
            var area = new Border { Background = Brush.Parse("#5010161F"), CornerRadius = new CornerRadius(6),
                Child = new TextBlock { Text = "预览不可用", HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.LightGray } };
            grid.Children.Add(area);
            var caption = new TextBlock { Text = (_minimized(window) ? "◇  " : "") + title, Margin = new Thickness(0,9,0,0),
                Foreground = Brushes.White, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetRow(caption,1);
            grid.Children.Add(caption);
            var tile = new Button { Content = grid, DataContext = window, Margin = new Thickness(9), Padding = new Thickness(10),
                CornerRadius = new CornerRadius(14), Background = Brush.Parse("#402B3544"), BorderThickness = new Thickness(2),
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
            tile.PointerEntered += (_,_) => tile.BorderBrush = Brushes.DeepSkyBlue;
            tile.PointerExited += (_,_) => tile.BorderBrush = Brushes.Transparent;
            tile.Click += (_,_) => { if (_closed) return; Close(); _select(window); };
            _tiles.Children.Add(tile);
            _sources.Add((area, window.Handle));
        }
        QueueThumbnails();
    }

    private void QueueThumbnails()
    {
        if (_queued || _closed || !IsVisible) return;
        _queued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _queued = false;
            if (_closed || !IsVisible || TryGetPlatformHandle() is not { HandleDescriptor: "HWND" } platform) return;
            UpdateLayout();
            ReleaseThumbnails();
            foreach (var (area, source) in _sources)
            {
                area.Child!.IsVisible = true;
                if (area.TranslatePoint(default,this) is not { } origin || area.Bounds.Width <= 0 || area.Bounds.Height <= 0
                    || !DwmThumbnailInterop.Register(platform.Handle,source,out var id)) continue;
                bool retained = false;
                try
                {
                    if (!DwmThumbnailInterop.QuerySourceSize(id,out var size) || size.Cx <= 0 || size.Cy <= 0) continue;
                    var scale = Math.Min(area.Bounds.Width / size.Cx, area.Bounds.Height / size.Cy);
                    var w = size.Cx * scale;
                    var h = size.Cy * scale;
                    var left = origin.X + (area.Bounds.Width - w) / 2;
                    var top = origin.Y + (area.Bounds.Height - h) / 2;
                    int Px(double value) => (int)Math.Round(value * RenderScaling);
                    if (!DwmThumbnailInterop.Update(id,new() { Left=Px(left), Top=Px(top), Right=Px(left+w), Bottom=Px(top+h) })) continue;
                    _thumbnails.Add(id);
                    retained = true;
                    area.Child.IsVisible = false;
                }
                finally { if (!retained) DwmThumbnailInterop.Unregister(id); }
            }
        }, DispatcherPriority.Loaded);
    }

    private void ReleaseThumbnails()
    {
        foreach (var id in _thumbnails) DwmThumbnailInterop.Unregister(id);
        _thumbnails.Clear();
    }
    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        ReleaseThumbnails();
        base.OnClosed(e);
    }
}
