using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using CedroModernDock.Core.Models;
namespace CedroModernDock.Infrastructure.Windows.Native;
/// <summary>Best-effort bookmark equivalent for local Windows files; unavailable targets remain in the Dock.</summary>
internal static class WindowsDockFileReference
{
    internal static bool Reconcile(DockItem item)
    {
        if(item is not (DockProgramItemModel or DockFolderItemModel)||string.IsNullOrEmpty(item.Path)||item.Path.Length<3||item.Path[1]!=':'||item.Path[2]!='\\')return false;
        try
        {
            if(File.Exists(item.Path)||Directory.Exists(item.Path))
            {
                var current=Read(item.Path);if(current==null||current==item.FileReference)return false;
                item.FileReference=current;return true;
            }
            if(item.FileReference is not {} reference)return false;
            string? resolved=Resolve(reference,Path.GetPathRoot(item.Path)!);
            if(resolved==null)return false;
            item.Path=resolved;return true;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException){return false;}
    }
    private static SafeFileHandle Open(string path)=>CreateFile(path,0x80,7,IntPtr.Zero,3,0x02000000,IntPtr.Zero);
    private static DockFileReference? Identity(SafeFileHandle file)
    {
        if(file.IsInvalid||!GetFileInformationByHandle(file,out var info))return null;
        return new(info.Volume.ToString("X8"),(((ulong)info.IndexHigh<<32)|info.IndexLow).ToString("X16"));
    }
    private static DockFileReference? Read(string path){using var file=Open(path);return Identity(file);}
    private static string? Resolve(DockFileReference reference,string root)
    {
        if(!ulong.TryParse(reference.File,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out var id))return null;
        using var volume=Open(root);if(volume.IsInvalid)return null;
        var descriptor=new FileIdDescriptor{Size=24,Type=0,Id=id};
        using var file=OpenFileById(volume,ref descriptor,0x80,7,IntPtr.Zero,0x02000000);
        if(Identity(file)!=reference)return null;
        var text=new StringBuilder(32768);uint length=GetFinalPathNameByHandle(file,text,(uint)text.Capacity,0);
        if(length==0||length>=text.Capacity)return null;
        string path=text.ToString();if(path.StartsWith(@"\\?\",StringComparison.Ordinal))path=path[4..];
        return File.Exists(path)||Directory.Exists(path)?path:null;
    }
    [StructLayout(LayoutKind.Sequential)]private struct FileInfoNative{public uint Attributes;public System.Runtime.InteropServices.ComTypes.FILETIME Creation,Access,Write;public uint Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;}
    [StructLayout(LayoutKind.Explicit,Size=24)]private struct FileIdDescriptor{[FieldOffset(0)]public uint Size;[FieldOffset(4)]public int Type;[FieldOffset(8)]public ulong Id;}
    [DllImport("kernel32.dll",EntryPoint="CreateFileW",CharSet=CharSet.Unicode,SetLastError=true)]private static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]private static extern bool GetFileInformationByHandle(SafeFileHandle file,out FileInfoNative info);
    [DllImport("kernel32.dll",SetLastError=true)]private static extern SafeFileHandle OpenFileById(SafeFileHandle volume,ref FileIdDescriptor descriptor,uint access,uint share,IntPtr security,uint flags);
    [DllImport("kernel32.dll",EntryPoint="GetFinalPathNameByHandleW",CharSet=CharSet.Unicode,SetLastError=true)]private static extern uint GetFinalPathNameByHandle(SafeFileHandle file,StringBuilder path,uint capacity,uint flags);
}