namespace CedroModernDock.Core.Models;
public enum TrayPositionMode { Fixed, Free }
public enum TrayCorner { TopLeft, TopRight, BottomLeft, BottomRight }
// Retained only to round-trip configurations from versions with the removed custom tray.
public sealed class TrayDockModel
{
    public bool Enabled { get; set; }
    public TrayPositionMode PositionMode { get; set; } = TrayPositionMode.Fixed;
    public TrayCorner Corner { get; set; } = TrayCorner.BottomRight;
    public int HorizontalMargin { get; set; } = 20;
    public int VerticalMargin { get; set; } = 20;
    public int IconSize { get; set; } = 22;
    public double Opacity { get; set; } = .82;
    public bool AutoHide { get; set; }
    public int? PositionX { get; set; }
    public int? PositionY { get; set; }
    public string? ScreenName { get; set; }
}