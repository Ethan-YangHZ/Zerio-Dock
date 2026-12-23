using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using CedroModernDock.Infrastructure.Windows.Native;
namespace CedroModernDock.Tests;
public class V4ShellIconTests
{
    [Fact]public void RealShortcutCustomIconIsHighResolutionAndRetainsTransparency()
    {
        var root=PrivateRoot();var icon=Path.Combine(root,"custom.ico");WriteIcon(icon,Color.Crimson);
        var shortcut=Path.Combine(root,"custom.lnk");CreateShortcut(shortcut,icon);
        var output=ShellIconExtractor.Extract(shortcut,256);Assert.NotNull(output);
        using var image=new Bitmap(output);Assert.True(image.Width>=128&&image.Height>=128);
        var center=image.GetPixel(image.Width/2,image.Height/2);Assert.True(center.R>center.G+60,$"Expected shortcut red icon; got {center}");
        Assert.True(image.GetPixel(0,0).A<20,"Shell image should preserve transparent corners.");
        Assert.Equal(output,ShellIconExtractor.Extract(shortcut,256));
    }
    [Fact]public void IconResourceChangeInvalidatesCacheWithoutRenamingShortcut()
    {
        var root=PrivateRoot();var icon=Path.Combine(root,"custom.ico");WriteIcon(icon,Color.Crimson);var shortcut=Path.Combine(root,"same.lnk");CreateShortcut(shortcut,icon);
        var first=ShellIconExtractor.Extract(shortcut,128)!;var before=ShellIconExtractor.CachedPath(shortcut,128);
        WriteIcon(icon,Color.RoyalBlue);File.SetLastWriteTimeUtc(icon,DateTime.UtcNow.AddSeconds(2));
        var after=ShellIconExtractor.CachedPath(shortcut,128);Assert.NotEqual(before,after);
        var output=ShellIconExtractor.Extract(shortcut,128);Assert.NotNull(output);Assert.NotEqual(first,output);using(var bitmap=new Bitmap(output)){var center=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);Assert.True(center.B>center.R+60,$"Changed shortcut resource should be blue, got {center}");}
        Assert.NotEqual(ShellIconExtractor.CachedPath(shortcut,128),ShellIconExtractor.CachedPath(shortcut,256));
        Assert.True(File.Exists(shortcut));Assert.True(File.Exists(icon));
    }
    [Fact]public void OrdinaryExecutableAndFileUseTheSameSourceCacheAndNeverNameBasedKeys()
    {
        var exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");Assert.NotNull(ShellIconExtractor.Extract(exe));
        var root=PrivateRoot();var text=Path.Combine(root,"same.txt");File.WriteAllText(text,"private fixture");Assert.NotNull(ShellIconExtractor.Extract(text));
        Assert.NotEqual(ShellIconExtractor.CachedPath(text),ShellIconExtractor.CachedPath(Path.Combine(root,"other","same.txt")));
    }
    [Fact]public void InstalledPackagedCalculatorHasShellImageWithoutAnExecutablePath()
    {
        var source=@"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App";
        var output=ShellIconExtractor.Extract(source,256);Assert.NotNull(output);using var image=new Bitmap(output);Assert.True(image.Width>=64);
    }    [Fact]public void DefaultShortcutTargetModificationChangesCacheKey()
    {
        var root=PrivateRoot();var exe=Path.Combine(root,"private.exe");File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),exe);
        var link=Path.Combine(root,"default.lnk");CreateShortcut(link,"",exe);ShellIconExtractor.Extract(link);
        var before=ShellIconExtractor.CachedPath(link);File.SetLastWriteTimeUtc(exe,DateTime.UtcNow.AddMinutes(1));
        Assert.NotEqual(before,ShellIconExtractor.CachedPath(link));
    }    private static string PrivateRoot(){var path=Path.Combine(Path.GetTempPath(),"cedro-v4-shell-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(path);return path;}
    private static void CreateShortcut(string path,string icon,string? target=null)
    {
        Exception? failure=null;var thread=new Thread(()=>{object? shell=null,link=null;try{shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);link=((dynamic)shell!).CreateShortcut(path);((dynamic)link).TargetPath=target??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");((dynamic)link).IconLocation=icon+",0";((dynamic)link).Save();}catch(Exception error){failure=error;}finally{if(link!=null)Marshal.FinalReleaseComObject(link);if(shell!=null)Marshal.FinalReleaseComObject(shell);}});thread.SetApartmentState(ApartmentState.STA);thread.Start();thread.Join();if(failure!=null)throw failure;
    }
    private static void WriteIcon(string path,Color color)
    {
        using var bitmap=new Bitmap(256,256,PixelFormat.Format32bppArgb);using(var graphics=Graphics.FromImage(bitmap)){graphics.Clear(Color.Transparent);using var brush=new SolidBrush(color);graphics.FillEllipse(brush,24,24,208,208);}
        using var png=new MemoryStream();bitmap.Save(png,ImageFormat.Png);using var output=File.Create(path);using var writer=new BinaryWriter(output);
        writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)1);writer.Write((byte)0);writer.Write((byte)0);writer.Write((byte)0);writer.Write((byte)0);writer.Write((ushort)1);writer.Write((ushort)32);writer.Write((uint)png.Length);writer.Write((uint)22);writer.Write(png.ToArray());
    }
}