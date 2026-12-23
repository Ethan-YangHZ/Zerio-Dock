using System.Numerics;

namespace CedroModernDock.Core.Application;

/// <summary>Resamples a premultiplied BGRA window as one continuous sheet.</summary>
public static class WindowGenieRasterizer
{
    public static void Draw(WindowGenieGeometry.Mesh sheet,WindowZoomRect canvas,
        ReadOnlySpan<uint> source,int sourceWidth,int sourceHeight,Span<uint> destination)
    {
        destination.Clear();
        var rows=sheet.Rows;
        if(rows.Length<2||rows[^1].Axis<=rows[0].Axis)return;

        bool horizontal=sheet.Horizontal;
        int axisOrigin=horizontal?canvas.Y:canvas.X, crossOrigin=horizontal?canvas.X:canvas.Y;
        int axisLength=horizontal?canvas.Height:canvas.Width, crossLength=horizontal?canvas.Width:canvas.Height;
        int axisStride=horizontal?canvas.Width:1, crossStride=horizontal?1:canvas.Width;
        int sourceAxis=horizontal?sourceHeight:sourceWidth, sourceCross=horizontal?sourceWidth:sourceHeight;
        int sourceAxisStride=horizontal?sourceWidth:1, sourceCrossStride=horizontal?1:sourceWidth;
        int firstAxis=Math.Max(0,(int)Math.Floor(rows[0].Axis-axisOrigin));
        int lastAxis=Math.Min(axisLength,(int)Math.Ceiling(rows[^1].Axis-axisOrigin));
        int rowIndex=0;
        Span<uint> blended=horizontal&&sourceCross<=8192?stackalloc uint[sourceCross]:default;

        for(int axis=firstAxis;axis<lastAxis;axis++)
        {
            double start=Math.Max(axis+axisOrigin,rows[0].Axis);
            double end=Math.Min(axis+axisOrigin+1,rows[^1].Axis);
            var top=Sample(rows,start,ref rowIndex);
            var middle=Sample(rows,(start+end)*.5,ref rowIndex);
            var bottom=Sample(rows,end,ref rowIndex);
            double left=middle.Left-crossOrigin, width=middle.Right-middle.Left;
            if(width<=0)continue;

            double leftMin=Math.Min(top.Left,bottom.Left)-crossOrigin, leftMax=Math.Max(top.Left,bottom.Left)-crossOrigin;
            double rightMin=Math.Min(top.Right,bottom.Right)-crossOrigin, rightMax=Math.Max(top.Right,bottom.Right)-crossOrigin;
            int first=Math.Max(0,(int)Math.Floor(leftMin));
            int last=Math.Min(crossLength,(int)Math.Ceiling(rightMax));
            int solidStart=(int)Math.Ceiling(leftMax), solidEnd=(int)Math.Floor(rightMin);
            double axisCoverage=end-start;

            int textureAxis=(int)Math.Clamp((middle.Texture*sourceAxis-.5)*256,0,(sourceAxis-1)*256);
            int sourceRow=(textureAxis>>8)*sourceAxisStride;
            int nextRow=Math.Min((textureAxis>>8)+1,sourceAxis-1)*sourceAxisStride;
            int axisFraction=textureAxis&255;
            // For wide horizontal rows, blend the adjacent texture rows
            // once with SIMD instead of repeating those samples per pixel.
            scoped ReadOnlySpan<uint> texture=source;
            if(!blended.IsEmpty&&last-first>=sourceCross*.6&&axisFraction!=0)
            {
                BlendRows(source.Slice(sourceRow,sourceCross),source.Slice(nextRow,sourceCross),blended,axisFraction);
                texture=blended;
                sourceRow=0;
                axisFraction=0;
            }
            double scale=sourceCross*65536d/width;
            long step=(long)Math.Round(scale);
            long textureCross=(long)Math.Round((first+.5-left)*scale-32768);
            long maxTextureCross=(sourceCross-1L)*65536;
            int output=axis*axisStride+first*crossStride;

            for(int cross=first;cross<last;cross++,output+=crossStride,textureCross+=step)
            {
                int sample=(int)(Math.Clamp(textureCross,0,maxTextureCross)>>8);
                int column=(sample>>8)*sourceCrossStride;
                int nextColumn=Math.Min((sample>>8)+1,sourceCross-1)*sourceCrossStride;
                int fraction=sample&255;
                uint color=Mix(texture[sourceRow+column],texture[sourceRow+nextColumn],fraction);
                if(axisFraction!=0)
                    color=Mix(color,Mix(source[nextRow+column],source[nextRow+nextColumn],fraction),axisFraction);
                if(axisCoverage<1||cross<solidStart||cross>=solidEnd)
                {
                    // Integrate coverage over the sloping edge, including all
                    // pixels it crosses within this scanline.
                    double coverage=(EdgeCoverage(cross+1,leftMin,leftMax)-EdgeCoverage(cross+1,rightMin,rightMax))*axisCoverage;
                    color=Mix(0,color,(int)(Math.Clamp(coverage,0,1)*256+.5));
                }
                destination[output]=color;
            }
        }
    }

