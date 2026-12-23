namespace CedroModernDock.Core.Application;

/// <summary>Premultiplied BGRA coverage prevents opaque capture margins and dark corner halos.</summary>
public static class WindowGeniePixels
{
    public static bool IsUsableFrame(byte[] bytes,int width,int height)
        => IsUsableFrame(bytes.AsSpan(),width,height);

    public static bool IsUsableFrame(ReadOnlySpan<byte> bytes,int width,int height)
    {
        if(width<32||height<32||bytes.Length!=(long)width*height*4)return false;
        int differing=0,first=-1;
        // Bounded sampling rejects uniform placeholder captures without a
        // second full-frame scan or assuming that light documents are blank.
        for(int y=0;y<24;y++)for(int x=0;x<24;x++)
        {
            int i=((y*(height-1)/23)*width+x*(width-1)/23)*4;
            if(bytes[i+3]<245)continue;
            if(first<0){first=i;continue;}
            if(Math.Abs(bytes[i]-bytes[first])+Math.Abs(bytes[i+1]-bytes[first+1])+Math.Abs(bytes[i+2]-bytes[first+2])>24)++differing;
        }
        return differing>=4;
    }
    public static void PrepareOpaqueFrame(byte[] bytes,int width,int height,double radius)
        => PrepareOpaqueFrame(bytes.AsSpan(),width,height,radius);

    public static void PrepareOpaqueFrame(Span<byte> bytes,int width,int height,double radius)
    {
        if(width<=0||height<=0||bytes.Length!=(long)width*height*4)throw new ArgumentException("Invalid window image dimensions.");
        for(int i=3;i<bytes.Length;i+=4)bytes[i]=255;
        radius=Math.Clamp(radius,0,Math.Min(width,height)/2d);
        int corner=(int)Math.Ceiling(radius);
        for(int y=0;y<corner;y++)for(int x=0;x<corner;x++)
        {
            double dx=Math.Max(0,radius-x-.5),dy=Math.Max(0,radius-y-.5);
            double coverage=Math.Clamp(radius+.5-Math.Sqrt(dx*dx+dy*dy),0,1);
            if(coverage>=1)continue;
            Cover(bytes,width,x,y,coverage);Cover(bytes,width,width-x-1,y,coverage);
            Cover(bytes,width,x,height-y-1,coverage);Cover(bytes,width,width-x-1,height-y-1,coverage);
        }
        static void Cover(Span<byte> bytes,int width,int x,int y,double coverage)
        {
            int index=(y*width+x)*4;
            for(int c=0;c<3;c++)bytes[index+c]=(byte)Math.Round(bytes[index+c]*coverage);
            bytes[index+3]=(byte)Math.Round(255*coverage);
        }
    }
}
