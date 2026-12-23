using Timer = System.Threading.Timer;
using System.Runtime.InteropServices;
using CedroModernDock.Core.Application;
namespace CedroModernDock.Infrastructure.Windows.Adapters;
public sealed record DesktopSnapshot(IReadOnlyList<DesktopEntry> Entries, IReadOnlyDictionary<string,string> Renames, IReadOnlyList<string> ScannedRoots) { public IReadOnlyList<string> ChangedPaths { get; init; } = Array.Empty<string>(); }

/// <summary>Event-driven, shallow desktop scan. Errors preserve entries from unreadable roots.</summary>
public sealed class DesktopDirectoryWatcher : IDisposable
{
    private readonly object _gate = new();
    private readonly string[] _roots;
    private readonly Action<DesktopSnapshot> _updated;
    private readonly List<FileSystemWatcher> _watchers = new();
    private readonly Dictionary<string,string> _renames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,long> _changes=new(StringComparer.OrdinalIgnoreCase);
    private long _changeSequence;
    private readonly Timer _debounce;
    private readonly SemaphoreSlim _scanGate = new(1,1);
    private bool _disposed;
    public DesktopDirectoryWatcher(Action<DesktopSnapshot> updated, params string[] roots)
    {
        _updated = updated;
        _roots = (roots.Length == 0 ? new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) } : roots)
            .Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        _debounce = new Timer(_ => _ = ScanAsync(), null, Timeout.Infinite, Timeout.Infinite);
    }
    public void Refresh()=>_debounce.Change(0,Timeout.Infinite);
    public void Start()
    {
        foreach (var root in _roots)
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                var watcher = new FileSystemWatcher(root) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size, InternalBufferSize = 16384 };
                watcher.Created += OnChanged; watcher.Deleted += OnChanged; watcher.Changed += OnChanged;
                watcher.Renamed += OnRenamed; watcher.Error += OnError; watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        Schedule();
    }
    private void OnChanged(object sender, FileSystemEventArgs e) { lock(_gate){if(_disposed)return;_changes[e.FullPath]=++_changeSequence;} Schedule(); }
    private void OnError(object sender, ErrorEventArgs e) { lock(_gate){if(_disposed)return;foreach(var root in _roots)_changes[root]=++_changeSequence;} Schedule(); }
    private void OnRenamed(object sender, RenamedEventArgs e)
    { lock (_gate) { if (_disposed) return; _renames[e.OldFullPath] = e.FullPath; _changes[e.FullPath]=++_changeSequence; } Schedule(); }
    private void Schedule()
    { lock (_gate) { if (!_disposed) _debounce.Change(250, Timeout.Infinite); } }
    private async Task ScanAsync()
    {
        await _scanGate.WaitAsync().ConfigureAwait(false);
        try
        {
            Dictionary<string,string> renames;Dictionary<string,long> changes;
            lock(_gate){if(_disposed)return;renames=new(_renames,StringComparer.OrdinalIgnoreCase);changes=new(_changes,StringComparer.OrdinalIgnoreCase);}
            var entries=new List<DesktopEntry>();var scanned=new List<string>();
            foreach(var root in _roots)
            {
                try
                {
                    var paths=Directory.EnumerateFileSystemEntries(root).OrderBy(p=>p,StringComparer.OrdinalIgnoreCase).ToArray();
                    var rootEntries=new List<DesktopEntry>();
                    foreach(var path in paths)
                    {
                        if(string.Equals(Path.GetFileName(path),"desktop.ini",StringComparison.OrdinalIgnoreCase))continue;
                        if((File.GetAttributes(path)&(FileAttributes.Hidden|FileAttributes.System))!=0)continue;
                        string extension=Path.GetExtension(path);
                        string label=extension.Equals(".lnk",StringComparison.OrdinalIgnoreCase)||extension.Equals(".url",StringComparison.OrdinalIgnoreCase)?Path.GetFileNameWithoutExtension(path):Path.GetFileName(path);
                        rootEntries.Add(new DesktopEntry(path,label,ResolveShortcutExecutable(path)));
                    }
                    entries.AddRange(rootEntries);scanned.Add(root);
                }
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
            // Only acknowledge complete roots; retain later events and failed-root work.
            var completedRenames=renames.Where(pair=>scanned.Any(root=>string.Equals(Path.GetDirectoryName(pair.Key),root,StringComparison.OrdinalIgnoreCase)&&string.Equals(Path.GetDirectoryName(pair.Value),root,StringComparison.OrdinalIgnoreCase))).ToDictionary(p=>p.Key,p=>p.Value,StringComparer.OrdinalIgnoreCase);
            var completedChanges=changes.Where(pair=>scanned.Any(root=>string.Equals(Path.GetDirectoryName(pair.Key),root,StringComparison.OrdinalIgnoreCase)||string.Equals(pair.Key,root,StringComparison.OrdinalIgnoreCase))).ToArray();
            lock(_gate)
            {
                if(_disposed)return;
                foreach(var pair in completedChanges)if(_changes.TryGetValue(pair.Key,out var version)&&version==pair.Value)_changes.Remove(pair.Key);
                foreach(var pair in completedRenames)if(_renames.TryGetValue(pair.Key,out var latest)&&latest==pair.Value)_renames.Remove(pair.Key);
            }
            _updated(new DesktopSnapshot(entries,completedRenames,scanned){ChangedPaths=completedChanges.Select(p=>p.Key).ToArray()});
        }
        catch(Exception error){System.Diagnostics.Debug.WriteLine(error);}
        finally{_scanGate.Release();}
    }
    public static string? ResolveShortcutExecutable(string path)
    {
        if (Path.GetExtension(path).Equals(".exe",StringComparison.OrdinalIgnoreCase)) return path;
        if (!Path.GetExtension(path).Equals(".lnk",StringComparison.OrdinalIgnoreCase)) return null;
        object? shell = null, shortcut = null;
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return null;
            shell = Activator.CreateInstance(type); if (shell == null) return null;
            shortcut = ((dynamic)shell).CreateShortcut(path);
            string target = ((dynamic)shortcut).TargetPath;
            // Launch always uses the original shortcut, preserving arguments and working directory.
            return Path.GetExtension(target).Equals(".exe",StringComparison.OrdinalIgnoreCase) ? ProgramSelectionResolver.ResolveShortcutTarget(target,((dynamic)shortcut).Arguments) : null;
        }
        catch (Exception e) when (e is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return null; }
        finally { if (shortcut != null && Marshal.IsComObject(shortcut)) Marshal.ReleaseComObject(shortcut); if (shell != null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell); }
    }
    public void Dispose()
    {
        lock (_gate) { _disposed = true; _debounce.Dispose(); }
        foreach (var watcher in _watchers) watcher.Dispose();
        _watchers.Clear();
        // In-flight scans own the semaphore until completion; no wait or disposal race with callbacks.
    }
}
