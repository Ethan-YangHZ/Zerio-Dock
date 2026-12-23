using CedroModernDock.Core.Application;

namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>Recognize a complete custom caption strip when no button is exposed to UIA.
/// Pixels are borrowed only for this call. Coordinates are local to the top-right crop.</summary>
public readonly ref struct CaptionGlyphs
{
    private readonly ReadOnlySpan<uint> _pixels;
    private readonly int _width, _height;
    private CaptionGlyphs(ReadOnlySpan<uint> pixels, int width)
    {
        _pixels = pixels;
        _width = width;
        _height = pixels.Length / width;
    }

    private int Light(int x, int y)
    {
        uint color = _pixels[y * _width + x];
        return (int)(((color >> 16 & 255) + 2 * (color >> 8 & 255) + (color & 255)) / 4);
    }

    private bool Stroke(int x, int y, int gap, bool edge)
    {
        int a = Light(x, y) - Light(x, y - gap);
        int b = Light(x, y) - Light(x, y + gap);
        if (edge) return Math.Abs(b) > 55;
        return a > 34 && b > 34 || a < -34 && b < -34;
    }

    private bool Mark(int x, int y, int background, int sign)
    {
        for (int dy = -1; dy <= 1; dy++)
        for (int dx = -1; dx <= 1; dx++)
            if ((Light(x + dx, y + dy) - background) * sign > 34) return true;
        return false;
    }

    private bool Cross(int x, int y, int radius)
    {
        int bg = Light(x, y - radius - 2);
        int sign = Light(x, y) > bg ? 1 : -1;
        if (!Mark(x, y, bg, sign)) return false;
        foreach (int d in (ReadOnlySpan<int>)[radius / 2, radius])
            if (!Mark(x-d,y-d,bg,sign) || !Mark(x+d,y+d,bg,sign) ||
                !Mark(x+d,y-d,bg,sign) || !Mark(x-d,y+d,bg,sign)) return false;
        // A filled area or another box is not the close glyph.
        return !Mark(x-radius,y,bg,sign) && !Mark(x+radius,y,bg,sign);
    }

    private bool Box(int x, int y, int radius)
    {
        int bg = Light(x, y);
        int left = 0, right = 0, top = 0, bottom = 0;
        for (int d = Math.Max(2, radius / 2); d <= radius + 3; d++)
        {
            left = Math.Max(left, Math.Abs(Light(x-d,y)-bg));
            right = Math.Max(right, Math.Abs(Light(x+d,y)-bg));
            top = Math.Max(top, Math.Abs(Light(x,y-d)-bg));
            bottom = Math.Max(bottom, Math.Abs(Light(x,y+d)-bg));
        }
        return Math.Min(Math.Min(left,right),Math.Min(top,bottom)) > 34;
    }

    public static WindowZoomRect? Find(ReadOnlySpan<uint> pixels, int width, double scale)
    {
        if (width < 80 || pixels.Length / width < 16 || !double.IsFinite(scale)) return null;
        var strip = new CaptionGlyphs(pixels, width);
        scale = Math.Clamp(scale,1,4);
        return strip.FindStrip(scale,false) ?? strip.FindStrip(scale,true);
    }

    private WindowZoomRect? FindStrip(double scale, bool edge)
    {
        int gap = (int)Math.Ceiling(2.5 * scale);
        for (int y = gap; y < _height - gap; y++)
        for (int x = 1; x < _width - 40 * scale; x++)
        {
            if (!Stroke(x,y,gap,edge)) continue;
            int start = x;
            while (x < _width && Stroke(x,y,gap,edge) &&
                   (!edge || x == start || Math.Abs(Light(x,y)-Light(x-1,y)) < 40)) x++;
            int len = x - start;
            if (len < 6 * scale || len > 15 * scale) continue;
            int minus = start + len / 2;
            int radius = Math.Max(3, (int)Math.Round(len * .38));
            int margin = radius + 4;
            if (y < margin || y + margin >= _height) continue;
            if (!edge && Math.Abs(Light(minus,y-gap)-Light(minus,y+gap)) > 30) continue;
            // On a gradient an edge can run through the dash. In that case
            // require contrast at both ends as well as against the row below.
            if (edge && (start < 2 || x+1 >= _width ||
                Math.Abs(Light(start,y)-Light(start-2,y)) < 40 ||
                Math.Abs(Light(x-1,y)-Light(x+1,y)) < 40)) continue;
            // Require two aligned neighbours at the same pitch. Never infer
            // a button from the window width or a horizontal line alone.
            int lo = Math.Max(minus + 2 * Math.Max(2 * len, (int)(20 * scale)), _width - (int)(43 * scale));
            int hi = Math.Min(minus + (int)(120 * scale), _width - margin);
            for (int close = lo; close < hi; close++)
            {
                int pitch = (close - minus) / 2;
                if (!Box(minus+pitch,y,radius)) continue;
                for (int dy = -2; dy <= 2; dy++)
                {
                    if (!Cross(close,y+dy,radius)) continue;
                    int half = (int)(pitch * .46);
                    int high = Math.Min(half, Math.Min(y+1,(int)(16 * scale)));
                    return new WindowZoomRect(minus-half,Math.Max(0,y-high),2*half,2*high);
                }
            }
        }
        return null;
    }
}
