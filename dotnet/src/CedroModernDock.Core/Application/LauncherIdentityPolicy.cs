namespace CedroModernDock.Core.Application;

/// <summary>Generic deployment evidence; contains no application names or install paths.</summary>
public static class LauncherIdentityPolicy
{
    public static bool IsRelatedProduct(string? launcherCompany,string? launcherProduct,string launcherName,
        string? payloadCompany,string? payloadProduct,string payloadName,string relativeDirectory)
    {
        if(string.IsNullOrWhiteSpace(launcherCompany)||string.IsNullOrWhiteSpace(launcherProduct)||string.IsNullOrWhiteSpace(payloadProduct)
            ||!string.Equals(launcherCompany.Trim(),payloadCompany?.Trim(),StringComparison.OrdinalIgnoreCase))return false;
        string first=Product(launcherProduct),second=Product(payloadProduct);
        if(first.Length==0||!string.Equals(first,second,StringComparison.OrdinalIgnoreCase)
            ||new[]{"Electron","Squirrel","Microsoft Windows","Microsoft .NET","Application","Launcher"}.Contains(first,StringComparer.OrdinalIgnoreCase))return false;
        // Explicit launcher metadata is stronger than a particular directory name.
        bool launcherRole=!string.Equals(first,launcherProduct.Trim(),StringComparison.OrdinalIgnoreCase)
            &&string.Equals(second,payloadProduct.Trim(),StringComparison.OrdinalIgnoreCase);
        bool filenameRole=string.Equals(Product(Path.GetFileNameWithoutExtension(launcherName)),Path.GetFileNameWithoutExtension(payloadName),StringComparison.OrdinalIgnoreCase)
            &&!string.Equals(launcherName,payloadName,StringComparison.OrdinalIgnoreCase);
        bool sameName=string.Equals(launcherName,payloadName,StringComparison.OrdinalIgnoreCase);
        var segments=relativeDirectory.Split(new[]{'\\','/'},StringSplitOptions.RemoveEmptyEntries);
        bool deployment=segments.Length is >0 and <=3&&segments.All(IsDeploymentDirectory);
        return launcherRole||filenameRole||sameName&&deployment;
    }
    public static bool IsRelatedRuntimeProduct(string? parentCompany,string? parentProduct,string? parentOriginal,string? parentVersion,
        string? childCompany,string? childProduct,string? childOriginal,string? childVersion,bool sameInstallation=false)
    {
        if(string.IsNullOrWhiteSpace(parentCompany)||string.IsNullOrWhiteSpace(parentProduct)||string.IsNullOrWhiteSpace(parentOriginal)||string.IsNullOrWhiteSpace(parentVersion))return false;
        if(!string.Equals(parentCompany.Trim(),childCompany?.Trim(),StringComparison.OrdinalIgnoreCase)
            ||!string.Equals(parentVersion,childVersion,StringComparison.OrdinalIgnoreCase))return false;
        string product=parentProduct.Trim();
        if(new[]{"Electron","Squirrel","Microsoft Windows","Microsoft .NET","Application","Launcher"}.Contains(product,StringComparer.OrdinalIgnoreCase))return false;
        if(string.Equals(product,childProduct?.Trim(),StringComparison.OrdinalIgnoreCase)
            &&string.Equals(parentOriginal,childOriginal,StringComparison.OrdinalIgnoreCase))return true;
        // A live parent may own a differently named UI helper. Installation,
        // version and Authenticode checks remain mandatory in the native caller.
        string prefix=product+" ";
        if(!sameInstallation||childProduct?.Trim().StartsWith(prefix,StringComparison.OrdinalIgnoreCase)!=true)return false;
        string role=childProduct.Trim()[prefix.Length..];
        return new[]{"Client WebHelper","WebHelper","Web Helper","Helper","Renderer","GPU Process"}.Contains(role,StringComparer.OrdinalIgnoreCase);
    }
    private static string Product(string value)=>System.Text.RegularExpressions.Regex.Replace(value.Trim(),
        @"(?:[\s._-]*(?:launcher|bootstrapper|启动器|启动程序))$","",System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
    public static bool IsDeploymentDirectory(string value)
    {
        if(value.Equals("app",StringComparison.OrdinalIgnoreCase)||value.Equals("current",StringComparison.OrdinalIgnoreCase)
            ||value.Equals("latest",StringComparison.OrdinalIgnoreCase)||value.Equals("bin",StringComparison.OrdinalIgnoreCase)
            ||value.Equals("application",StringComparison.OrdinalIgnoreCase)||value.Equals("versions",StringComparison.OrdinalIgnoreCase)
            ||value.Equals("x64",StringComparison.OrdinalIgnoreCase)||value.Equals("x86",StringComparison.OrdinalIgnoreCase))return true;
        string version=value.StartsWith("app-",StringComparison.OrdinalIgnoreCase)?value[4..]:value.TrimStart('v','V');
        return Version.TryParse(version,out _);
    }
}
