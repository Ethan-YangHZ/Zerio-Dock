using System.Text.Json.Serialization;
namespace CedroModernDock.Core.Models;
public enum DockDisplayMode { AlwaysVisible, AutoHide, Intelligent }
public sealed class DockAutoHideModel
{
    public static DockAutoHideModel CreateFixedProfile(bool enabled) => new()
    {
        Enabled = enabled,
        DisplayMode = enabled ? DockDisplayMode.Intelligent : DockDisplayMode.AlwaysVisible,
        ShowDelay = 0,
        HideDelay = 300,
        ShowDuration = 300,
        HideDuration = 300,
        AnimationsEnabled = true,
        WholeEdge = true,
        RevealHeight = 50,
        FullscreenShowDelay = 400
    };

    public bool Enabled {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public DockDisplayMode? DisplayMode {get;set;}
    [JsonIgnore]public DockDisplayMode EffectiveMode=>(DisplayMode??(Enabled?DockDisplayMode.AutoHide:DockDisplayMode.AlwaysVisible))==DockDisplayMode.AlwaysVisible?DockDisplayMode.AlwaysVisible:DockDisplayMode.Intelligent;
    [JsonIgnore]public bool IsActive=>EffectiveMode!=DockDisplayMode.AlwaysVisible;
    public int ShowDelay {get;set;}=120;
    public int FullscreenShowDelay {get;set;}=1000;
    public int HideDelay {get;set;}=250;
    public int AnimationSpeed {get;set;}=-1;
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]public int? ShowDuration {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]public int? HideDuration {get;set;}
    public bool AnimationsEnabled {get;set;}=true;
    [JsonIgnore]public int EffectiveShowDuration=>Math.Clamp(ShowDuration??LegacyDuration(220),0,2000);
    [JsonIgnore]public int EffectiveHideDuration=>Math.Clamp(HideDuration??LegacyDuration(200),0,2000);
    private int LegacyDuration(int recommended)=>AnimationSpeed switch{0=>100,1=>250,2=>320,_=>recommended};
    public bool WholeEdge {get;set;}
    private int _revealHeight=40;
    public int RevealHeight {get=>_revealHeight;set=>_revealHeight=Math.Clamp(value,20,80);}
}
