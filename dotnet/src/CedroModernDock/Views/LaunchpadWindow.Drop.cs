using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using CedroModernDock.Infrastructure.Windows.Adapters;
using CedroModernDock.ViewModels;
namespace CedroModernDock.Views;
public partial class LaunchpadWindow
{
    private bool _externalDrop;
    private readonly List<string> _dropErrors=new();
    private Button? _dropTarget;
    private string? _externalSignature;
    private DroppedApplication[] _applications=Array.Empty<DroppedApplication>();
    private void InitializeExternalDrop()
    {
        DragDrop.SetAllowDrop(this,true);
        AddHandler(DragDrop.DragOverEvent,OnExternalOver);
        AddHandler(DragDrop.DragLeaveEvent,(_,_)=>ResetExternalDrop());
        AddHandler(DragDrop.DropEvent,OnApplicationDrop);
    }
    private bool ReadExternalFiles(DragEventArgs e)
    {
        var paths=e.DataTransfer.TryGetFiles()?.Select(i=>i.TryGetLocalPath()).Where(p=>p!=null).Cast<string>().ToArray()??Array.Empty<string>();
        var signature=string.Join("\n",paths);
        if(signature==_externalSignature)return _applications.Length>0;
        _externalSignature=signature;_applications=Array.Empty<DroppedApplication>();_dropErrors.Clear();
        var applications=new List<DroppedApplication>();
        foreach(var path in paths.Distinct(StringComparer.OrdinalIgnoreCase)){try{applications.Add(ApplicationDropResolver.Resolve(path));}catch(Exception error){_dropErrors.Add(Path.GetFileName(path)+"："+error.Message);}}
        _applications=applications.ToArray();
        return _applications.Length>0;
    }
    private void OnExternalOver(object? sender,DragEventArgs e)
    {
        _externalDrop=true;_outsideDismiss.Stop();
        var point=e.GetPosition(DirectoryGroups);
        bool valid=ReadExternalFiles(e)&&new Rect(EntryScroll.Bounds.Size).Contains(e.GetPosition(EntryScroll));
        e.DragEffects=valid?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;
        var hit=DirectoryGroups.InputHitTest(point) as Visual;
        var button=hit as Button??hit?.FindAncestorOfType<Button>();
        if(ReferenceEquals(button,_dropTarget))return;
        ClearDropTarget();
        if(valid&&button?.DataContext is DockItemViewModel){_dropTarget=button;button.BorderBrush=new SolidColorBrush(Color.Parse("#4D9EFF"));button.BorderThickness=new Thickness(2);}
    }
    private void OnApplicationDrop(object? sender,DragEventArgs e)
    {
        try
        {
            if(_launchpad==null||!ReadExternalFiles(e)||!new Rect(EntryScroll.Bounds.Size).Contains(e.GetPosition(EntryScroll))){e.DragEffects=DragDropEffects.None;return;}
            int index=_dropTarget?.DataContext is DockItemViewModel item?_launchpad.Model.Entries.IndexOf((CedroModernDock.Core.Models.DockFolderItemModel)item.Item):_launchpad.Model.Entries.Count;
            var result=_launchpad.AddMany(_applications.Select(app=>new CedroModernDock.Core.Application.LaunchpadAddition(app.Label,app.LaunchPath,app.Executable)).ToArray(),index);
            ActionStatus.Text=$"添加 {result.Added} 项，重复 {result.Duplicates} 项，不支持或失败 {_dropErrors.Count} 项。"+string.Join("；",_dropErrors.Take(3));
            Changed?.Invoke();Refresh();Avalonia.Threading.Dispatcher.UIThread.Post(()=>{if(IsVisible&&!_outsideClosed)Activate();});e.DragEffects=DragDropEffects.Copy;
        }
        catch(Exception error){EmptyText.Text=error.Message;EmptyText.IsVisible=true;e.DragEffects=DragDropEffects.None;}
        finally{e.Handled=true;ResetExternalDrop();}
    }
    private void ClearDropTarget(){if(_dropTarget!=null){_dropTarget.ClearValue(Button.BorderBrushProperty);_dropTarget.ClearValue(Button.BorderThicknessProperty);_dropTarget=null;}}
    private void ResetExternalDrop(){_externalDrop=false;_externalSignature=null;_applications=Array.Empty<DroppedApplication>();ClearDropTarget();ResumeOutsideDismiss();}
}
