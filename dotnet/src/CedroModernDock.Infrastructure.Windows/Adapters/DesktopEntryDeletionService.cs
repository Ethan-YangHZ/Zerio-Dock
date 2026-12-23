using ApplicationIdentity = CedroModernDock.Core.Application.ApplicationIdentity;
using CedroModernDock.Core.Models;
using Microsoft.VisualBasic.FileIO;

namespace CedroModernDock.Infrastructure.Windows.Adapters;

/// <summary>Recycle only the literal top-level desktop source. ApplicationPath is never deleted.</summary>
public sealed class DesktopEntryDeletionService
{
    private readonly string[] _roots;
    private readonly Action<string,bool> _recycle;
    public DesktopEntryDeletionService(IEnumerable<string>? desktopRoots=null,Action<string,bool>? recycle=null)
    {
        _roots=(desktopRoots??new[]{Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)})
            .Where(path=>!string.IsNullOrWhiteSpace(path)).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        _recycle=recycle??Recycle;
    }
    public string? ResolvePath(DockFolderItemModel item)
    {
        string source=item.DesktopSourcePath??item.Path;
        if(!ApplicationIdentity.Matches(source,item.Path)||!IsDesktopPath(source))return null;
        try
        {
            string path=Path.GetFullPath(source);
            var attributes=File.GetAttributes(path);
            if((attributes&(FileAttributes.Hidden|FileAttributes.System))!=0||
                (attributes&(FileAttributes.Directory|FileAttributes.ReparsePoint))==(FileAttributes.Directory|FileAttributes.ReparsePoint))return null;
            return path;
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){return null;}
    }
    private bool IsDesktopPath(string path)
    {
        if(!Path.IsPathFullyQualified(path))return false;
        try{return _roots.Any(root=>ApplicationIdentity.Matches(Path.GetDirectoryName(Path.GetFullPath(path)),root));}
        catch(Exception error) when(error is ArgumentException or NotSupportedException){return false;}
    }
    public Task DeleteAsync(string path)
    {
        var completion=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // Shell recycling can display native error/cancel UI and expects a finite STA operation.
        var worker=new Thread(()=>
        {
            try
            {
                if(ResolvePath(new DockFolderItemModel("",path)) is not {} source)
                    throw new IOException("来源已变化或不是可删除的桌面项目，请刷新后重试。");
                _recycle(source,Directory.Exists(source));
                if(File.Exists(source)||Directory.Exists(source))throw new IOException("文件仍然存在，未从启动台移除。");
                completion.TrySetResult();
            }
            catch(Exception error){completion.TrySetException(error);}
        }){IsBackground=true,Name="Zerio Dock desktop recycle"};
        worker.SetApartmentState(ApartmentState.STA);worker.Start();
        return completion.Task;
    }
    private static void Recycle(string path,bool directory)
    {
        if(directory)FileSystem.DeleteDirectory(path,UIOption.OnlyErrorDialogs,RecycleOption.SendToRecycleBin,UICancelOption.ThrowException);
        else FileSystem.DeleteFile(path,UIOption.OnlyErrorDialogs,RecycleOption.SendToRecycleBin,UICancelOption.ThrowException);
    }
}
