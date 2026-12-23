namespace CedroModernDock.Core.Application;

public sealed record RuntimeProcessInfo(uint Id, uint ParentId, string Path, long Created);

/// <summary>Only a live, older, product-verified ancestor can supply a runtime alias.</summary>
public static class RuntimeProcessIdentity
{
    public static string? Resolve(uint processId, IReadOnlyDictionary<uint,RuntimeProcessInfo> processes,
        Func<string,string,bool> sameProduct)
    {
        if (!processes.TryGetValue(processId, out var child)) return null;
        string result = child.Path;
        var visited = new HashSet<uint>{child.Id};
        for (int depth=0; depth<6; depth++)
        {
            if (!processes.TryGetValue(child.ParentId, out var parent) || !visited.Add(parent.Id)
                || child.Created<=0 || parent.Created<=0 || parent.Created>child.Created) break;
            if (IsBroker(parent.Path) || !sameProduct(parent.Path, child.Path)) break;
            result=parent.Path; child=parent;
        }
        return result;
    }
    private static bool IsBroker(string path) => new[]{"explorer.exe","cmd.exe","powershell.exe","pwsh.exe","rundll32.exe","msiexec.exe","Update.exe","ApplicationFrameHost.exe"}
        .Contains(System.IO.Path.GetFileName(path),StringComparer.OrdinalIgnoreCase);
}