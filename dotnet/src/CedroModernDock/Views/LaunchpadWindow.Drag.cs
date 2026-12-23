using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.ViewModels;

namespace CedroModernDock.Views;

public partial class LaunchpadWindow
{
    private Point _dragPoint;
    private DispatcherTimer? _dragPageTimer;
    private int _dragPageDirection;

    private void UpdateDragFeedback(Point windowPoint)
    {
        _target=null;
        if(!_dragging||_pressed==null)return;
        var point=this.TranslatePoint(windowPoint,DragLayer)??default;
        Canvas.SetLeft(DragGhost,point.X-DragGhost.Width/2);Canvas.SetTop(DragGhost,point.Y-DragGhost.Height/2);
        DragIcon.Source=_pressed.Icon;DragFallback.IsVisible=_pressed.Icon==null;DragGhost.IsVisible=true;
        foreach(var items in new[]{EntryGrid,OtherGrid})
        if(items.ItemsPanelRoot is UniformGrid panel && items.ItemCount>0&&panel.Bounds.Width>0&&panel.Bounds.Height>0)
        {
            var local=this.TranslatePoint(windowPoint,panel)??new Point(-1,-1);
            if(new Rect(panel.Bounds.Size).Contains(local)&&_visible.Length>0)
            {
                int column=Math.Clamp((int)(local.X*panel.Columns/panel.Bounds.Width),0,panel.Columns-1);
                int row=Math.Clamp((int)(local.Y*panel.Rows/panel.Bounds.Height),0,panel.Rows-1);
                // Empty slots at the end of the list mean insert after its final entry.
                _target=items.Items[Math.Min(row*panel.Columns+column,items.ItemCount-1)] as DockItemViewModel;
                break;
            }
        }
        foreach(var button in BrowserItems.GetVisualDescendants().OfType<Button>())
        {
            button.Opacity=ReferenceEquals(button.DataContext,_pressed)?.35:1;
            button.Classes.Set("dropTarget",ReferenceEquals(button.DataContext,_target)&&!ReferenceEquals(_target,_pressed));
        }
    }

    private void UpdateDragPageHover(Point windowPoint)
    {
        int direction=DragPageDirection(windowPoint);
        DragPreviousHint.IsVisible=direction<0;DragNextHint.IsVisible=direction>0;
        var origin=EntryScroll.TranslatePoint(default,DragLayer)??default;
        double middle=origin.X+EntryScroll.Bounds.Width/2;
        Canvas.SetLeft(DragPreviousHint,middle-32);Canvas.SetTop(DragPreviousHint,origin.Y);
        Canvas.SetLeft(DragNextHint,middle-32);Canvas.SetTop(DragNextHint,origin.Y+EntryScroll.Bounds.Height-36);
        if(direction==_dragPageDirection)return;
        _dragPageDirection=direction;_dragPageTimer?.Stop();
        if(direction==0)return;
        if(_dragPageTimer==null)
        {
            _dragPageTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(60)};
            _dragPageTimer.Tick+=(_,_)=>
            {
                if(!_dragging||_pressed==null){_dragPageTimer.Stop();return;}
                if(DragPageDirection(_dragPoint)==_dragPageDirection&&_dragPageDirection!=0)
                {
                    EntryScroll.Offset=new Vector(0,Math.Clamp(EntryScroll.Offset.Y+_dragPageDirection*24,0,Math.Max(0,EntryScroll.Extent.Height-EntryScroll.Viewport.Height)));
                    EntryScroll.UpdateLayout();UpdateDragFeedback(_dragPoint);UpdateDragPageHover(_dragPoint);
                }
                else{_dragPageTimer.Stop();_dragPageDirection=0;}
            };
        }
        _dragPageTimer.Start();
    }
    private int DragPageDirection(Point point)
    {
        if(!_dragging||_pressed==null)return 0;
        var origin=EntryScroll.TranslatePoint(default,this)??default;
        if(point.X<origin.X-8||point.X>origin.X+EntryScroll.Bounds.Width+8)return 0;
        if(EntryScroll.Offset.Y>0&&point.Y>=origin.Y-24&&point.Y<=origin.Y+48)return -1;
        if(EntryScroll.Offset.Y<EntryScroll.Extent.Height-EntryScroll.Viewport.Height-1&&point.Y>=origin.Y+EntryScroll.Bounds.Height-48&&point.Y<=origin.Y+EntryScroll.Bounds.Height+24)return 1;
        return 0;
    }
}
