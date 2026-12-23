using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
namespace CedroModernDock.Infrastructure.Windows.Adapters;

/// <summary>Rename the literal desktop source; shortcut targets and non-desktop files stay intact.</summary>
public sealed class DesktopEntryRenameService(LaunchpadService launchpad,IEnumerable<string>? desktopRoots=null)
{
    // Rename and recycle share the same direct-desktop source eligibility rules.
    private readonly DesktopEntryDeletionService _sources=new(desktopRoots);
    public string? ResolvePath(DockFolderItemModel item)=>_sources.ResolvePath(item);
    public string EditableName(DockFolderItemModel item)=>ResolvePath(item) is {} path&&File.Exists(path)?Path.GetFileNameWithoutExtension(path):item.Label;
    public bool Rename(DockFolderItemModel item,string name)
    {
        if(item.Path==LaunchpadService.SettingsPath)throw new InvalidOperationException("设置项目不能重命名。");
        name=name.Trim();if(name.Length is 0 or >255)throw new ArgumentException("请输入有效的名称。");
        string? source=ResolvePath(item);
        if(source==null)
        {
            if(item.DesktopSourcePath!=null)throw new IOException("桌面来源已变化或不可访问，请刷新后重试。");
            return launchpad.Rename(item,name);
        }
        if(name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name.EndsWith('.')||name.EndsWith(' ')||name is "." or "..")
            throw new ArgumentException("名称不能包含路径或 Windows 不支持的字符，也不能以句点结尾。");
        string stem=name.Split('.')[0].ToUpperInvariant();
        if(stem is "CON" or "PRN" or "AUX" or "NUL"||stem.Length==4&&(stem.StartsWith("COM")||stem.StartsWith("LPT"))&&"123456789¹²³".Contains(stem[3]))
            throw new ArgumentException("该名称是 Windows 保留名称，请换一个名称。");
        bool directory=Directory.Exists(source);string extension=directory?"":Path.GetExtension(source);
        string fileName=extension.Length>0&&!name.EndsWith(extension,StringComparison.OrdinalIgnoreCase)?name+extension:name;
        if(fileName.Length>255)throw new ArgumentException("文件名过长。");
        string destination=Path.Combine(Path.GetDirectoryName(source)!,fileName);
        bool shortcut=extension.Equals(".lnk",StringComparison.OrdinalIgnoreCase)||extension.Equals(".url",StringComparison.OrdinalIgnoreCase);
        string label=shortcut?Path.GetFileNameWithoutExtension(destination):fileName;
        if(source==destination)return launchpad.Rename(item,label,destination);
        if(!string.Equals(source,destination,StringComparison.OrdinalIgnoreCase)&&(File.Exists(destination)||Directory.Exists(destination)))throw new IOException("已存在同名项目，请使用其他名称。");
        if(directory)Directory.Move(source,destination);else File.Move(source,destination);
        try{return launchpad.Rename(item,label,destination);}
        catch(Exception saveError)
        {
            try{if(directory)Directory.Move(destination,source);else File.Move(destination,source);}
            catch(Exception rollbackError){throw new AggregateException("配置保存失败，文件回退也未完成，请刷新桌面后重试。",saveError,rollbackError);}
            throw;
        }
    }
}
