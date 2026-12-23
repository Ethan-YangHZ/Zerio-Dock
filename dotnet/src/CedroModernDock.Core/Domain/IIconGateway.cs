namespace CedroModernDock.Core.Domain;

/// <summary>Port for resolving program/folder icons from the OS.</summary>
public interface IIconGateway
{
    string? ResolveProgramIcon(string executablePath);
    string? ResolveFolderIcon(string folderPath);

    void CacheProgramIcon(string executablePath);
    void CacheFolderIcon(string folderPath);
    // Source identity (including shortcuts/AppsFolder) is independent of the
    // executable identity used by window grouping. Pixel size includes DPI.
    string? ResolveShellIcon(string source,int pixels=256)=>Path.GetExtension(source).Equals(".exe",StringComparison.OrdinalIgnoreCase)?ResolveProgramIcon(source):ResolveFolderIcon(source);
    void CacheShellIcon(string source,int pixels=256){if(Path.GetExtension(source).Equals(".exe",StringComparison.OrdinalIgnoreCase))CacheProgramIcon(source);else CacheFolderIcon(source);}
    Task CacheShellIconAsync(string source,int pixels=256)=>Task.Run(()=>CacheShellIcon(source,pixels));
    // A live taskbar identity may use a different icon from its launch executable.
    Task<string?> ResolveTaskbarIconAsync(string executablePath,IntPtr window,string identity,int pixels=256)=>Task.FromResult<string?>(null);
    string? ResolvePersistentIcon(Guid id,string source,int pixels=256)=>ResolveShellIcon(source,pixels);
    Task CachePersistentIconAsync(Guid id,string source,int pixels=256)=>CacheShellIconAsync(source,pixels);
    event Action? IconsInvalidated { add { } remove { } }
    void InvalidateShellIcons() { }
}
