using System.Text.Json.Serialization;

namespace CedroModernDock.Core.Models;

public sealed record AuroraDockOptions
{
    public static AuroraDockOptions Default { get; } = new();

    private int _magnificationPercent = 216;

    public bool MagnificationEnabled { get; init; } = true;
    public int MagnificationPercent { get => _magnificationPercent; init => _magnificationPercent = Math.Clamp(value, 100, 250); }
    public bool LaunchBounceEnabled { get; init; } = true;
    private int _iconSize = 48;
    public int IconSize { get => _iconSize; init => _iconSize = Math.Clamp(value, 16, 80); }
    private int _gap = 16;
    public int Gap { get => _gap; init => _gap = Math.Clamp(value, 0, 32); }

    // Fixed by the Dock design. Ignore values saved by older releases.
    [JsonIgnore] public bool HoverLabelsEnabled => true;
    [JsonIgnore] public int HoverDelayMilliseconds => 90;
    [JsonIgnore] public int BounceMilliseconds => 700;
    [JsonIgnore] public int GenieMilliseconds => 500;
    [JsonIgnore] public bool RunningIndicatorsEnabled => true;
    [JsonIgnore] public int Radius => 20;
    [JsonIgnore] public int Transparency => 80;
    [JsonIgnore] public int Lens => 100;
    [JsonIgnore] public int BounceHeight => 75;
    [JsonIgnore] public int Bend => 100;
    [JsonIgnore] public int Reflow => 220;
    [JsonIgnore] public int LabelSize => 13;
    [JsonIgnore] public int MenuSize => 14;
}
