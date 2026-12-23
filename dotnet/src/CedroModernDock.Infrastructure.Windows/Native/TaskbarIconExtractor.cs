using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>Uses taskbar relaunch resource and the actual HWND icon before EXE fallback.
/// Bounded messages run off the UI thread. Never reads screen pixels.</summary>
public static class TaskbarIconExtractor
{
    private static readonly object Gate=new();
    private static readonly Dictionary<string,string> Cache=new(StringComparer.Ordinal);
    public static Task<string?> ExtractAsync(IntPtr window,string identity,int pixels=256)=>Task.Run(()=>Extract(window,identity,pixels));
    private static string? Extract(IntPtr window,string identity,int pixels)
    {
        if(window==IntPtr.Zero||!User32.IsWindow(window))return null;
        try
        {
            string? resource=ShellApplicationIds.ReadWindowIconResource(window);
            if (string.IsNullOrWhiteSpace(resource) && FindPinnedShortcut(identity) is { } pinned)
                return ShellIconExtractor.Extract(pinned,pixels);
            if(string.IsNullOrWhiteSpace(resource)&&identity.StartsWith(CedroModernDock.Core.Application.ShellApplicationIdentityMap.AppIdPrefix,StringComparison.OrdinalIgnoreCase))
            {
                string source="shell:AppsFolder\\"+identity[CedroModernDock.Core.Application.ShellApplicationIdentityMap.AppIdPrefix.Length..];
                string? packaged=ShellIconExtractor.Extract(source,pixels);if(packaged!=null)return packaged;
            }
            string fingerprint=window+"|"+identity+"|"+resource+"|"+pixels;
            IntPtr owned=IntPtr.Zero;
            if(!string.IsNullOrWhiteSpace(resource))
            {
                // PathParseIconLocation only shortens the string. Parse once, including the index.
                var text = new StringBuilder(Environment.ExpandEnvironmentVariables(resource));
                int index=PathParseIconLocation(text);
                var resourcePath = text.ToString();
                fingerprint += "|" + File.GetLastWriteTimeUtc(resourcePath).Ticks;
                lock(Gate){if(Cache.TryGetValue(fingerprint,out var saved)&&File.Exists(saved))return saved;}
                var handles=new IntPtr[1];
                if(PrivateExtractIcons(resourcePath,index,pixels,pixels,handles,IntPtr.Zero,1,0)>0)owned=handles[0];
            }
            if(owned==IntPtr.Zero)
            {
                IntPtr borrowed=IntPtr.Zero;
                foreach(int size in new[]{1,2,0})
                {
                    if(SendMessageTimeout(window,0x7F,new IntPtr(size),IntPtr.Zero,2,80,out var icon)!=IntPtr.Zero&&icon!=IntPtr.Zero){borrowed=icon;break;}
                }
                if(borrowed==IntPtr.Zero)borrowed=User32.GetClassLongPtr(window,-14);
                if(borrowed==IntPtr.Zero)borrowed=User32.GetClassLongPtr(window,-34);
                fingerprint+="|"+borrowed;
                lock(Gate){if(Cache.TryGetValue(fingerprint,out var saved)&&File.Exists(saved))return saved;}
                if(borrowed!=IntPtr.Zero)owned=CopyIcon(borrowed);
            }
            if(owned==IntPtr.Zero)return null;
            try
            {
                using var icon=Icon.FromHandle(owned);using var bitmap=icon.ToBitmap();using var stream=new MemoryStream();
                bitmap.Save(stream, ImageFormat.Png);
                var bytes = stream.GetBuffer().AsSpan(0, checked((int)stream.Length));
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                hash.AppendData(Encoding.UTF8.GetBytes(identity));
                hash.AppendData(bytes);
                string key = Convert.ToHexString(hash.GetHashAndReset());
                string root=Environment.GetEnvironmentVariable("APPDATA")??Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string output=Path.Combine(root,"CedroModernDock","iconsCache","taskbar_v1_"+key+".png");
                lock(Gate)
                {
                    if(!File.Exists(output)){Directory.CreateDirectory(Path.GetDirectoryName(output)!);string temporary=output+".tmp";try{File.WriteAllBytes(temporary,bytes);File.Move(temporary,output,true);}finally{if(File.Exists(temporary))File.Delete(temporary);}}
                }
                lock(Gate){if(Cache.Count>=256)Cache.Clear();Cache[fingerprint]=output;}
                return output;
            }
            finally{DestroyIcon(owned);}
        }
        catch(Exception error) when(error is ArgumentException or ExternalException or IOException or UnauthorizedAccessException)
        {System.Diagnostics.Debug.WriteLine(error);return null;}
    }
    private static readonly Dictionary<string,(long Stamp,long Length,ShellApplicationIds.ShortcutInfo Info)> PinnedSources=new(StringComparer.OrdinalIgnoreCase);
    private static string? FindPinnedShortcut(string identity)
    {
        string directory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Microsoft","Internet Explorer","Quick Launch","User Pinned","TaskBar");
        if(!Directory.Exists(directory))return null;
        foreach(var file in new DirectoryInfo(directory).EnumerateFiles("*.lnk").Take(64))
        {
            string path=file.FullName;ShellApplicationIds.ShortcutInfo info;
            lock(Gate)
            {
                if(!PinnedSources.TryGetValue(path,out var cached)||cached.Stamp!=file.LastWriteTimeUtc.Ticks||cached.Length!=file.Length)
                {info=ShellApplicationIds.ReadShortcut(path);if(info.Success)
                    {
                        if(PinnedSources.Count >= 128 && !PinnedSources.ContainsKey(path))
                            PinnedSources.Remove(PinnedSources.Keys.First());
                        PinnedSources[path]=(file.LastWriteTimeUtc.Ticks,file.Length,info);
                    }}
                else info=cached.Info;
            }
            if(info.AppId!=null && CedroModernDock.Core.Application.ApplicationIdentity.Matches(CedroModernDock.Core.Application.ShellApplicationIdentityMap.Key(info.AppId),identity))return path;
            if(info.AppId==null && CedroModernDock.Core.Application.ApplicationIdentity.Matches(info.ExecutablePath,identity))return path;
        }
        return null;
    }    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]private static extern IntPtr SendMessageTimeout(IntPtr window,uint message,IntPtr wParam,IntPtr lParam,uint flags,uint timeout,out IntPtr result);
    [DllImport("user32.dll")]private static extern IntPtr CopyIcon(IntPtr icon);
    [DllImport("user32.dll")]private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll",EntryPoint="PrivateExtractIconsW",CharSet=CharSet.Unicode)]private static extern uint PrivateExtractIcons(string path,int index,int width,int height,[Out]IntPtr[] icons,IntPtr ids,uint count,uint flags);
    [DllImport("shlwapi.dll",EntryPoint="PathParseIconLocationW",CharSet=CharSet.Unicode)]private static extern int PathParseIconLocation(StringBuilder path);
}