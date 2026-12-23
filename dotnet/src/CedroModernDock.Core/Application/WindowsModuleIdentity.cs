namespace CedroModernDock.Core.Application;
public static class WindowsModuleIdentity
{
    public const string FolderPrefix="shell-folder:";
    public static string? ForModule(string module)=>module switch
    {
        "pconfig"=>ShellApplicationIdentityMap.Key("windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel"),
        "mypc"=>FolderPrefix+"::{20D04FE0-3AEA-1069-A2D8-08002B30309D}",
        "trash"=>FolderPrefix+"::{645FF040-5081-101B-9F08-00AA002F954E}",
        "ctrlpnl"=>FolderPrefix+"::{26EE0668-A00A-44D7-9371-BEB064C98683}",
        _=>null
    };
    public static string? ForFolder(string path)
    {
        // Exact namespace only. Ordinary Explorer folders keep their own application identity.
        if(string.Equals(path,"::{21EC2020-3AEA-1069-A2DD-08002B30309D}",StringComparison.OrdinalIgnoreCase))return ForModule("ctrlpnl");
        return new[]{"mypc","trash","ctrlpnl"}.Select(ForModule).FirstOrDefault(key=>string.Equals(key,FolderPrefix+path,StringComparison.OrdinalIgnoreCase));
    }
}
