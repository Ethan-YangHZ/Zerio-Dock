using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using CedroModernDock.Core.Application;
using CedroModernDock.Infrastructure.Windows.Native;
namespace CedroModernDock.Views;
public partial class MainWindow
{
    private Window? _edgeTrigger;
    private ScreenBounds[] _triggerRegions=Array.Empty<ScreenBounds>();
    private string? _sensorSignature;
    private void UpdateEdgeSensor()
    {
        _edgeAvailable=_triggerRegions.Length>0;
        if(!_edgeAvailable)
        { _edgeTrigger?.Hide();UpdateStatus("所在边缘与其他显示器相连，Dock 保持显示；可更换位置。");return; }
        if(_edgeTrigger==null)
        {
            _edgeTrigger=new Window{Title="Cedro Dock edge trigger",SystemDecorations=SystemDecorations.None,CanResize=false,
                ShowInTaskbar=false,ShowActivated=false,Topmost=true,Background=Brushes.Transparent,
                Content=new Border{Background=new SolidColorBrush(Color.FromArgb(1,0,0,0))}};
            _edgeTrigger.PointerEntered+=(_,_)=>{_edgePointer=true;RefreshAutoHide();};
            _edgeTrigger.PointerExited+=(_,_)=>{_edgePointer=false;RefreshAutoHide();};
            _edgeTrigger.ScalingChanged+=(_,_)=>{_sensorSignature=null;QueueDockPosition();};
            DragDrop.SetAllowDrop(_edgeTrigger,true);
            _edgeTrigger.AddHandler(DragDrop.DragOverEvent,(_,e)=>{
                _externalDrag=true;bool valid=ReadApplications(e);if(valid)StartSlide(true);
                e.DragEffects=valid&&DropInsertion(ProjectEdgeDrop(e),out var marker)!=null?DragDropEffects.Copy:DragDropEffects.None;
                e.Handled=true;
            });
            _edgeTrigger.AddHandler(DragDrop.DragLeaveEvent,(_,_)=>{_externalDrag=false;RefreshAutoHide();});
            _edgeTrigger.AddHandler(DragDrop.DropEvent,(_,e)=>OnEdgeApplicationDrop(e));
            _edgeTrigger.Opened+=(_,_)=>{
                if(_edgeTrigger.TryGetPlatformHandle() is not {HandleDescriptor:"HWND"} handle)return;
                int flags=User32.GetWindowLongPtr(handle.Handle,Win32Constants.GWL_EXSTYLE).ToInt32();
                User32.SetWindowLongPtr(handle.Handle,Win32Constants.GWL_EXSTYLE,new IntPtr(
                    (flags|Win32Constants.WS_EX_TOOLWINDOW|Win32Constants.WS_EX_NOACTIVATE)&~Win32Constants.WS_EX_APPWINDOW));
            };
        }
        double left=_triggerRegions.Min(r=>r.MinX),top=_triggerRegions.Min(r=>r.MinY);
        double width=_triggerRegions.Max(r=>r.MaxX)-left,height=_triggerRegions.Max(r=>r.MaxY)-top;
        var origin=new PixelPoint((int)left,(int)top);
        _edgeTrigger.Position=origin;
        _edgeTrigger.Width=width/_edgeTrigger.RenderScaling;_edgeTrigger.Height=height/_edgeTrigger.RenderScaling;
        if(RevealBlocked||_shellPopupForeground){_edgeTrigger.Hide();return;}
        if(!_edgeTrigger.IsVisible)_edgeTrigger.Show();
        // Show may initially place the surface above the taskbar work area.
        _edgeTrigger.Position=origin;
        _edgeTrigger.Width=width/_edgeTrigger.RenderScaling;_edgeTrigger.Height=height/_edgeTrigger.RenderScaling;
        if(_edgeTrigger.TryGetPlatformHandle() is not {HandleDescriptor:"HWND"} sensor)return;
        var local=_triggerRegions.Select(r=>new ScreenBounds(r.MinX-left,r.MinY-top,r.Width,r.Height)).ToArray();
        string signature=sensor.Handle+":"+string.Join(";",local.Select(r=>$"{r.MinX},{r.MinY},{r.Width},{r.Height}"));
        if(_sensorSignature==signature)return;
        if(EdgeWindowRegion.Apply(sensor.Handle,local)){_sensorSignature=signature;return;}
        // Do not leave a minimum-sized invisible blocker or a running slide
        // behind when clipping fails. A later topology update can retry safely.
        _edgeTrigger.Hide();_edgeAvailable=false;_autoWake.Stop();_autoController.Reset();
        UpdateStatus("边缘触发不可用，Dock 保持显示。");
    }
}