    private static void BlendRows(ReadOnlySpan<uint> top,ReadOnlySpan<uint> bottom,Span<uint> output,int fraction)
    {
        const uint channels=0x00ff00ff,half=0x00800080;
        var mask=new Vector<uint>(channels);
        var rounding=new Vector<uint>(half);
        var weight=new Vector<uint>((uint)fraction);
        var inverse=new Vector<uint>((uint)(256-fraction));
        int i=0;
        if(Vector.IsHardwareAccelerated)
        {
            int size=Vector<uint>.Count;
            for(;i<=output.Length-size;i+=size)
            {
                var a=new Vector<uint>(top.Slice(i,size));
                var b=new Vector<uint>(bottom.Slice(i,size));
                var even=((((a&mask)*inverse+(b&mask)*weight+rounding)>>8)&mask);
                var odd=((((((a>>8)&mask)*inverse+((b>>8)&mask)*weight+rounding)>>8)&mask)<<8);
                (even|odd).CopyTo(output.Slice(i,size));
            }
        }
        for(;i<output.Length;i++)output[i]=Mix(top[i],bottom[i],fraction);
    }

    private static WindowGenieGeometry.Row Sample(WindowGenieGeometry.Row[] rows,double axis,ref int index)
    {
        while(index<rows.Length-2&&axis>=rows[index+1].Axis)index++;
        var a=rows[index];
        var b=rows[index+1];
        double fraction=b.Axis>a.Axis?Math.Clamp((axis-a.Axis)/(b.Axis-a.Axis),0,1):0;
        return new(axis,a.Left+(b.Left-a.Left)*fraction,a.Right+(b.Right-a.Right)*fraction,
            a.Texture+(b.Texture-a.Texture)*fraction);
    }

    private static double EdgeCoverage(double pixelEnd,double min,double max)
    {
        if(pixelEnd<=min)return 0;
        if(pixelEnd>=max+1)return 1;
        if(max-min<.000001)return Math.Clamp(pixelEnd-min,0,1);
        return (Integral(pixelEnd-min)-Integral(pixelEnd-max))/(max-min);
    }

    // Integral of clamp(value, 0, 1).
    private static double Integral(double value)=>value<=0?0:value<1?value*value*.5:value-.5;

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static uint Mix(uint a,uint b,int fraction)
    {
        const uint channels=0x00ff00ff,half=0x00800080;
        uint weight=(uint)fraction,inverse=256-weight;
        uint even=(((a&channels)*inverse+(b&channels)*weight+half)>>8)&channels;
        uint odd=((((a>>8)&channels)*inverse+((b>>8)&channels)*weight+half)>>8)&channels;
        return even|(odd<<8);
    }
}
