namespace CedroModernDock.Core.Models;

using System.Text.Json.Serialization;

/// <summary>
/// Direct port of DockFolderItemModel. The serialized "path" property
/// holds the folder path; FolderPath is a non-serialized convenience alias.
/// </summary>
public class DockFolderItemModel : DockItem
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EntryId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DockFileReference? FileReference { get; set; }
    public string Label { get; set; } = "";
    public string Path { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CustomIconPath { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DesktopSourcePath { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ApplicationPath { get; set; }

    [JsonIgnore]
    public string FolderPath => Path;

    [JsonIgnore]
    public DockItemType Type => DockItemType.FOLDER;

    public DockFolderItemModel() { }

    public DockFolderItemModel(string label, string folderPath)
    {
        Label = label;
        Path = folderPath;
    }
}
