namespace CedroModernDock.Core.Application;

/// <summary>Geometry-driven Genie stages and a continuous cosine-sided window sheet.</summary>
public static class WindowGenieGeometry
{
    public readonly record struct Stage(double Bend,double Pull,double Reveal);
    public readonly record struct Row(double Axis,double Left,double Right,double Texture);
    public sealed record Mesh(Row[] Rows,bool Horizontal,double Reveal);
    private static double Ease(double t)=>(1-Math.Cos(Math.PI*Math.Clamp(t,0,1)))/2;
    private static double Mix(double a,double b,double t)=>a+(b-a)*t;

    private sealed class Profile
    {
        public bool Horizontal,Reverse,Fallback;
        public double SourceStart,TargetStart,SourceLength,TargetLength,SourceCross,SourceWidth,TargetCross,TargetWidth;
        public double Start,End,Progress,Travel,Gap,Reference;
        public Stage Stage;
        public Row Sample(double z)
        {
            double weight=Fallback?Ease(Progress):Stage.Bend*Ease((z-Reference)/Math.Max(1,Math.Truncate(Travel+.5)));
            double left=Mix(SourceCross,TargetCross,weight),right=Mix(SourceCross+SourceWidth,TargetCross+TargetWidth,weight);
            double texture=Math.Clamp((z-Start)/Math.Max(.0001,End-Start),0,1);
            return new(z,left,right,texture);
        }
        public Row ToScreen(Row row)=>Reverse?row with{Axis=-row.Axis,Texture=1-row.Texture}:row;
    }
    private static Profile Build(WindowZoomRect source,WindowZoomRect icon,double progress,DockEdge edge)
    {
        bool horizontal=edge is DockEdge.Top or DockEdge.Bottom,reverse=edge is DockEdge.Top or DockEdge.Left;
        double s=horizontal?source.Y:source.X,h=Math.Max(1,horizontal?source.Height:source.Width);
        double d=horizontal?icon.Y:icon.X,k=Math.Max(1,horizontal?icon.Height:icon.Width);
        var p=new Profile{Horizontal=horizontal,Reverse=reverse,SourceStart=reverse?-s-h:s,TargetStart=reverse?-d-k:d,
            SourceLength=h,TargetLength=k,SourceCross=horizontal?source.X:source.Y,SourceWidth=Math.Max(1,horizontal?source.Width:source.Height),
            TargetCross=horizontal?icon.X:icon.Y,TargetWidth=Math.Max(1,horizontal?icon.Width:icon.Height),Progress=Math.Clamp(progress,0,1)};
        p.Travel=Math.Max(h,p.TargetStart-p.SourceStart);p.Gap=Math.Min(0,p.TargetStart-p.SourceStart-h);
        // An intersecting target first shifts the reference by its signed gap.
        // Only sub-pixel/degenerate phase weights need the bounded fallback.
        p.Fallback=50*Math.Floor(Math.Log(1+p.Travel/2))<=0;
        double a=p.TargetCross-p.SourceCross,b=p.TargetCross+p.TargetWidth-p.SourceCross-p.SourceWidth;
        double t1=50*Math.Floor(Math.Log(1+Math.Max((Math.Abs(a)+Math.Abs(b))/16,Math.Abs(p.Gap))));
        double t2=50*Math.Floor(Math.Log(1+Math.Abs(p.Travel)/2));
        double overlap=p.Fallback||t2<=0?0:t2/Math.PI*Math.Acos(Math.Clamp(1-2*Math.Abs(p.Travel-h)/p.Travel,-1,1));
        double delay=Math.Max(t1-overlap,0),span=Math.Max(t1,overlap),clock=p.Progress*(t2+delay);
        double bend=p.Fallback?Ease(p.Progress):span<=0?1:Ease(clock/span);
        double pull=p.Fallback?Ease(p.Progress):t2<=0?Ease(p.Progress):Ease((clock-delay)/t2);
        double reveal=p.Fallback?Ease(p.Progress):p.Travel<=h?(pull>=1?1:0):Math.Clamp((p.Travel*pull-h)/(p.Travel-h),0,1);
        p.Stage=new(bend,pull,reveal);
        p.Reference=p.SourceStart+p.Gap*bend;p.Start=p.Reference+p.Travel*pull;
        if(p.Fallback)p.End=p.Start+Mix(h,k,pull);
        else
        {
            // Clamp the leading edge at the Dock and retain a bounded terminal
            // strip inside the icon. UVs span the resulting continuous sheet.
            double tail=Math.Clamp((p.Travel*pull-(p.Travel-h))/h,0,1);
            p.End=(pull<=0?p.Start+h:Math.Min(p.Start+h,p.TargetStart))+k*tail;
        }
        if(p.Progress<=0){p.Start=p.SourceStart;p.End=p.Start+h;}
        if(p.Progress>=1){p.Start=p.TargetStart;p.End=p.Start+k;}
        return p;
    }
    public static Stage Phases(WindowZoomRect source,WindowZoomRect icon,double progress,DockEdge edge)
        =>Build(source,icon,progress,edge).Stage;

    public static WindowZoomRect[] Frame(WindowZoomRect source,WindowZoomRect icon,double progress,DockEdge edge,int count=96)
    {
        count=Math.Clamp(count,1,192);var p=Build(source,icon,progress,edge);var rows=new Row[count+1];
        for(int i=0;i<=count;i++)rows[i]=p.ToScreen(p.Sample(Mix(p.Start,p.End,(double)i/count)));
        if(p.Reverse)Array.Reverse(rows);
        var result=new WindowZoomRect[count];
        for(int i=0;i<count;i++)
        {
            int axis=(int)Math.Round(rows[i].Axis),end=(int)Math.Round(rows[i+1].Axis);
            int left=(int)Math.Round((rows[i].Left+rows[i+1].Left)/2),right=(int)Math.Round((rows[i].Right+rows[i+1].Right)/2);
            result[i]=p.Horizontal?new(left,axis,Math.Max(1,right-left),Math.Max(0,end-axis)):new(axis,left,Math.Max(0,end-axis),Math.Max(1,right-left));
        }
        return result;
    }
    public static Mesh CreateMesh(WindowZoomRect source,WindowZoomRect icon,double progress,DockEdge edge)
    {
        var p=Build(source,icon,progress,edge);var rows=new List<Row>{p.Sample(p.Start)};int work=0;
        void Split(Row a,Row b)
        {
            double length=b.Axis-a.Axis;if(++work>64||length<8)return;
            var mid=p.Sample((a.Axis+b.Axis)/2);
            if(length<128&&Math.Abs((a.Left+b.Left)/2-mid.Left)<.6&&Math.Abs((a.Right+b.Right)/2-mid.Right)<.6)return;
            Split(a,mid);rows.Add(mid);Split(mid,b);
        }
        var end=p.Sample(p.End);Split(rows[0],end);rows.Add(end);
        var mapped=rows.Select(p.ToScreen).ToArray();if(p.Reverse)Array.Reverse(mapped);
        return new(mapped,p.Horizontal,p.Stage.Reveal);
    }
}