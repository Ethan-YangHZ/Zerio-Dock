namespace CedroModernDock.Infrastructure.Windows.Persistence;
using System.Security.Cryptography;
using System.Text.Json;
/// <summary>Disposable image pixels keyed by persistent item identity, never the source of pin/order truth.</summary>
public sealed class PersistentIconStore(string directory)
{
    private sealed record Entry(string Source,long Stamp,int Pixels,string Epoch,string Hash);
    private readonly object _gate=new();
    private string Epoch {get {try{return File.Exists(Path.Combine(directory,".generation"))?File.ReadAllText(Path.Combine(directory,".generation")):"0";}catch(IOException){return "0";}}}
    private string Image(Guid id,int pixels)=>Path.Combine(directory,id.ToString("N")+"-"+Math.Clamp(pixels,32,512)+".png");
    private static long Stamp(string source){try{return File.Exists(source)?new FileInfo(source).Length^File.GetLastWriteTimeUtc(source).Ticks:Directory.Exists(source)?Directory.GetLastWriteTimeUtc(source).Ticks:0;}catch(IOException){return 0;}catch(UnauthorizedAccessException){return 0;}}
    public string? Find(Guid id,string source,int pixels=256)
    {
        if(id==Guid.Empty)return null;
        lock(_gate)try
        {
            string image=Image(id,pixels);if(!File.Exists(image+".json")||!File.Exists(image))return null;
            var entry=JsonSerializer.Deserialize<Entry>(File.ReadAllText(image+".json"));
            long stamp=Stamp(source);
            if(entry==null||!string.Equals(source,entry.Source,StringComparison.OrdinalIgnoreCase)||entry.Pixels!=Math.Clamp(pixels,32,512)||entry.Epoch!=Epoch||(stamp!=0&&entry.Stamp!=stamp))return null;
            if(new FileInfo(image).Length>8_000_000)return null;
            using var input=File.OpenRead(image);
            return Convert.ToHexString(SHA256.HashData(input))==entry.Hash?image:null;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException){return null;}
    }
    public void Store(Guid id,string source,int pixels,string imagePath)
    {
        if(id==Guid.Empty||!File.Exists(imagePath))return;
        lock(_gate)
        {
            if(new FileInfo(imagePath).Length>8_000_000)throw new InvalidDataException("Icon exceeds cache budget.");
            byte[] bytes=File.ReadAllBytes(imagePath);
            if(bytes.Length<8||!bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))throw new InvalidDataException("Expected PNG icon.");
            Directory.CreateDirectory(directory);string image=Image(id,pixels);
            var entry=new Entry(source,Stamp(source),Math.Clamp(pixels,32,512),Epoch,Convert.ToHexString(SHA256.HashData(bytes)));
            bool publish=true;
            if(File.Exists(image)&&new FileInfo(image).Length<=8_000_000)
            {using var existing=File.OpenRead(image);publish=Convert.ToHexString(SHA256.HashData(existing))!=entry.Hash;}
            if(publish)AtomicWrite(image,bytes);
            AtomicWrite(image+".json",System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(entry)));
        }
    }
    public void Invalidate(){lock(_gate){Directory.CreateDirectory(directory);AtomicWrite(Path.Combine(directory,".generation"),System.Text.Encoding.ASCII.GetBytes(Guid.NewGuid().ToString("N")));}}
    private static void AtomicWrite(string path,byte[] bytes)
    {
        string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllBytes(temporary,bytes);File.Move(temporary,path,true);}finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
}