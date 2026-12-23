namespace CedroModernDock.Core.Application;
public sealed record WindowsModuleDefinition(string Id,string Label,string LocalizationKey);
public static class WindowsModuleCatalog
{
    public const string EntryPrefix="cedro://windows-module/";
    public static IReadOnlyList<WindowsModuleDefinition> All {get;}=Array.AsReadOnly(new[]{
        new WindowsModuleDefinition("start","Start Menu","windowsModule.startMenu"),
        new WindowsModuleDefinition("mypc","My Computer","windowsModule.myComputer"),
        new WindowsModuleDefinition("trash","Recycle Bin","windowsModule.recycleBin"),
        new WindowsModuleDefinition("ctrlpnl","Control Panel","windowsModule.controlPanel"),
        new WindowsModuleDefinition("pconfig","Settings","windowsModule.settings")});
    public static WindowsModuleDefinition Get(string id)=>All.FirstOrDefault(m=>string.Equals(m.Id,id,StringComparison.OrdinalIgnoreCase))??throw new ArgumentException("不支持的 Windows 模块。");
    public static string EntryPath(string id)=>EntryPrefix+Get(id).Id;
    public static string? FromEntryPath(string? path)=>path!=null&&path.StartsWith(EntryPrefix,StringComparison.OrdinalIgnoreCase)?
        All.FirstOrDefault(m=>string.Equals(m.Id,path[EntryPrefix.Length..],StringComparison.OrdinalIgnoreCase))?.Id:null;
}
