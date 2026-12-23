using CedroModernDock.Core.Application;
using CedroModernDock.Infrastructure.Windows.Native;
using System.Runtime.InteropServices;
namespace CedroModernDock.Tests;

public class GenieOcclusionCoverTests
{
    [Fact]
    public void ColdRestoreCoverDoesNotActivateAndDisposalIsIdempotent()
    {
        var foreground=Win32WindowQuery.GetForegroundWindow();
        using var cover=WindowGenieOcclusionCover.Create(new WindowZoomRect(20,20,80,80),new WindowZoomRect(30,80,40,20));
        Assert.NotNull(cover);
        Assert.Equal(foreground,Win32WindowQuery.GetForegroundWindow());
        var handle=(IntPtr)typeof(WindowGenieOcclusionCover).GetField("_window",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)!.GetValue(cover)!;
        // A rectangular cover without a region has no hole for the source to leak through.
        var region=CreateRectRgn(0,0,0,0);
        try { Assert.Equal(0,GetWindowRgn(handle,region)); }
        finally { DeleteObject(region); }
        cover.Dispose();cover.Dispose();
        Assert.Equal(foreground,Win32WindowQuery.GetForegroundWindow());
    }
    [DllImport("gdi32.dll")]private static extern IntPtr CreateRectRgn(int l,int t,int r,int b);
    [DllImport("user32.dll")]private static extern int GetWindowRgn(IntPtr window,IntPtr region);
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RestoreSheetIsBetweenGlassAndCoverEvenAtFinalHandoff(bool topmost)
    {
        const uint noActivateShow = 0x10 | 0x40 | 1 | 2;
        var glass = User32.CreateWindowEx(topmost ? 0x08000088u : 0x08000080u, "STATIC", "Test backing",0x80000000,
            12,10,2,2,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        Assert.NotEqual(IntPtr.Zero,glass);
        try
        {
            Assert.True(User32.SetWindowPos(glass,new IntPtr(topmost ? -1 : -2),0,0,0,0,noActivateShow));
            Assert.Equal(topmost,(User32.GetWindowLongPtr(glass,-20).ToInt64() & 8)!=0);
            var area = new WindowZoomRect(8,8,32,32);
            using var cover = WindowGenieOcclusionCover.Create(area,null,glass);
            Assert.NotNull(cover);
            using var sheet = WindowZoomSurface.FromPixels(area,new(10,12,8,8),DockEdge.Bottom,new byte[32*32*4]);
            sheet.SetDockLayer(glass);
            sheet.Frame(.5,null,1);
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
            static IntPtr Handle(object obj) => (IntPtr)obj.GetType().GetField("_window",flags)!.GetValue(obj)!;
            var sheetHandle = Handle(typeof(WindowZoomSurface).GetField("_canvas",flags)!.GetValue(sheet)!);
            static bool Above(IntPtr upper, IntPtr lower)
            {
                for (int i=0; i<512 && lower!=IntPtr.Zero; i++)
                {
                    lower=User32.GetWindow(lower,3);
                    if (lower==upper) return true;
                }
                return false;
            }
            Assert.True(Above(glass,sheetHandle));
            Assert.True(Above(sheetHandle,Handle(cover)));
            sheet.Frame(0);
            sheet.EnsureAboveSource();
            Assert.True(Above(glass,sheetHandle));
            Assert.True(Above(sheetHandle,Handle(cover)));
        }
        finally { User32.DestroyWindow(glass); }
    }

    private delegate void Extend(Span<uint> pixels, WindowZoomRect bounds, WindowZoomRect bar);
    [Theory]
    [InlineData(-6, 4, 4, 2)]
    [InlineData(-8, -1, 9, 3)]
    [InlineData(-10, 3, 5, 5)]
    [InlineData(12, 0, 5, 4)]
    public void ColdBackgroundKeepsOtherPixelsAndRemovesTheCapturedDock(int x,int y,int width,int height)
    {
        var extend = typeof(WindowGenieOcclusionCover).GetMethod("ExtendAdjacentBackground",
            System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)!.CreateDelegate<Extend>();
        var pixels = Enumerable.Range(0,48).Select(i=>(uint)(i%8+1)).ToArray();
        var original = pixels.ToArray();
        for(int i=0;i<pixels.Length;i++)
            if(i%8-8>=x&&i%8-8<x+width&&i/8>=y&&i/8<y+height)pixels[i]=0;
        extend(pixels,new(-8,0,8,6),new(x,y,width,height));
        Assert.Equal(original,pixels);
    }
    [DllImport("gdi32.dll")]private static extern bool DeleteObject(IntPtr value);
}
