using Avalonia.Media.Imaging;
using SkiaSharp;
namespace CedroModernDock.ViewModels;
public static class WebsiteIconStore
{
    public static Bitmap LoadPreview(string path)
    {
        if(new FileInfo(path).Length>16*1024*1024)throw new IOException("图标文件不能超过 16 MB。");
        SKImageInfo info;
        using var stream=File.OpenRead(path);
        using(var codec=SKCodec.Create(stream))
        {
            if(codec==null||codec.Info.Width<1||codec.Info.Height<1||codec.Info.Width>8192||codec.Info.Height>8192||(long)codec.Info.Width*codec.Info.Height>32_000_000)
                throw new IOException("请选择有效的 PNG、JPG 或 ICO 图标（最大 8192 像素）。");
            info=codec.Info;
        }
        // Codec inspection owns its stream, so decode from a separate one.
        using var input=File.OpenRead(path);
        return info.Width>=info.Height?Bitmap.DecodeToWidth(input,256):Bitmap.DecodeToHeight(input,256);
    }
    public static string Save(Bitmap preview,string? directory=null)
    {
        directory??=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"CedroModernDock","custom-icons","web");
        Directory.CreateDirectory(directory);
        string path=Path.Combine(directory,Guid.NewGuid().ToString("N")+".png");
        try{preview.Save(path);return path;}catch{if(File.Exists(path))File.Delete(path);throw;}
    }
    public static bool IsWebsite(string path)=>Uri.TryCreate(path,UriKind.Absolute,out var uri)&&uri.Scheme is "http" or "https";
}
