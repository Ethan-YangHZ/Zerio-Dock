using System.Runtime.InteropServices;
using CedroModernDock.Core.Application;
namespace CedroModernDock.Infrastructure.Windows.Native;
/// <summary>Preserve the native render surface, clip display and input to exposed physical edge segments.</summary>
public static class EdgeWindowRegion
{
    public static bool Clear(IntPtr hwnd)=>SetWindowRgn(hwnd,IntPtr.Zero,true)!=0;
    public static bool Apply(IntPtr hwnd,int width,int height)=>Apply(hwnd,new[]{new ScreenBounds(0,0,Math.Max(1,width),Math.Max(1,height))});
    public static bool Apply(IntPtr hwnd,IEnumerable<ScreenBounds> rectangles)
    {
        var region=CreateRectRgn(0,0,0,0);if(region==IntPtr.Zero)return false;
        foreach(var rectangle in rectangles)
        {
            var part=CreateRectRgn((int)rectangle.MinX,(int)rectangle.MinY,(int)Math.Ceiling(rectangle.MaxX),(int)Math.Ceiling(rectangle.MaxY));
            if(part==IntPtr.Zero){DeleteObject(region);return false;}
            int combined=CombineRgn(region,region,part,2);DeleteObject(part);
            if(combined==0){DeleteObject(region);return false;}
        }
        if(SetWindowRgn(hwnd,region,true)!=0)return true; // Windows owns it on success.
        DeleteObject(region);return false;
    }
    [DllImport("gdi32.dll")]private static extern IntPtr CreateRectRgn(int left,int top,int right,int bottom);
    [DllImport("gdi32.dll")]private static extern int CombineRgn(IntPtr destination,IntPtr first,IntPtr second,int mode);
    [DllImport("user32.dll")]private static extern int SetWindowRgn(IntPtr hwnd,IntPtr region,bool redraw);
    [DllImport("gdi32.dll")]private static extern bool DeleteObject(IntPtr region);
}