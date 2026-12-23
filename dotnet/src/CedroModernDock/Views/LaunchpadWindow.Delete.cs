using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Adapters;

namespace CedroModernDock.Views;

public partial class LaunchpadWindow
{
    private DesktopEntryDeletionService _desktopDeletion=new();
    private readonly HashSet<DockFolderItemModel> _deletingEntries=new();
    private async Task DeleteDesktopEntry(DockFolderItemModel item)
    {
        if(!_deletingEntries.Add(item))return;
        _adding=true;bool recycled=false;
        try
        {
            var source=_desktopDeletion.ResolvePath(item);
            if(source==null){ActionStatus.Text="来源已变化或不属于桌面项目，请刷新后重试。";return;}
            await _desktopDeletion.DeleteAsync(source);recycled=true;
            _launchpad!.RemoveDeletedDesktopPath(source);
            if(_outsideClosed)return;
            Refresh();Changed?.Invoke();ActionStatus.Text="已将桌面项目移至回收站，可在 Windows 回收站中还原。";
        }
        catch(OperationCanceledException){ActionStatus.Text="已取消删除，保留原项目。";}
        catch(Exception error){ActionStatus.Text=(recycled?"文件已移至回收站，启动台列表保存失败：":"删除未完成：")+error.Message;}
        finally{_deletingEntries.Remove(item);_adding=_deletingEntries.Count>0;}
    }
}
