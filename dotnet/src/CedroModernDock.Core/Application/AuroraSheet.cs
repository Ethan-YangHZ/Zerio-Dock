using static CedroModernDock.Core.Application.AuroraMotion;
using static CedroModernDock.Core.Application.WindowGenieGeometry;

namespace CedroModernDock.Core.Application;

/// <summary>Dock-facing coordinates keep all four edge orientations reversible.</summary>
public static class AuroraSheet
{
    public static Mesh Build(WindowZoomRect window, WindowZoomRect target, double progress, DockEdge edge, double curvature)
    {
        bool horizontal = edge is DockEdge.Top or DockEdge.Bottom;
        bool reverse = edge is DockEdge.Top or DockEdge.Left;
        (double Start, double Length, double Left, double Width) Project(WindowZoomRect r)
        {
            double start = horizontal ? r.Y : r.X;
            double length = Math.Max(1, horizontal ? r.Height : r.Width);
            return (reverse ? -start - length : start, length, horizontal ? r.X : r.Y,
                Math.Max(1, horizontal ? r.Width : r.Height));
        }
        var src = Project(window);
        var dst = Project(target);
        double t = Math.Clamp(progress, 0, 1);
        double lateral = Math.Abs(dst.Left-src.Left) + Math.Abs(dst.Left+dst.Width-src.Left-src.Width);
        double reach = Math.Max(src.Length, dst.Start-src.Start);
        double gap = dst.Start-src.Start-src.Length;
        // Two overlapping clocks. A window touching the Dock bends before it
        // moves. Distant windows travel while their lower corners converge.
        double bendTime = Math.Max(50, 50 * Math.Log(1 + Math.Max(lateral / 16, -gap)));
        double travelTime = Math.Max(50, 50 * Math.Log(1 + reach / 2));
        double contact = Math.Acos(Math.Clamp(1 - 2 * Math.Max(0, gap) / reach, -1, 1)) / Math.PI;
        double delay = Math.Max(0, bendTime - contact * travelTime);
        double clock = t * (delay + travelTime);
        double bend = Ease(clock / Math.Max(bendTime, contact * travelTime));
        double pull = Ease((clock-delay) / travelTime);
        double origin = src.Start + Math.Min(0, gap) * bend;
        double start = origin + reach * pull;
        double inside = Math.Clamp((reach * pull - Math.Max(0, gap)) / src.Length, 0, 1);
        double end = start + src.Length * (1 - inside) + dst.Length * inside;
        double strength = Math.Clamp(curvature, .5, 1.5);
        Row Sample(double u)
        {
            double axis = start + u * (end - start);
            double z = Math.Clamp((axis-origin)/reach, 0, 1);
            // Vary the neck independently of sheet length. Preserve a monotone
            // texture coordinate and concentrate detail at the narrow end.
            double w = bend * Ease(z + (strength - 1) * z * (1-z));
            double left = src.Left + (dst.Left-src.Left) * w;
            double width = src.Width * (1-w) + dst.Width * w;
            double uv = u + .55 * u * (1-u) * bend * (1-inside);
            return new(reverse ? -axis : axis, left, left+width, reverse ? 1-uv : uv);
        }
        var rows = new List<Row>(48) { Sample(0) };
        void Subdivide(double a, double b, Row first, Row last, int depth)
        {
            double m = .5 * (a+b);
            var mid = Sample(m);
            double error = Math.Max(Math.Abs(mid.Left-(first.Left+last.Left)/2),
                Math.Abs(mid.Right-(first.Right+last.Right)/2));
            error = Math.Max(error, src.Length*Math.Abs(mid.Texture-(first.Texture+last.Texture)/2));
            if (depth < 7 && Math.Abs(last.Axis-first.Axis)>2 && (depth < 3 || error > .35))
            {
                Subdivide(a,m,first,mid,depth+1);
                Subdivide(m,b,mid,last,depth+1);
            }
            else rows.Add(last);
        }
        Subdivide(0,1,rows[0],Sample(1),0);
        if (reverse) rows.Reverse();
        return new(rows.ToArray(),horizontal,Ease((inside-.72)/.28));
    }
}
