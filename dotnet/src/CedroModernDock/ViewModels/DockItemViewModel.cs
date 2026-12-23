namespace CedroModernDock.ViewModels;

using System.Windows.Input;
using Avalonia.Media.Imaging;
using CedroModernDock.Core.Models;

/// <summary>
/// ViewModel for a single dock item. Holds the icon bitmap, localized label,
/// running-app indicator state, and click-to-launch command.
/// </summary>
public class DockItemViewModel : ViewModelBase
{
    private Bitmap? _icon;
    private bool _isRunning,_isSelected,_selectionVisible;
    public bool IsSelected {get=>_isSelected;set=>SetProperty(ref _isSelected,value);}
    public bool SelectionVisible {get=>_selectionVisible;set=>SetProperty(ref _selectionVisible,value);}

    /// <summary>The underlying dock item model.</summary>
    public DockItem Item { get; }

    /// <summary>Localized display label (shown in tooltip).</summary>
    private string _label = "";
    public string Label { get => _label; set { if (SetProperty(ref _label, value)) OnPropertyChanged(nameof(ToolTipText)); } }
    public string ToolTipText => CedroModernDock.Core.Application.WindowsModuleCatalog.FromEntryPath(Item.Path)!=null?Label:Item is DockFolderItemModel ? Label + Environment.NewLine + Item.Path : Label;

    /// <summary>The icon bitmap to render (loaded from cache or assets).</summary>
    public Bitmap? Icon
    {
        get => _icon;
        set => SetProperty(ref _icon, value);
    }

    /// <summary>True when the program has at least one open window (drives indicator dot).</summary>
    public bool IsRunning
    {
        get => _isRunning;
        set => SetProperty(ref _isRunning, value);
    }

    /// <summary>True if this item should show a running-app indicator (program items only).</summary>
    public bool ShowIndicator { get; private set; }

    /// <summary>The icon render size in pixels (mirrors the dock's IconsSize setting).</summary>
    private double _iconSize = 48;
    public double IconSize { get => _iconSize; set => SetProperty(ref _iconSize, value); }

    internal string? IconSourceKey { get; set; }
    public Bitmap? OriginalIcon { get; private set; }
    internal Bitmap? TaskbarIcon { get; private set; }
    internal void SetTaskbarIcon(Bitmap? icon){TaskbarIcon=icon;Icon=icon??OriginalIcon;}
    public void SetIcon(Bitmap? icon)
    {
        OriginalIcon = icon;
        Icon = TaskbarIcon??icon;
    }

    /// <summary>The executable path for running-indicator polling (program items only).</summary>
    public string? ExecutablePath { get; private set; }
    public string? WindowIdentity { get; internal set; }
    public void RefreshWindowIdentity(string? identity)
    {
        WindowIdentity = identity;
        ShowIndicator = identity != null;
        OnPropertyChanged(nameof(ShowIndicator));
    }
    public void RefreshShellEntry(string? applicationPath)
    {
        if (!string.Equals(ExecutablePath, applicationPath, StringComparison.OrdinalIgnoreCase)) WindowIdentity = applicationPath;
        ExecutablePath = applicationPath;
        ShowIndicator = WindowIdentity != null;
        OnPropertyChanged(nameof(ExecutablePath));
        OnPropertyChanged(nameof(ShowIndicator));
        OnPropertyChanged(nameof(ToolTipText));
    }

    /// <summary>Command invoked when the dock item is clicked.</summary>
    public ICommand ClickCommand { get; }

    public DockItemViewModel(
        DockItem item,
        string label,
        ICommand clickCommand,
        bool showIndicator = false,
        string? executablePath = null)
    {
        Item = item;
        Label = label;
        ClickCommand = clickCommand;
        ShowIndicator = showIndicator;
        ExecutablePath = executablePath;
        WindowIdentity = executablePath;
    }
}
