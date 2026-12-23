using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
namespace CedroModernDock.Infrastructure.Windows.Adapters;
public static class WindowsShellActions
{
    public static string? ResolveLocationPath(CedroModernDock.Core.Models.DockFolderItemModel item)
    {
        // A virtual entry's associated process is not its file location.
        if (!File.Exists(item.Path) && !Directory.Exists(item.Path)) return null;
        if (Path.GetExtension(item.Path).Equals(".lnk",StringComparison.OrdinalIgnoreCase))
        {
            // Read the current shortcut instead of a potentially stale cached ApplicationPath.
            var target=DesktopDirectoryWatcher.ResolveShortcutExecutable(item.Path);
            if (target!=null && File.Exists(target)) return target;
        }
        return item.Path;
    }
    public static void CopyFileSystemItem(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
            throw new IOException("文件或文件夹已不存在，请刷新后重试。");

        var files = new System.Collections.Specialized.StringCollection { path };
        var data = new System.Windows.Forms.DataObject();
        data.SetFileDropList(files);
        // Tell Explorer to copy even when pasting to the same volume.
        using var effect = new MemoryStream(BitConverter.GetBytes((int)System.Windows.Forms.DragDropEffects.Copy));
        data.SetData("Preferred DropEffect", false, effect);
        System.Windows.Forms.Clipboard.SetDataObject(data, copy: true);
    }

    public static void ShowLocation(string path)
    {
        var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
        start.ArgumentList.Add("/select,");
        start.ArgumentList.Add(path);
        Process.Start(start);
    }
    public static void ShowProperties(string path)
    {
        var info = new ShellExecuteInfo
        {
            Size = Marshal.SizeOf<ShellExecuteInfo>(), Mask = 0x0000000C, Verb = "properties",
            File = path, Show = 1
        };
        if (!ShellExecuteEx(ref info)) throw new Win32Exception(Marshal.GetLastWin32Error());
    }
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    private struct ShellExecuteInfo
    {
        public int Size; public uint Mask; public IntPtr Window;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Verb;
        [MarshalAs(UnmanagedType.LPWStr)] public string? File;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Parameters;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Directory;
        public int Show; public IntPtr Instance, IdList;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Class;
        public IntPtr ClassKey; public uint HotKey; public IntPtr IconOrMonitor, Process;
    }
    [DllImport("shell32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShellExecuteEx(ref ShellExecuteInfo info);
}
