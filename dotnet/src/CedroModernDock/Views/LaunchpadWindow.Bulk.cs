using ApplicationIdentity = CedroModernDock.Core.Application.ApplicationIdentity;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
namespace CedroModernDock.Views;
public partial class LaunchpadWindow
{
    private readonly LaunchpadSelection _selection=new();
    private bool _bulkMode,_selectionGesture;
    private void OnManage(object? sender,RoutedEventArgs e){_bulkMode=!_bulkMode;if(!_bulkMode)_selection.Clear();ResetGesture();Refresh();}
    private void UpdateSelection()
    {
        if(_launchpad==null)return;_selection.Reconcile(_launchpad.Model.Entries);
        foreach(var vm in _cache.Values){vm.SelectionVisible=_bulkMode;vm.IsSelected=vm.Item is DockFolderItemModel entry&&entry.EntryId!=null&&_selection.Selected.Contains(entry.EntryId);}
        BulkToolbar.IsVisible=_bulkMode;SelectionCount.Text=$"已选择 {_selection.Selected.Count} 项";
        ManageButton.Content=_bulkMode?"完成管理":"批量管理";
        RestoreHiddenButton.IsVisible=_launchpad.Model.ExcludedPaths.Count>0;
    }
    private void SelectEntry(DockItemViewModel vm,bool control=true,bool shift=false)
    {
        if(vm.Item is not DockFolderItemModel{EntryId:not null} entry)return;
        _bulkMode=true;_selection.Select(entry.EntryId,DirectoryEntries(out _),control,shift);UpdateSelection();UpdateBrowser();
    }
    private void OnSelectAll(object? sender,RoutedEventArgs e){_selection.SelectAll(DirectoryEntries(out _));UpdateSelection();}
    private void OnClearSelection(object? sender,RoutedEventArgs e){_selection.Clear();UpdateSelection();}
    private void OnBulkRemove(object? sender,RoutedEventArgs e)
    {
        try{int count=_launchpad!.RemoveMany(_selection.Selected);_selection.Clear();Refresh();ActionStatus.Text=$"已移除 {count} 项；真实文件未删除。";Changed?.Invoke();}
        catch(Exception error){ActionStatus.Text="移除未保存，记录已恢复："+error.Message;}
    }
    private async void OnBulkPin(object? sender,RoutedEventArgs e)
    {
        int added=0,duplicate=0,unsupported=0;var failures=new List<string>();
        var entries=_launchpad!.Model.Entries.Where(entry=>entry.EntryId!=null&&_selection.Selected.Contains(entry.EntryId)).ToArray();
        var button=sender as Button;if(button!=null)button.IsEnabled=false;
        try
        {
            var identities=await _services!.WindowPreviewService.PreparePinningIdentitiesAsync(_services.DockService,entries.SelectMany(ApplicationIdentity.Inputs));
            string? Identity(string? path)=>path!=null&&identities.TryGetValue(path,out var identity)?identity:path;
            foreach(var entry in entries.Where(_launchpad.Model.Entries.Contains))
            {
                var executable=ApplicationIdentity.Executable(entry);if(executable==null){unsupported++;continue;}
                try{if(new DockPinningService(_services.DockService,Identity).PinApplication(entry.Path,executable,entry.Label,_services.DockService.GetItems().Count))added++;else duplicate++;}
                catch(Exception error){failures.Add(entry.Label+"："+error.Message);}
            }
            Changed?.Invoke();ActionStatus.Text=$"固定 {added} 项，已固定 {duplicate} 项，不支持 {unsupported} 项，失败 {failures.Count} 项。"+string.Join("；",failures.Take(3));
        }
        catch(Exception error){ActionStatus.Text="固定未完成："+error.Message;}
        finally{if(button!=null)button.IsEnabled=true;}
    }
    private void OnOrganize(object? sender,RoutedEventArgs e)
    {
        void Group(int index){try{_byName=false;_manualOrder=true;SortButton.Content="按名称排列";_launchpad!.GroupSelected(_selection.Selected,index);Refresh();ActionStatus.Text="选中项目已按原顺序连续排列。";}catch(Exception error){ActionStatus.Text=error.Message;}}
        var first=new MenuItem{Header="集中到首个选中项目的位置"};first.Click+=(_,_)=>Group(_launchpad!.Model.Entries.FindIndex(e=>e.EntryId!=null&&_selection.Selected.Contains(e.EntryId)));
        var page=new MenuItem{Header="移动到列表开头"};page.Click+=(_,_)=>Group(0);
        var end=new MenuItem{Header="移动到全部项目末尾"};end.Click+=(_,_)=>Group(_launchpad!.Model.Entries.Count);
        BrowserMenu(first,page,end).Open((Control)sender!);
    }
    private void OnRestoreHidden(object? sender,RoutedEventArgs e)
    {
        try{int count=_launchpad!.RestoreExcluded();Changed?.Invoke();Refresh();ActionStatus.Text=$"已恢复 {count} 个排除记录，正在重新同步桌面。";}
        catch(Exception error){ActionStatus.Text=error.Message;}
    }
}
