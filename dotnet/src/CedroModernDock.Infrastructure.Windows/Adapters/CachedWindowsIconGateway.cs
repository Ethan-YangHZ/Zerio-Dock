namespace CedroModernDock.Infrastructure.Windows.Adapters;

using CedroModernDock.Core.Domain;
using CedroModernDock.Infrastructure.Windows.Native;

/// <summary>
/// Adapter wrapping WindowsIconExtractor to implement IIconGateway.
/// Direct port of CachedWindowsIconGateway.java.
/// </summary>
public class CachedWindowsIconGateway : IIconGateway
{
    private readonly Persistence.PersistentIconStore _persistent=new(Path.Combine(Environment.GetEnvironmentVariable("APPDATA")??Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"CedroModernDock","iconcache","persistent"));
    public string? ResolvePersistentIcon(Guid id,string source,int pixels=256)=>_persistent.Find(id,source,pixels);
    public async Task CachePersistentIconAsync(Guid id,string source,int pixels=256)
    {
        var image=await ShellIconExtractor.ExtractAsync(source,pixels).ConfigureAwait(false);
        if(image!=null)_persistent.Store(id,source,pixels,image);
    }
    public string? ResolveProgramIcon(string executablePath)
        => ShellIconExtractor.CachedPath(executablePath);

    public string? ResolveFolderIcon(string folderPath)
        => ShellIconExtractor.CachedPath(folderPath);

    public void CacheProgramIcon(string executablePath)
        => ShellIconExtractor.Extract(executablePath);

    public void CacheFolderIcon(string folderPath)
        => ShellIconExtractor.Extract(folderPath);
    public string? ResolveShellIcon(string source,int pixels=256)=>ShellIconExtractor.CachedPath(source,pixels);
    public void CacheShellIcon(string source,int pixels=256)=>ShellIconExtractor.Extract(source,pixels);
    public async Task CacheShellIconAsync(string source,int pixels=256)=>await ShellIconExtractor.ExtractAsync(source,pixels).ConfigureAwait(false);
    public Task<string?> ResolveTaskbarIconAsync(string executablePath,IntPtr window,string identity,int pixels=256)=>TaskbarIconExtractor.ExtractAsync(window,identity,pixels);
    public event Action? IconsInvalidated;
    public void InvalidateShellIcons(){ShellIconExtractor.Invalidate();_persistent.Invalidate();IconsInvalidated?.Invoke();}}
