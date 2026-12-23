using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CedroModernDock.Core.Application;
using CedroModernDock.ViewModels;
namespace CedroModernDock.Views;
public partial class MainWindow
{
    private StreamWriter? _interactionLog;
    private Action<string,object>? _interactionSink;
    private readonly object _interactionLogGate=new();
    private DateTime _interactionLogDeadline;
    private int _interactionLogLines,_layoutCommitSerial;
    private DockVisibilityState? _lastLoggedVisibility;
    private void InitializeInteractionDiagnostics()
    {
        var appData=Environment.GetEnvironmentVariable("APPDATA")??Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var request=Path.Combine(appData,"CedroModernDock","interaction-trace.request");
        if(!File.Exists(request))return;
        try
        {
            var path=Path.GetFullPath(File.ReadAllText(request).Trim());File.Delete(request);
            _interactionLog=new StreamWriter(path,false){AutoFlush=true};_interactionLogDeadline=DateTime.UtcNow.AddMinutes(2);
            _interactionSink=(name,values)=>
            {
                lock(_interactionLogGate)
                {
                    if(_interactionLog==null)return;
                    if(DateTime.UtcNow>_interactionLogDeadline||++_interactionLogLines>3000){StopInteractionDiagnostics();return;}
                    _interactionLog.WriteLine(JsonSerializer.Serialize(new{time=DateTime.UtcNow,name,values}));
                }
            };
            DockInteractionDiagnostics.Sink=_interactionSink;
            PositionChanged+=OnDiagnosticPositionChanged;
            Closed+=(_,_)=>StopInteractionDiagnostics();
        }
        catch{StopInteractionDiagnostics();}
    }
    private void StopInteractionDiagnostics()
    {
        lock(_interactionLogGate)
        {
            if(ReferenceEquals(DockInteractionDiagnostics.Sink,_interactionSink))DockInteractionDiagnostics.Sink=null;
            _interactionLog?.Dispose();_interactionLog=null;
        }
        PositionChanged-=OnDiagnosticPositionChanged;
    }
    private void OnDiagnosticPositionChanged(object? sender,PixelPointEventArgs args)
    {
        if(_lastLoggedVisibility==VisibilityState)return;_lastLoggedVisibility=VisibilityState;TraceDockLayout("autohide.state");
    }
    private void TraceDockLayout(string name)
    {
        DockInteractionDiagnostics.Write(name,()=>
        {
            var icons=this.GetVisualDescendants().OfType<Button>().Where(b=>b.IsEffectivelyVisible)
                .Select(b=>
                {
                    var visual=(Visual?)b.GetVisualDescendants().OfType<Grid>().FirstOrDefault(g=>g.Name=="WindowCard")??b;
                    var r=new Rect(visual.Bounds.Size).TransformToAABB(visual.TransformToVisual(this)!.Value);
                    string key=b.DataContext switch{MinimizedWindowViewModel w=>"window:"+w.Handle.ToInt64(),RunningAppViewModel a=>"app:"+a.WindowIdentity,DockItemViewModel a=>"pin:"+a.WindowIdentity,_=>b.Name??"control"};
                    return new{key,section=b.FindAncestorOfType<ItemsControl>()?.Name,x=r.X,y=r.Y,width=r.Width,height=r.Height};
                }).ToArray();
            var bar=this.FindControl<Border>("DockSurface")?.Bounds??default;
            return new{commit=_layoutCommitSerial,generation=_dockMorphGeneration,autoHide=VisibilityState.ToString(),progress=_autoController.Progress,count=icons.Length,bar=new{bar.X,bar.Y,bar.Width,bar.Height},icons};
        });
    }
}
