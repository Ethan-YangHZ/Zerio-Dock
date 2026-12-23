using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ApplicationIdentity = CedroModernDock.Core.Application.ApplicationIdentity;

namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>Conservative identity for verified launchers and versioned application payloads.
/// Launch paths, arguments, shortcut icons and persisted models are never changed.</summary>
public sealed class TrustedLauncherIdentity
{
    private readonly object _gate = new();
    private readonly Dictionary<string, (FileStamp Launcher, FileStamp Payload, bool Trusted)> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly record struct FileStamp(long Length, DateTime Modified);

    public string? Resolve(string? path)
    {
        if(string.IsNullOrWhiteSpace(path))return path;
        string normalized=ApplicationIdentity.Normalize(path);
        try
        {
            if(!Path.GetExtension(normalized).Equals(".exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(normalized))return normalized;
            var directory=new DirectoryInfo(Path.GetDirectoryName(normalized)!);
            string filename=Path.GetFileName(normalized);
            if (ResolveSlot(normalized, directory, filename) is { } launcher) return launcher;
            // Squirrel shortcuts may point at a prior app-x.y.z payload. Both
            // signed payloads must agree; Update.exe itself is never the app key.
            if(directory.Name.StartsWith("app-",StringComparison.OrdinalIgnoreCase)&&directory.Parent is {} installation
                &&File.Exists(Path.Combine(installation.FullName,"Update.exe")))
            {
                var versions=installation.EnumerateDirectories("app-*").Take(64)
                    .Where(d=>Version.TryParse(d.Name[4..],out _)).OrderByDescending(d=>Version.Parse(d.Name[4..]));
                foreach(var version in versions)
                {
                    string candidate=Path.Combine(version.FullName,filename);
                    if(ApplicationIdentity.Matches(candidate,normalized))return normalized;
                    if(File.Exists(candidate)&&TrustedPair(candidate,normalized,"app-1.0"))return candidate;
                }
            }
            var ancestor=directory.Parent;
            for(int depth=0;depth<3&&ancestor?.Parent!=null;depth++,ancestor=ancestor.Parent)
            {
                string relative=Path.GetRelativePath(ancestor.FullName,directory.FullName);
                string exact=Path.Combine(ancestor.FullName,filename);
                if(File.Exists(exact)&&TrustedPair(exact,normalized,relative))return exact;
                // Different executable names are allowed only with explicit
                // launcher role and matching signed product, never a label match.
                if(!relative.Split(new[]{'\\','/'},StringSplitOptions.RemoveEmptyEntries).All(CedroModernDock.Core.Application.LauncherIdentityPolicy.IsDeploymentDirectory))continue;
                var candidates=ancestor.EnumerateFiles("*.exe").Take(32).Select(file=>file.FullName)
                    .Where(candidate=>!ApplicationIdentity.Matches(candidate,exact)&&TrustedPair(candidate,normalized,relative)).Take(2).ToArray();
                if(candidates.Length==1)return candidates[0];
                if(candidates.Length>1)return normalized; // Ambiguous launcher relationship.
            }
            return normalized;
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or CryptographicException or System.ComponentModel.Win32Exception)
        { Debug.WriteLine(error);return normalized; }
    }
    // Some updaters leave the desktop shortcut in the previous boot slot.
    // Use the installation's own launch manifest, never a label or icon hash.
    private string? ResolveSlot(string path, DirectoryInfo bin, string name)
    {
        const string entry = "runtime-launcher.exe";
        if (!bin.Name.Equals("bin", StringComparison.OrdinalIgnoreCase) ||
            bin.Parent is not { Parent: { Parent: { } root } slots } slot ||
            !slots.Name.Equals("slots", StringComparison.OrdinalIgnoreCase) ||
            !(name.Equals(entry, StringComparison.OrdinalIgnoreCase) || name.EndsWith("-ui.exe", StringComparison.OrdinalIgnoreCase)))
            return null;

        var manifest = new FileInfo(Path.Combine(root.FullName, "config", "slot-pointer.json"));
        if (!manifest.Exists || manifest.Length > 16384) return null;
        try
        {
            using var file = manifest.OpenRead();
            using var json = System.Text.Json.JsonDocument.Parse(file);
            if (json.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object ||
                !json.RootElement.TryGetProperty("launch", out var launch) ||
                launch.ValueKind != System.Text.Json.JsonValueKind.Array || launch.GetArrayLength() is 0 or > 16)
                return null;
            var names = launch.EnumerateArray().Where(e => e.ValueKind == System.Text.Json.JsonValueKind.String)
                .Select(e => e.GetString()!).ToArray();
            if (names.Length != launch.GetArrayLength() || !names.Contains(slot.Name, StringComparer.OrdinalIgnoreCase) ||
                names.Any(n => n.Length == 0 || n is "." or ".." || n.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '_'))))
                return null;
            var active = new DirectoryInfo(Path.Combine(slots.FullName, names[0], "bin"));
            string launcher = Path.Combine(active.FullName, entry);
            if (!File.Exists(launcher)) return null;
            if (name.EndsWith("-ui.exe", StringComparison.OrdinalIgnoreCase))
            {
                var clients = active.EnumerateFiles("*-ui.exe").Take(2).ToArray();
                if (clients.Length != 1 || !clients[0].Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return null;
            }
            if (ApplicationIdentity.Matches(launcher, path)) return launcher;
            return TrustedPair(launcher, path, "slots", slotPair: true) ? launcher : null;
        }
        catch (System.Text.Json.JsonException) { return null; }
    }

    public bool IsVerifiedRuntimeParent(string launcher,string payload) => TrustedPair(launcher,payload,"",runtimeParent:true);
    private bool TrustedPair(string launcher,string payload,string relativeDirectory,bool runtimeParent=false,bool slotPair=false)
    {
        var first=new FileInfo(launcher);var second=new FileInfo(payload);
        if(!first.Exists||!second.Exists)return false;
        var firstStamp=new FileStamp(first.Length,first.LastWriteTimeUtc);
        var secondStamp=new FileStamp(second.Length,second.LastWriteTimeUtc);
        string key=launcher+"\0"+payload+"\0"+relativeDirectory+"\0"+runtimeParent+"|"+slotPair;
        lock(_gate)
            if(_cache.TryGetValue(key,out var cached)&&cached.Launcher==firstStamp&&cached.Payload==secondStamp)return cached.Trusted;
        bool trusted=SameSignedProduct(launcher,payload,relativeDirectory,runtimeParent,slotPair);
        first.Refresh();second.Refresh();
        if(!first.Exists||!second.Exists||new FileStamp(first.Length,first.LastWriteTimeUtc)!=firstStamp
            ||new FileStamp(second.Length,second.LastWriteTimeUtc)!=secondStamp)return false;
        lock(_gate){if(_cache.Count>=256)_cache.Clear();_cache[key]=(firstStamp,secondStamp,trusted);}
        return trusted;
    }
    private static bool SameSignedProduct(string launcher,string payload,string relativeDirectory,bool runtimeParent,bool slotPair)
    {
        var first=FileVersionInfo.GetVersionInfo(launcher);var second=FileVersionInfo.GetVersionInfo(payload);
        bool related=slotPair
            ? !string.IsNullOrWhiteSpace(first.CompanyName) && !string.IsNullOrWhiteSpace(first.ProductName)
                && string.Equals(first.CompanyName,second.CompanyName,StringComparison.OrdinalIgnoreCase)
                && string.Equals(first.ProductName,second.ProductName,StringComparison.OrdinalIgnoreCase)
            : runtimeParent
            ? CedroModernDock.Core.Application.LauncherIdentityPolicy.IsRelatedRuntimeProduct(first.CompanyName,first.ProductName,first.OriginalFilename,first.FileVersion,second.CompanyName,second.ProductName,second.OriginalFilename,second.FileVersion,SameInstallation(launcher,payload))
            : CedroModernDock.Core.Application.LauncherIdentityPolicy.IsRelatedProduct(first.CompanyName,first.ProductName,Path.GetFileName(launcher),second.CompanyName,second.ProductName,Path.GetFileName(payload),relativeDirectory);
        if(!related)return false;
        if(!VerifySignature(launcher)||!VerifySignature(payload))return false;
        // The loader API does not read Authenticode certificates embedded in PE files.
#pragma warning disable SYSLIB0057
        using var firstCertificate=X509Certificate.CreateFromSignedFile(launcher);
        using var secondCertificate=X509Certificate.CreateFromSignedFile(payload);
#pragma warning restore SYSLIB0057
        return firstCertificate.GetCertHashString()==secondCertificate.GetCertHashString();
    }
    private static bool SameInstallation(string launcher,string payload)
    {
        string? root=Path.GetDirectoryName(launcher);
        if(root==null||Directory.GetParent(root)==null)return false;
        string relative=Path.GetRelativePath(root,payload);
        var segments=relative.Split(new[]{'\\','/'},StringSplitOptions.RemoveEmptyEntries);
        return !Path.IsPathRooted(relative)&&segments.Length is >0 and <=7&&!segments.Contains("..");
    }
    private static bool VerifySignature(string path)
    {
        var file=new TrustFile{Size=(uint)Marshal.SizeOf<TrustFile>(),Path=path};
        IntPtr memory=Marshal.AllocHGlobal(Marshal.SizeOf<TrustFile>());
        try
        {
            Marshal.StructureToPtr(file,memory,false);
            var data=new TrustData{Size=(uint)Marshal.SizeOf<TrustData>(),UI=2,Choice=1,File=memory,
                ProviderFlags=0x1000|0x10}; // No UI, no network retrieval or revocation scan.
            var action=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
            return WinVerifyTrust(new IntPtr(-1),ref action,ref data)==0;
        }
        finally{Marshal.DestroyStructure<TrustFile>(memory);Marshal.FreeHGlobal(memory);}
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    private struct TrustFile{public uint Size;[MarshalAs(UnmanagedType.LPWStr)]public string Path;public IntPtr Handle,KnownSubject;}
    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;public IntPtr Policy,Sip;public uint UI,Revocation,Choice;
        public IntPtr File;public uint StateAction;public IntPtr State,Url;public uint ProviderFlags,UIContext;public IntPtr SignatureSettings;
    }
    [DllImport("wintrust.dll",ExactSpelling=true)]private static extern int WinVerifyTrust(IntPtr hwnd,ref Guid action,ref TrustData data);
}
