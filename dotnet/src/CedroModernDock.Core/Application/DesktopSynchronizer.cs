using CedroModernDock.Core.Models;
namespace CedroModernDock.Core.Application;
public sealed record DesktopEntry(string Path, string Label, string? ApplicationPath = null);

/// <summary>Reconciles shortcuts only; does not perform any file-system writes.</summary>
public sealed class DesktopSynchronizer(DockModel dock)
{
    public bool Apply(IReadOnlyList<DesktopEntry> entries, IReadOnlyDictionary<string,string>? renames = null, IReadOnlyList<string>? scannedRoots = null)
    {
        if (!dock.DesktopSyncEnabled) return false;
        bool changed = false;
        var desired = entries.GroupBy(e => ApplicationIdentity.Normalize(e.Path), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var synchronized = dock.Items.OfType<DockFolderItemModel>().Where(i => i.DesktopSourcePath != null).ToArray();
        foreach (var item in synchronized)
        {
            string source = item.DesktopSourcePath!;
            for (int n = 0; renames != null && n < renames.Count && renames.TryGetValue(source, out var renamed); n++) source = renamed;
            if (desired.TryGetValue(ApplicationIdentity.Normalize(source), out var entry))
            {
                if (item.Path != entry.Path || item.Label != entry.Label || item.ApplicationPath != entry.ApplicationPath)
                {
                    item.Path = entry.Path; item.DesktopSourcePath = entry.Path; item.Label = entry.Label; item.ApplicationPath = entry.ApplicationPath; changed = true;
                }
            }
            else if (scannedRoots == null || scannedRoots.Any(root => ApplicationIdentity.Matches(System.IO.Path.GetDirectoryName(item.DesktopSourcePath), root)))
            { dock.Items.Remove(item); changed = true; }
        }
        foreach (var entry in desired.Values)
        {
            if (dock.DesktopExcludedPaths.Any(path => ApplicationIdentity.Matches(path, entry.Path))) continue;
            if (dock.Items.Any(item => ApplicationIdentity.Matches(item.Path, entry.Path))) continue;
            if (entry.ApplicationPath != null && dock.Items.Any(item => item is DockProgramItemModel program && ApplicationIdentity.Matches(program.ExecutablePath, entry.ApplicationPath)
                || item is DockFolderItemModel folder && folder.ApplicationPath != null && ApplicationIdentity.Matches(folder.ApplicationPath, entry.ApplicationPath))) continue;
            dock.Items.Add(new DockFolderItemModel(entry.Label, entry.Path) { DesktopSourcePath = entry.Path, ApplicationPath = entry.ApplicationPath });
            changed = true;
        }
        return changed;
    }
}