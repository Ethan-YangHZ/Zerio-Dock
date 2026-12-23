namespace CedroModernDock.Core.Models;
public sealed class LaunchpadModel
{
    public bool Migrated { get; set; }
    public List<DockFolderItemModel> Entries { get; set; } = new();
    public List<string> ExcludedPaths { get; set; } = new();
}