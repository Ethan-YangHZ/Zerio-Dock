using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
using Identity = CedroModernDock.Core.Application.ApplicationIdentity;

namespace CedroModernDock.Views;

public partial class LaunchpadWindow
{
    private bool _listMode, _byName, _manualOrder;
    private int _category = -1;
    private readonly List<string> _recentIds = new();
    public Action<DockItem>? ItemLaunched { get; set; }

    private static readonly string[][] CategoryTerms =
    {
        new[] { "设置", "工具", "电脑", "计算器", "时钟", "终端", "控制面板", "截图", "压缩", "浏览器", "文件管理", "edge", "chrome", "firefox", "terminal", "powershell", "7-zip", "winrar", "explorer", "notepad", "vscode", "visual studio", "code.exe", "github", "codex" },
        new[] { "办公", "记事", "日历", "笔记", "文档", "财务", "银行", "证券", "备忘", "表格", "office", "word", "excel", "powerpoint", "outlook", "wps", "notion", "obsidian", "onenote", "pdf", "todo", "chatgpt" },
        new[] { "微信", "飞书", "钉钉", "邮件", "会议", "通讯", "qq", "wechat", "weixin", "discord", "telegram", "slack", "teams", "zoom", "whatsapp" },
        new[] { "游戏", "音乐", "视频", "影音", "电影", "播放", "哔哩", "steam", "epic games", "spotify", "bilibili", "vlc", "music", "netflix", "potplayer", "xbox" },
        new[] { "画图", "绘图", "剪映", "设计", "摄影", "相机", "照片", "图像", "录屏", "photoshop", "illustrator", "premiere", "figma", "blender", "capcut", "paint", "obs studio", "lightroom", "davinci" }
    };

    private static int CategoryOf(DockFolderItemModel item)
    {
        if (item.Path == LaunchpadService.SettingsPath || WindowsModuleCatalog.FromEntryPath(item.Path) != null) return 0;
        string extension = Path.GetExtension(item.Path);
        if (string.IsNullOrWhiteSpace(item.ApplicationPath) &&
            !extension.Equals(".exe", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)) return 5;
        string name = item.Label + " " + Path.GetFileName(item.ApplicationPath ?? item.Path);
        // Prefer specific applications to shared terms (e.g. QQ 音乐).
        if (name.Contains("音乐") || name.Contains("视频")) return 3;
        for (int i = 0; i < CategoryTerms.Length; i++)
            if (CategoryTerms[i].Any(term => name.Contains(term, StringComparison.OrdinalIgnoreCase))) return i;
        return 5;
    }

    private enum EntryKind { Folder, File, Application }

    private static EntryKind KindOf(DockFolderItemModel item)
    {
        string path = item.Path;
        if (!string.IsNullOrWhiteSpace(item.ApplicationPath) || path == LaunchpadService.SettingsPath ||
            WindowsModuleCatalog.FromEntryPath(path) != null ||
            path.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            return EntryKind.Application;

        // A folder may contain dots and an ordinary file may have no extension.
        // Avoid making a network request on every keystroke for UNC paths.
        if (Path.EndsInDirectorySeparator(path) ||
            (!path.StartsWith(@"\\", StringComparison.Ordinal) && Directory.Exists(path)))
            return EntryKind.Folder;
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".lnk" or ".url" or ".exe" or ".appref-ms" or ".bat" or ".cmd" or ".com" => EntryKind.Application,
            _ => EntryKind.File
        };
    }

