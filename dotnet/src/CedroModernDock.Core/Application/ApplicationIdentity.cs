namespace CedroModernDock.Core.Application;

/// <summary>Windows executable identity. Never merge unrelated absolute paths just because their names match.</summary>
public static class ApplicationIdentity
{
    public static string? Executable(CedroModernDock.Core.Models.DockItem item)=>item switch {
        CedroModernDock.Core.Models.DockProgramItemModel program=>program.ExecutablePath,
        CedroModernDock.Core.Models.DockFolderItemModel folder when WindowsModuleCatalog.FromEntryPath(folder.Path) is {} id=>WindowsModuleIdentity.ForModule(id),
        CedroModernDock.Core.Models.DockFolderItemModel folder=>folder.ApplicationPath ??
            (Path.GetExtension(folder.Path).Equals(".exe",StringComparison.OrdinalIgnoreCase) ? folder.Path : null),
        CedroModernDock.Core.Models.DockWindowsModuleItemModel module=>WindowsModuleIdentity.ForModule(module.Module),
        _=>null
    };
    public static IEnumerable<string> Inputs(CedroModernDock.Core.Models.DockItem item)
    {
        if(Executable(item) is {} executable)yield return executable;
        if(item is CedroModernDock.Core.Models.DockFolderItemModel folder&&Path.GetExtension(folder.Path).Equals(".lnk",StringComparison.OrdinalIgnoreCase))yield return folder.Path;
    }
    public static string? Resolved(CedroModernDock.Core.Models.DockItem item,Func<string?,string?> resolve)
    {
        if(item is CedroModernDock.Core.Models.DockFolderItemModel folder&&Path.GetExtension(folder.Path).Equals(".lnk",StringComparison.OrdinalIgnoreCase))
        {
            string? source=resolve(folder.Path);
            if(!string.IsNullOrWhiteSpace(source)&&(source.StartsWith(ShellApplicationIdentityMap.AppIdPrefix,StringComparison.Ordinal)||Path.GetExtension(source).Equals(".exe",StringComparison.OrdinalIgnoreCase)))return source;
        }
        return resolve(Executable(item));
    }
    public static bool Matches(string? first, string? second)
    {
        if (string.IsNullOrWhiteSpace(first) || string.IsNullOrWhiteSpace(second)) return false;
        return string.Equals(Normalize(first), Normalize(second), StringComparison.OrdinalIgnoreCase);
    }
    public static string Normalize(string path)
    {
        path = path.Trim().Trim('"');
        if (path.StartsWith(ShellApplicationIdentityMap.AppIdPrefix, StringComparison.OrdinalIgnoreCase)) return ShellApplicationIdentityMap.Key(path[ShellApplicationIdentityMap.AppIdPrefix.Length..]);
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) path = @"\\" + path[8..];
        else if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) path = path[4..];
        if(path.StartsWith(WindowsModuleIdentity.FolderPrefix,StringComparison.OrdinalIgnoreCase))return path;
        try { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return path; }
    }
}