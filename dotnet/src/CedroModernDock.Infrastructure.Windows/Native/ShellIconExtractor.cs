using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;
namespace CedroModernDock.Infrastructure.Windows.Native;
/// <summary>One STA Shell worker. Cache keys include source, icon resource, size and timestamps.</summary>
public static class ShellIconExtractor
{
    private static string _generation=LoadEpoch();
    private sealed record Descriptor(long Stamp,string IconPath,int Index);
    private static readonly ConcurrentDictionary<string,Descriptor> Descriptors=new(StringComparer.OrdinalIgnoreCase);
    private static readonly System.Threading.Channels.Channel<Action> Work=System.Threading.Channels.Channel.CreateBounded<Action>(128);
    private static readonly Lazy<Thread> Worker=new(()=>{var thread=new Thread(()=>{while(Work.Reader.WaitToReadAsync().AsTask().GetAwaiter().GetResult())while(Work.Reader.TryRead(out var action))action();}){IsBackground=true,Name="Cedro Shell icons"};thread.SetApartmentState(ApartmentState.STA);thread.Start();return thread;});
    private static long Stamp(string path){try{return File.Exists(path)?File.GetLastWriteTimeUtc(path).Ticks^new FileInfo(path).Length:Directory.Exists(path)?Directory.GetLastWriteTimeUtc(path).Ticks:0;}catch(IOException){return 0;}catch(UnauthorizedAccessException){return 0;}}
    public static string CachedPath(string source,int pixels=256)
    {
        pixels=Math.Clamp(pixels,32,512);long stamp=Stamp(source);Descriptors.TryGetValue(source,out var descriptor);
        if(descriptor?.Stamp!=stamp)descriptor=null;
        string key=$"shell_v4|{Volatile.Read(ref _generation)}|{source.ToUpperInvariant()}|{stamp}|{pixels}|{descriptor?.IconPath.ToUpperInvariant()}|{descriptor?.Index}|{(descriptor==null?0:Stamp(descriptor.IconPath))}";
        var root=Environment.GetEnvironmentVariable("APPDATA")??Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(root,"CedroModernDock","iconsCache","shell_v4_"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))+".png");
    }
    public static void Invalidate()
    {
        string epoch=Guid.NewGuid().ToString("N"),marker=EpochPath();Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
        string temporary=marker+".tmp";File.WriteAllText(temporary,epoch);File.Move(temporary,marker,true);
        Interlocked.Exchange(ref _generation,epoch);Descriptors.Clear();
    }
    private static string EpochPath()=>Path.Combine(Environment.GetEnvironmentVariable("APPDATA")??Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"CedroModernDock","iconsCache",".shell-v4-refresh-version");
    private static string LoadEpoch(){try{return File.Exists(EpochPath())?File.ReadAllText(EpochPath()):"0";}catch(IOException){return "0";}catch(UnauthorizedAccessException){return "0";}}
    public static string? Extract(string source,int pixels=256)=>ExtractAsync(source,pixels).GetAwaiter().GetResult();
    public static async Task<string?> ExtractAsync(string source,int pixels=256)
    {
        pixels=Math.Clamp(pixels,32,512);_ = Worker.Value;
        var completion=new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        await Work.Writer.WriteAsync(()=>{try{completion.SetResult(ExtractOnSta(source,pixels));}catch(Exception error){System.Diagnostics.Trace.WriteLine("[Cedro Icons] "+error.Message);completion.SetResult(null);}}).ConfigureAwait(false);
        return await completion.Task.ConfigureAwait(false);
    }
    private static string? ExtractOnSta(string source,int pixels)
    {
        ReadDescriptor(source);string output=CachedPath(source,pixels);if(File.Exists(output))return output;
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        // An explicit Shell-link resource must win over Windows stale image cache.
        using var bitmap=ReadShortcutFallback(source,pixels)??ReadImage(source,pixels)??ReadSystemFallback(source);
        if(bitmap==null){System.Diagnostics.Trace.WriteLine("[Cedro Icons] Shell source unavailable: "+source);return null;}
        // A single worker serializes extraction and never publishes a partial PNG.
        string temporary=output+".tmp";try{bitmap.Save(temporary,ImageFormat.Png);File.Move(temporary,output,true);}finally{if(File.Exists(temporary))File.Delete(temporary);}
        return output;
    }
    private static void ReadDescriptor(string source)
    {
        long stamp=Stamp(source);if(Descriptors.TryGetValue(source,out var old)&&old.Stamp==stamp)return;
        string path="";int index=0;
        if(Path.GetExtension(source).Equals(".lnk",StringComparison.OrdinalIgnoreCase)&&File.Exists(source))
        {
            object? link=null;
            try{link=new ShellLink();((IPersistFile)link).Load(source,0);var text=new StringBuilder(1024);((IShellLink)link).GetIconLocation(text,text.Capacity,out index);path=text.ToString();if(string.IsNullOrWhiteSpace(path)){((IShellLink)link).GetPath(text,text.Capacity,IntPtr.Zero,4);path=text.ToString();index=0;}path=Environment.ExpandEnvironmentVariables(path.Trim('"'));if(path.Length>0&&!Path.IsPathRooted(path))path=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!,path));}
            catch(Exception error) when(error is COMException or IOException or ArgumentException){System.Diagnostics.Trace.WriteLine("[Cedro Icons] Shortcut metadata: "+error.Message);}
            finally{if(link!=null&&Marshal.IsComObject(link))Marshal.FinalReleaseComObject(link);}
        }
        Descriptors[source]=new(stamp,path,index);
    }
    private static Bitmap? ReadShortcutFallback(string source,int pixels)
    {
        if(!Descriptors.TryGetValue(source,out var descriptor)||!File.Exists(descriptor.IconPath))return null;
        var icons=new IntPtr[1];var ids=new int[1];int count=User32Icon.PrivateExtractIcons(descriptor.IconPath,descriptor.Index,pixels,pixels,icons,ids,1,0);
        if(count<=0||icons[0]==IntPtr.Zero)return null;
        try{using var icon=Icon.FromHandle(icons[0]);return icon.ToBitmap();}finally{User32Icon.DestroyIcon(icons[0]);}
    }
    private static Bitmap? ReadImage(string source,int pixels)
    {
        IShellImageFactory? factory=null;IntPtr bitmap=IntPtr.Zero;
        try{var iid=typeof(IShellImageFactory).GUID;if(SHCreateItemFromParsingName(source,IntPtr.Zero,in iid,out factory)!=0||factory==null)return null;
            if(factory.GetImage(new Size(pixels,pixels),5,out bitmap)!=0||bitmap==IntPtr.Zero)return null;return CopyBitmap(bitmap);}
        catch(COMException){return null;}finally{if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);if(factory!=null)Marshal.FinalReleaseComObject(factory);}
    }
    private static unsafe Bitmap? CopyBitmap(IntPtr handle)
    {
        if(GetObject(handle,Marshal.SizeOf<NativeBitmap>(),out var native)==0 ||
           native.Width<=0 || native.Height<=0) return null;
        int width=native.Width, height=native.Height;
        int row = checked(width * 4);
        int length = checked(row * height);
        var info=new BitmapInfo{Size=40,Width=width,Height=-height,Planes=1,BitCount=32};
        var result=new Bitmap(width,height,PixelFormat.Format32bppPArgb);
        bool success = false;
        try
        {
            var data = result.LockBits(new Rectangle(0,0,width,height),
                ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
            try
            {
                // The new 32bpp bitmap and the top-down DIB have identical row layouts.
                if(data.Stride != row || data.Scan0 == IntPtr.Zero) return null;
                var dc=GetDC(IntPtr.Zero);
                if(dc==IntPtr.Zero) return null;
                try { if(GetDIBits(dc,handle,0,(uint)height,data.Scan0,ref info,0)!=height) return null; }
                finally { ReleaseDC(IntPtr.Zero,dc); }
                var bytes=new Span<byte>(data.Scan0.ToPointer(),length);
                bool alpha=false;
                for(int i=3;i<bytes.Length;i+=4) if(bytes[i]!=0){alpha=true;break;}
                if(!alpha) for(int i=3;i<bytes.Length;i+=4) bytes[i]=255;
            }
            finally { result.UnlockBits(data); }
            success = true;
            return result;
        }
        finally { if(!success) result.Dispose(); }
    }
    private static Bitmap? ReadSystemFallback(string source)
    {
        var info=new SHFILEINFO();if(Shell32.SHGetFileInfoW(source,0,ref info,Marshal.SizeOf<SHFILEINFO>(),0x100)==IntPtr.Zero||info.hIcon==IntPtr.Zero)return null;
        try{using var icon=Icon.FromHandle(info.hIcon);return icon.ToBitmap();}finally{User32Icon.DestroyIcon(info.hIcon);}
    }
    [ComImport,Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]private interface IShellImageFactory{[PreserveSig]int GetImage(Size size,uint flags,out IntPtr bitmap);}
    [ComImport,Guid("00021401-0000-0000-C000-000000000046")]private class ShellLink { }
    [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]private interface IShellLink
    {
        [PreserveSig]int GetPath([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int size,IntPtr data,uint flags);
        [PreserveSig]int GetIDList(out IntPtr list);[PreserveSig]int SetIDList(IntPtr list);
        [PreserveSig]int GetDescription([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder text,int size);[PreserveSig]int SetDescription([MarshalAs(UnmanagedType.LPWStr)]string text);
        [PreserveSig]int GetWorkingDirectory([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder text,int size);[PreserveSig]int SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)]string text);
        [PreserveSig]int GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder text,int size);[PreserveSig]int SetArguments([MarshalAs(UnmanagedType.LPWStr)]string text);
        [PreserveSig]int GetHotkey(out short key);[PreserveSig]int SetHotkey(short key);[PreserveSig]int GetShowCmd(out int command);[PreserveSig]int SetShowCmd(int command);
        [PreserveSig]int GetIconLocation([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int size,out int index);[PreserveSig]int SetIconLocation([MarshalAs(UnmanagedType.LPWStr)]string path,int index);
    }
    [StructLayout(LayoutKind.Sequential)]private struct NativeBitmap{public int Type,Width,Height,WidthBytes;public ushort Planes,BitsPixel;public IntPtr Bits;}
    [StructLayout(LayoutKind.Sequential)]private struct BitmapInfo{public uint Size;public int Width,Height;public ushort Planes,BitCount;public uint Compression,ImageSize;public int XPels,YPels;public uint ColorsUsed,ColorsImportant,Color;}
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]private static extern int SHCreateItemFromParsingName(string path,IntPtr context,in Guid iid,[MarshalAs(UnmanagedType.Interface)]out IShellImageFactory? factory);
    [DllImport("gdi32.dll")]private static extern bool DeleteObject(IntPtr bitmap);
    [DllImport("gdi32.dll",EntryPoint="GetObjectW")]private static extern int GetObject(IntPtr bitmap,int size,out NativeBitmap value);
    [DllImport("gdi32.dll")]private static extern int GetDIBits(IntPtr dc,IntPtr bitmap,uint start,uint lines,IntPtr bytes,ref BitmapInfo info,uint usage);
    [DllImport("user32.dll")]private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")]private static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
}