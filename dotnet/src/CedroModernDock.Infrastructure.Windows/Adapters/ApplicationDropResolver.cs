namespace CedroModernDock.Infrastructure.Windows.Adapters;
public sealed record DroppedApplication(string LaunchPath,string Executable,string Label);
public static class ApplicationDropResolver
{
    public static DroppedApplication Resolve(string path)
    {
        if(!File.Exists(path))throw new IOException("拖入的文件不存在。");
        var extension=Path.GetExtension(path);
        if(!extension.Equals(".exe",StringComparison.OrdinalIgnoreCase)&&!extension.Equals(".lnk",StringComparison.OrdinalIgnoreCase))
            throw new IOException("仅支持 EXE 程序或 LNK 程序快捷方式。");
        var executable=DesktopDirectoryWatcher.ResolveShortcutExecutable(path);
        if(executable==null||!File.Exists(executable))throw new IOException("无法解析快捷方式的有效程序目标。");
        return new(Path.GetFullPath(path),executable,Path.GetFileNameWithoutExtension(path));
    }
}