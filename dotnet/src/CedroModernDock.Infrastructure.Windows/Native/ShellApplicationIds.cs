using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using CedroModernDock.Core.Application;
using Microsoft.Win32.SafeHandles;
using ApplicationIdentity = CedroModernDock.Core.Application.ApplicationIdentity;
namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>Read-only Shell application identity. Never changes shortcuts or window properties.</summary>
public static class ShellApplicationIds
{
    public sealed record ShortcutInfo(string? ExecutablePath,string? AppId,bool Success = true);
    public static ShortcutInfo ReadShortcut(string path)
    {
        object? link=null;
        try
        {
            link=new ShellLink();((IPersistFile)link).Load(path,0);
            var target=new StringBuilder(32768);var arguments=new StringBuilder(32768);
            ((IShellLink)link).GetPath(target,target.Capacity,IntPtr.Zero,4);
            ((IShellLink)link).GetArguments(arguments,arguments.Capacity);
            string? id=ReadId((IPropertyStore)link);
            var appsFolder=System.Text.RegularExpressions.Regex.Match(arguments.ToString(),@"(?:^|\s)""?shell:AppsFolder\\([^""\s]+)",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if(string.IsNullOrWhiteSpace(id)&&appsFolder.Success)id=appsFolder.Groups[1].Value;
            string executable=Environment.ExpandEnvironmentVariables(target.ToString());
            if(executable.Length>0&&!Path.IsPathRooted(executable))executable=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!,executable));
            executable=ProgramSelectionResolver.ResolveShortcutTarget(executable,arguments.ToString());
            return new(executable.Length==0?null:NormalizeExecutablePath(executable),id);
        }
        catch(Exception error) when(error is COMException or IOException or UnauthorizedAccessException or ArgumentException)
        {System.Diagnostics.Debug.WriteLine(error);return new(null,null,false);}
        finally{if(link!=null&&Marshal.IsComObject(link))Marshal.FinalReleaseComObject(link);}
    }
    public static string? ReadWindowId(IntPtr hwnd,string executable)
    {
        IPropertyStore? store=null;
        try
        {
            var iid=typeof(IPropertyStore).GUID;
            if(SHGetPropertyStoreForWindow(hwnd,in iid,out store)==0&&store!=null)
                if(ReadId(store) is {} id)return id;
        }
        catch(COMException error){System.Diagnostics.Debug.WriteLine(error);}
        finally{if(store!=null)Marshal.ReleaseComObject(store);}
        // Packaged processes also expose their system-assigned application ID.
        // Do not assign a frame broker's ID to the real child application.
        User32.GetWindowThreadProcessId(hwnd,out uint pid);
        IntPtr process=Kernel32.OpenProcess(0x1000,false,pid);if(process==IntPtr.Zero)return null;
        try
        {
            if (Kernel32.ReadProcessPath(process) is not { } actual ||
                !ApplicationIdentity.Matches(actual, executable)) return null;
            uint length=0;int result=GetApplicationUserModelId(process,ref length,null);
            if(result!=122||length is 0 or >1024)return null;
            var value=new StringBuilder((int)length);
            return GetApplicationUserModelId(process,ref length,value)==0?value.ToString():null;
        }
        finally{Kernel32.CloseHandle(process);}
    }
    public static string NormalizeExecutablePath(string path)
    {
        string normalized=ApplicationIdentity.Normalize(path);
        if(!File.Exists(normalized))return normalized;
        using var handle=CreateFile(normalized,0,7,IntPtr.Zero,3,128,IntPtr.Zero);
        if(handle.IsInvalid)return normalized;
        var value=new StringBuilder(512);uint length=GetFinalPathNameByHandle(handle,value,(uint)value.Capacity,0);
        if(length>=value.Capacity&&length<32768){value=new StringBuilder((int)length+1);length=GetFinalPathNameByHandle(handle,value,(uint)value.Capacity,0);}
        return length>0&&length<value.Capacity?ApplicationIdentity.Normalize(value.ToString()):normalized;
    }
    public static string? ReadWindowIconResource(IntPtr hwnd)
    {
        IPropertyStore? store=null;
        try{var iid=typeof(IPropertyStore).GUID;return SHGetPropertyStoreForWindow(hwnd,in iid,out store)==0&&store!=null?ReadId(store,3):null;}
        catch(COMException){return null;}
        finally{if(store!=null)Marshal.ReleaseComObject(store);}
    }    private static string? ReadId(IPropertyStore store,uint property=5)
    {
        var key=new PropertyKey{Format=new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),Id=property};
        var value=new PropVariant();
        try
        {
            if(store.GetValue(in key,out value)!=0||value.Pointer==IntPtr.Zero)return null;
            string? text=value.Type==31?Marshal.PtrToStringUni(value.Pointer):value.Type==8?Marshal.PtrToStringBSTR(value.Pointer):null;
            return string.IsNullOrWhiteSpace(text)?null:text;
        }
        finally{PropVariantClear(ref value);}
    }
    [StructLayout(LayoutKind.Sequential)]private struct PropertyKey{public Guid Format;public uint Id;}
    [StructLayout(LayoutKind.Explicit,Size=24)]private struct PropVariant{[FieldOffset(0)]public ushort Type;[FieldOffset(8)]public IntPtr Pointer;}
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]private interface IPropertyStore
    {
        [PreserveSig]int GetCount(out uint count);[PreserveSig]int GetAt(uint index,out PropertyKey key);
        [PreserveSig]int GetValue(in PropertyKey key,out PropVariant value);
    }
    [ComImport,Guid("00021401-0000-0000-C000-000000000046")]private class ShellLink{}
    [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]private interface IShellLink
    {
        [PreserveSig]int GetPath([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int size,IntPtr data,uint flags);
        [PreserveSig]int GetIDList(out IntPtr list);[PreserveSig]int SetIDList(IntPtr list);
        [PreserveSig]int GetDescription([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder text,int size);[PreserveSig]int SetDescription([MarshalAs(UnmanagedType.LPWStr)]string text);
        [PreserveSig]int GetWorkingDirectory([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder text,int size);[PreserveSig]int SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)]string text);
        [PreserveSig]int GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder text,int size);
    }
    [DllImport("shell32.dll")]private static extern int SHGetPropertyStoreForWindow(IntPtr hwnd,in Guid iid,[MarshalAs(UnmanagedType.Interface)]out IPropertyStore? store);
    [DllImport("ole32.dll")]private static extern int PropVariantClear(ref PropVariant value);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]private static extern int GetApplicationUserModelId(IntPtr process,ref uint length,StringBuilder? id);
    [DllImport("kernel32.dll",EntryPoint="CreateFileW",CharSet=CharSet.Unicode)]private static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",EntryPoint="GetFinalPathNameByHandleW",CharSet=CharSet.Unicode)]private static extern uint GetFinalPathNameByHandle(SafeFileHandle handle,StringBuilder path,uint size,uint flags);
}