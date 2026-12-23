using Avalonia.Media.Imaging;

namespace CedroModernDock.ViewModels;

/// <summary>
/// A program that is running with open window(s) but is NOT pinned to the dock.
/// Shown in the running-apps section (right of the separator), mirroring the
/// Windows taskbar. Click activates/toggles its existing window; hover shows previews.
/// </summary>
public class RunningAppViewModel : ViewModelBase
{
    public string ToolTipText => Label;
    private Bitmap? _icon;
    private bool _isRunning;

    /// <summary>The owning executable path (used to group windows and load the icon).</summary>
    public string ExecutablePath { get; }
    public string WindowIdentity { get; internal set; }

    /// <summary>Display label for the tooltip (fallback to executable name).</summary>
    private string _label;
    public string Label { get=>_label; internal set{if(SetProperty(ref _label,value))OnPropertyChanged(nameof(ToolTipText));} }

    /// <summary>The icon bitmap to render (tinted when the icon tint is enabled).</summary>
    public Bitmap? Icon
    {
        get => _icon;
        set => SetProperty(ref _icon, value);
    }

    /// <summary>The untinted icon bitmap, kept so the tint can be re-applied
    /// when the tint color or toggle changes (these VMs persist between refreshes).</summary>
    public Bitmap? OriginalIcon { get; set; }

    /// <summary>True while the app has at least one open window.</summary>
    public bool IsRunning
    {
        get => _isRunning;
        set => SetProperty(ref _isRunning, value);
    }

    /// <summary>The icon render size in pixels (mirrors the dock's IconsSize setting).</summary>
    private double _iconSize = 48;
    public double IconSize
    {
        get => _iconSize;
        set {if(SetProperty(ref _iconSize,value)){OnPropertyChanged("ThumbnailHeight");OnPropertyChanged("BadgeSize");OnPropertyChanged("BadgeGlyphSize");}}
    }

    public RunningAppViewModel(string executablePath, string label)
    {
        ExecutablePath = executablePath;
        WindowIdentity = executablePath;
        _label = label;
        IsRunning = true;
    }
}
