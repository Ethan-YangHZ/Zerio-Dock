using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using CedroModernDock.Core.Application;
using CedroModernDock.Infrastructure.Windows.Adapters;
using CedroModernDock.ViewModels;
namespace CedroModernDock.Views;
public partial class MainWindow
{
    private void ShowDropFeedback(string text)
    {
        UpdateStatus(text);
        // Dock feedback must not create a floating text window above the icons.
        ToolTip.SetIsOpen(this,false);ToolTip.SetTip(this,null);
    }
    private bool _externalDrag;
    private string? _dropSignature;
    private DroppedApplication[] _dropApplications=Array.Empty<DroppedApplication>();
    private void InitializeExternalDrop()
    {
        DragDrop.SetAllowDrop(this,true);
        AddHandler(DragDrop.DragOverEvent,OnExternalDragOver);
        AddHandler(DragDrop.DragLeaveEvent,(_,_)=>EndExternalDrag());
        AddHandler(DragDrop.DropEvent,OnExternalDrop);
    }
    private bool ReadApplications(DragEventArgs e)
    {
        var paths=e.DataTransfer.TryGetFiles()?.Select(f=>f.TryGetLocalPath()).Where(p=>p!=null).Cast<string>().ToArray()??Array.Empty<string>();
        string signature=string.Join("\n",paths);
        if(signature==_dropSignature)return _dropApplications.Length>0;
        _dropSignature=signature;_dropApplications=Array.Empty<DroppedApplication>();
        try{if(paths.Length>0)_dropApplications=paths.Select(ApplicationDropResolver.Resolve).ToArray();}
        catch(Exception error){ShowDropFeedback(error.Message);}
        return _dropApplications.Length>0;
    }
    private int? DropInsertion(Point point,out Point marker)
    {
        marker=default;
        if(DataContext is not MainWindowViewModel vm)return null;
        foreach(var name in new[]{"PinnedItems","FolderItems"})
        {
            var pinned=this.FindControl<ItemsControl>(name)!;
            var origin=pinned.TranslatePoint(default,this)??default;
            var region=new Rect(origin,new Size(Math.Max(12,pinned.Bounds.Width),Math.Max(12,pinned.Bounds.Height))).Inflate(10);
            if(!region.Contains(point))continue;
            var buttons=pinned.GetVisualDescendants().OfType<Button>().Where(b=>b.DataContext is DockItemViewModel).ToArray();
            foreach(var button in buttons)
            {
                var p=button.TranslatePoint(default,this)??default;
                if((vm.IsVerticalDock?point.Y:point.X)<(vm.IsVerticalDock?p.Y+button.Bounds.Height/2:p.X+button.Bounds.Width/2))
                {marker=p;return vm.Items.IndexOf((DockItemViewModel)button.DataContext!);}
            }
            marker=vm.IsVerticalDock?new(origin.X,origin.Y+pinned.Bounds.Height):new(origin.X+pinned.Bounds.Width,origin.Y);
            return buttons.LastOrDefault()?.DataContext is DockItemViewModel last?vm.Items.IndexOf(last)+1:vm.Items.Count;
        }
        return null;
    }
    private void OnExternalDragOver(object? sender,DragEventArgs e)
    {
        _externalDrag=true;ResetWave();if(_autoConfigured)StartSlide(true);
        bool valid=ReadApplications(e)&&DropInsertion(e.GetPosition(this),out _)!=null;
        e.DragEffects=valid?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;
        var line=this.FindControl<Border>("DropMarker")!;
        line.IsVisible=valid;
        if(valid&&DataContext is MainWindowViewModel vm)
        {
            DropInsertion(e.GetPosition(this),out var point);
            line.Width=vm.IsVerticalDock?vm.IconsSize+8:3;line.Height=vm.IsVerticalDock?3:vm.IconsSize+8;
            line.RenderTransform=new TranslateTransform(point.X,point.Y);
        }
    }
    private void OnExternalDrop(object? sender,DragEventArgs e)=>CompleteApplicationDrop(e,e.GetPosition(this));
    private Point ProjectEdgeDrop(DragEventArgs e)
    {
        if(_edgeTrigger==null)return new Point(double.NaN,double.NaN);
        var screenPoint=_edgeTrigger.PointToScreen(e.GetPosition(_edgeTrigger));
        // During the slide the two-pixel sensor can remain the OLE target.
        // Project its release to the stable Dock layout; the pinned bounds
        // check still rejects the running-app section.
        var pinned=this.FindControl<ItemsControl>("PinnedItems")!;
        var origin=pinned.TranslatePoint(default,this)??default;
        var projected=DockAutoHideGeometry.ProjectDrop(
            (screenPoint.X-_visibleAnchor.X)/RenderScaling,(screenPoint.Y-_visibleAnchor.Y)/RenderScaling,
            origin.X,origin.Y,pinned.Bounds.Width,pinned.Bounds.Height,_triggerEdge,(DataContext as MainWindowViewModel)?.IsVerticalDock==true);
        return new Point(projected.X,projected.Y);
    }
    private void OnEdgeApplicationDrop(DragEventArgs e)=>CompleteApplicationDrop(e,ProjectEdgeDrop(e));
    private async void CompleteApplicationDrop(DragEventArgs e,Point point)
    {
        try
        {
            var index=DropInsertion(point,out _);
            if(index==null||!ReadApplications(e)||_appServices==null||DataContext is not MainWindowViewModel vm){e.DragEffects=DragDropEffects.None;return;}
            var applications=_dropApplications.ToArray();e.Handled=true;e.DragEffects=DragDropEffects.Copy;
            var identities=await _appServices.WindowPreviewService.PreparePinningIdentitiesAsync(_appServices.DockService,applications.SelectMany(app=>new[]{app.Executable,app.LaunchPath}));
            if(_dockClosed)return;
            string? Identity(string? path)=>path!=null&&identities.TryGetValue(path,out var identity)?identity:path;
            index=Math.Clamp(index.Value,0,vm.Items.Count);
            foreach(var app in applications)
            {
                var models=_appServices.DockService.GetItems();
                int modelIndex=index<vm.Items.Count?models.IndexOf(vm.Items[index.Value].Item):models.Count;
                bool added=new DockPinningService(_appServices.DockService,Identity).PinApplication(app.LaunchPath,app.Executable,app.Label,modelIndex);
                if(added){vm.UpdateDockUI(identities);index++;}else ShowDropFeedback("该程序已固定。");
            }
            vm.RequestRunningApplicationsRefresh();
            SettingsWindow.RefreshExternalDockItems();e.DragEffects=DragDropEffects.Copy;
        }
        catch(Exception error){ShowDropFeedback(error.Message);e.DragEffects=DragDropEffects.None;}
        finally{e.Handled=true;EndExternalDrag();}
    }
    private void UpdateLaunchpadDockDrag(PixelPoint? screenPoint)
    {
        if(screenPoint==null){EndExternalDrag();return;}
        if(_dockClosed)return;
        if(!_externalDrag)
        {
            _externalDrag=true;ResetWave();HidePreview();
            if(_autoConfigured)StartSlide(true);
        }
        var point=this.PointToClient(screenPoint.Value);
        var line=this.FindControl<Border>("DropMarker")!;
        line.IsVisible=DropInsertion(point,out var marker)!=null;
        if(line.IsVisible && DataContext is MainWindowViewModel vm)
        {
            line.Width=vm.IsVerticalDock?vm.IconsSize+8:3;line.Height=vm.IsVerticalDock?3:vm.IconsSize+8;
            line.RenderTransform=new TranslateTransform(marker.X,marker.Y);
        }
    }
    private async Task<bool> PinLaunchpadDropAsync(CedroModernDock.Core.Models.DockFolderItemModel source,PixelPoint screenPoint)
    {
        try
        {
            if(_appServices==null||_dockClosed||DataContext is not MainWindowViewModel vm||
                _appServices.DockService.GetDock().Launchpad?.Entries.Contains(source)!=true)return false;
            var index=DropInsertion(this.PointToClient(screenPoint),out _);
            if(index==null)return false;
            var identities=await _appServices.WindowPreviewService.PreparePinningIdentitiesAsync(
                _appServices.DockService,CedroModernDock.Core.Application.ApplicationIdentity.Inputs(source));
            if(_dockClosed||_appServices.DockService.GetDock().Launchpad?.Entries.Contains(source)!=true)return false;
            string? Identity(string? path)=>path!=null&&identities.TryGetValue(path,out var identity)?identity:path;
            int slot=Math.Clamp(index.Value,0,vm.Items.Count);
            var models=_appServices.DockService.GetItems();
            int modelSlot=slot<vm.Items.Count?models.IndexOf(vm.Items[slot].Item):models.Count;
            bool added=new DockPinningService(_appServices.DockService,Identity).PinLaunchpadEntry(source,modelSlot);
            if(added){vm.UpdateDockUI(identities);vm.RequestRunningApplicationsRefresh();SettingsWindow.RefreshExternalDockItems();}
            else ShowDropFeedback("该项目已固定。");
            return added;
        }
        catch(Exception error){ShowDropFeedback(error.Message);return false;}
        finally{EndExternalDrag();}
    }
    private void EndExternalDrag(){_externalDrag=false;_dropSignature=null;_dropApplications=Array.Empty<DroppedApplication>();this.FindControl<Border>("DropMarker")!.IsVisible=false;ScheduleAutoHide();}
}
