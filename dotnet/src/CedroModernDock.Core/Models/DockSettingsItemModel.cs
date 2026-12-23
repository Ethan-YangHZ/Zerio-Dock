namespace CedroModernDock.Core.Models;

using System.Text.Json.Serialization;

/// <summary>
/// Direct port of DockSettingsItemModel. The serialized "path" property
/// holds the icon resource path; "label" defaults to "Settings".
/// </summary>
public class DockSettingsItemModel : DockItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DockFileReference? FileReference { get; set; }
    public string Label { get; set; } = "Settings";
    public string Path { get; set; } = "/com/github/arthurdeka/cedromoderndock/icons/settings.png";

    [JsonIgnore]
    public DockItemType Type => DockItemType.SETTINGS;

    public DockSettingsItemModel() { }
}