    private IReadOnlyList<DockFolderItemModel> DirectoryEntries(out int split)
    {
        string query = SearchBox.Text?.Trim() ?? "";
        IEnumerable<DockFolderItemModel> entries = _launchpad!.Model.Entries;
        if (_category >= 0) entries = entries.Where(item => CategoryOf(item) == _category);
        if (_byName) entries = entries.OrderBy(item => item.Label, StringComparer.CurrentCultureIgnoreCase);
        if (query.Length != 0)
        {
            var matches = entries.Where(item => item.Label.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    Path.GetFileNameWithoutExtension(item.ApplicationPath ?? item.Path).Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderBy(item => item.Label.Equals(query, StringComparison.OrdinalIgnoreCase) ? 0 :
                    item.Label.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 1 : 2)
                .ToArray();
            split = matches.Length;
            return matches;
        }

        // Stable sorting keeps manual or alphabetical order within each kind.
        // Never rewrite the user's stored order just to change the presentation.
        var ordered = entries.Select(item => (Item: item, Kind: KindOf(item)))
            .OrderBy(row => row.Kind).ToArray();
        split = ordered.Length;
        if (!_manualOrder && !_listMode && _category < 0 &&
            ordered.Count(row => row.Kind == EntryKind.Application && CategoryOf(row.Item) != 5) >= _columns)
        {
            // Only unclassified applications belong below the Other divider.
            var groups = ordered.ToLookup(row => row.Kind == EntryKind.Application && CategoryOf(row.Item) == 5,
                row => row.Item);
            split = groups[false].Count();
            return groups[false].Concat(groups[true]).ToArray();
        }
        return ordered.Select(row => row.Item).ToArray();
    }

    private void LayoutDirectory(int split)
    {
        bool grouped = split < _visible.Length;
        OtherSection.IsVisible = grouped;
        Fill(EntryGrid, grouped ? _visible[..split] : _visible);
        if (grouped) Fill(OtherGrid, _visible[split..]);
        else OtherGrid.ItemsSource = null;

        void Fill(ItemsControl items, DockItemViewModel[] source)
        {
            int rows = Math.Max(1, (source.Length + _columns - 1) / _columns);
            items.Height = rows * (_listMode ? 48 : 102);
            items.ItemsSource = source;
            items.UpdateLayout();
            if (items.ItemsPanelRoot is UniformGrid grid)
            {
                grid.Columns = _columns;
                grid.Rows = rows;
                items.UpdateLayout();
            }
        }
    }

    private void UpdateBrowser()
    {
        bool filtered = _category >= 0 || !string.IsNullOrWhiteSpace(SearchBox.Text);
        ClearButton.IsVisible = filtered;
        bool compact = Width - LaunchpadSurface.Margin.Left * 2 < 630;
        if (compact != (Categories.ColumnDefinitions.Count == 3))
        {
            Categories.ColumnDefinitions = new ColumnDefinitions(compact ? "*,*,*" : "*,*,*,*,*,*");
            Categories.RowDefinitions = new RowDefinitions(compact ? "Auto,Auto" : "Auto");
            Categories.RowSpacing = compact ? 5 : 0;
            CategoryBar.Height = compact ? 69 : 45;
        }
        for (int i = 0; i < Categories.Children.Count; i++)
        {
            var b = (Button)Categories.Children[i];
            Grid.SetRow(b, compact ? i / 3 : 0);
            Grid.SetColumn(b, compact ? i % 3 : i);
            b.Classes.Set("active", i == _category);
            b.FontSize = compact ? 12 : 14;
        }
        bool suggest = !_bulkMode && !_listMode && !filtered && _visible.Length > _columns;
        SuggestionBlock.IsVisible = suggest;
        if (!suggest) { Suggestions.ItemsSource = null; return; }

        var pinned = _services!.DockService.GetItems().Select(Identity.Executable)
            .Where(path => !string.IsNullOrEmpty(path)).Select(path => Identity.Normalize(path!))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        int Rank(DockItemViewModel vm)
        {
            var entry = (DockFolderItemModel)vm.Item;
            int recent = entry.EntryId == null ? -1 : _recentIds.IndexOf(entry.EntryId);
            if (recent >= 0) return recent;
            var exe = Identity.Executable(entry);
            return exe == null ? 10 : pinned.Contains(Identity.Normalize(exe)) ? 8 : 9;
        }
        // The row references the same view models as the complete directory.
        Suggestions.ItemsSource = _visible.OrderBy(Rank).Take(_columns).ToArray();
        Suggestions.UpdateLayout();
        if (Suggestions.ItemsPanelRoot is UniformGrid grid) grid.Columns = _columns;
    }

    private void OnMore(object? sender, RoutedEventArgs e)
    {
        OptionsBar.IsVisible = !OptionsBar.IsVisible;
        if (!OptionsBar.IsVisible) ActionStatus.IsVisible = false;
    }
    private void OnMarginPress(object? sender, PointerPressedEventArgs e)
    {
        if (!_adding && !_dragging && !new Rect(LaunchpadSurface.Bounds.Size).Contains(e.GetPosition(LaunchpadSurface)))
            DismissOutside();
    }
    private void OnView(object? sender, RoutedEventArgs e)
    {
        _listMode = !_listMode;
        EntryGrid.ItemTemplate = (IDataTemplate)Resources[_listMode ? "AppRow" : "AppTile"]!;
        ViewButton.Content = _listMode ? "网格视图" : "列表视图";
        EntryScroll.Offset = default;
        Refresh();
    }
    private void OnSort(object? sender, RoutedEventArgs e)
    {
        _byName = !_byName;
        _manualOrder = !_byName;
        SortButton.Content = _byName ? "自定义排列" : "按名称排列";
        EntryScroll.Offset = default;
        Refresh();
    }
    private void OnCategory(object? sender, RoutedEventArgs e)
    {
        int next = Categories.Children.IndexOf((Button)sender!);
        _category = next == _category ? -1 : next;
        EntryScroll.Offset = default;
        Refresh();
        SearchBox.Focus();
    }
    private void OnClearFilter(object? sender, RoutedEventArgs e) => ResetFilter();
    internal bool ResetFilter()
    {
        if (_category < 0 && string.IsNullOrEmpty(SearchBox.Text)) return false;
        _category = -1;
        SearchBox.Clear();
        EntryScroll.Offset = default;
        Refresh();
        Activate();
        SearchBox.Focus();
        return true;
    }
}
