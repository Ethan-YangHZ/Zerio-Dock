namespace CedroModernDock.Core.Application;
public enum DockEdge { Top, Bottom, Left, Right }
public static class DockAutoHideGeometry
{
    public static ScreenBounds Intersection(ScreenBounds first,ScreenBounds second)
    {
        double left=Math.Max(first.MinX,second.MinX),top=Math.Max(first.MinY,second.MinY);
        return new(left,top,Math.Max(0,Math.Min(first.MaxX,second.MaxX)-left),Math.Max(0,Math.Min(first.MaxY,second.MaxY)-top));
    }
    public static (double X,double Y) ClampVisible(double x,double y,double width,double height,ScreenBounds screen)
        =>(Math.Clamp(x,screen.MinX,screen.MinX+Math.Max(0,screen.Width-width)),
           Math.Clamp(y,screen.MinY,screen.MinY+Math.Max(0,screen.Height-height)));
    public static (double X,double Y) Interpolate(double visibleX,double visibleY,double hiddenX,double hiddenY,double progress)
        =>(hiddenX+(visibleX-hiddenX)*Math.Clamp(progress,0,1),hiddenY+(visibleY-hiddenY)*Math.Clamp(progress,0,1));
    public static double ProgressAt(double x,double y,double visibleX,double visibleY,double hiddenX,double hiddenY,DockEdge edge)
    {
        double distance=edge is DockEdge.Top or DockEdge.Bottom?visibleY-hiddenY:visibleX-hiddenX;
        return distance==0?1:Math.Clamp((edge is DockEdge.Top or DockEdge.Bottom?y-hiddenY:x-hiddenX)/distance,0,1);
    }
    public static bool Contains(IEnumerable<ScreenBounds> regions,double x,double y)
        =>regions.Any(r=>x>=r.MinX && x<r.MaxX && y>=r.MinY && y<r.MaxY);
    public static ScreenBounds[] TriggerSegments(ScreenBounds area,ScreenBounds dock,DockEdge edge,bool wholeEdge,IEnumerable<ScreenBounds> screens,double thickness=3)
    {
        if(area.Width<=0 || area.Height<=0)return Array.Empty<ScreenBounds>();
        thickness=Math.Clamp(thickness,1,80);
        bool vertical=edge is DockEdge.Left or DockEdge.Right;
        double min=vertical?area.MinY:area.MinX,max=vertical?area.MaxY:area.MaxX;
        double length=wholeEdge?max-min:Math.Min(vertical?dock.Height:dock.Width,max-min);
        double start=wholeEdge?min:Math.Clamp(vertical?dock.MinY:dock.MinX,min,max-length);
        var spans=new List<(double Start,double End)>{(start,start+length)};
        foreach(var other in screens)
        {
            bool touches=edge switch{
                DockEdge.Top=>other.MinY<area.MinY && other.MaxY>=area.MinY,
                DockEdge.Bottom=>other.MaxY>area.MaxY && other.MinY<=area.MaxY,
                DockEdge.Left=>other.MinX<area.MinX && other.MaxX>=area.MinX,
                _=>other.MaxX>area.MaxX && other.MinX<=area.MaxX};
            if(!touches)continue;
            double from=vertical?other.MinY:other.MinX,to=vertical?other.MaxY:other.MaxX;
            var remaining=new List<(double Start,double End)>();
            foreach(var span in spans)
            {
                if(to<=span.Start || from>=span.End){remaining.Add(span);continue;}
                if(from>span.Start)remaining.Add((span.Start,Math.Min(from,span.End)));
                if(to<span.End)remaining.Add((Math.Max(to,span.Start),span.End));
            }
            spans=remaining;
        }
        return spans.Where(s=>s.End>s.Start).Select(s=>edge switch{
            DockEdge.Top=>new ScreenBounds(s.Start,area.MinY,s.End-s.Start,Math.Min(thickness,area.Height)),
            DockEdge.Bottom=>new ScreenBounds(s.Start,area.MaxY-Math.Min(thickness,area.Height),s.End-s.Start,Math.Min(thickness,area.Height)),
            DockEdge.Left=>new ScreenBounds(area.MinX,s.Start,Math.Min(thickness,area.Width),s.End-s.Start),
            _=>new ScreenBounds(area.MaxX-Math.Min(thickness,area.Width),s.Start,Math.Min(thickness,area.Width),s.End-s.Start)}).ToArray();
    }
    // Clamp only the depth axis to the fixed section; retain the real insertion axis.
    public static (double X,double Y) ProjectDrop(double x,double y,double left,double top,double width,double height,DockEdge edge,bool vertical)
        =>vertical
            ?(left+width/2,edge switch{DockEdge.Top=>top,DockEdge.Bottom=>top+Math.Max(0,height-1),_=>y})
            :(edge switch{DockEdge.Left=>left,DockEdge.Right=>left+Math.Max(0,width-1),_=>x},top+height/2);
    public static DockEdge Nearest(double x,double y,double width,double height,ScreenBounds area,bool vertical)
        =>vertical?(x+width/2<area.MinX+area.Width/2?DockEdge.Left:DockEdge.Right)
            :(y+height/2<area.MinY+area.Height/2?DockEdge.Top:DockEdge.Bottom);
    public static (double X,double Y) Hidden(double x,double y,double width,double height,ScreenBounds area,DockEdge edge)
        =>edge switch{
            DockEdge.Top=>(x,area.MinY-height-2),DockEdge.Bottom=>(x,area.MinY+area.Height+2),
            DockEdge.Left=>(area.MinX-width-2,y),_=>(area.MinX+area.Width+2,y)};
}