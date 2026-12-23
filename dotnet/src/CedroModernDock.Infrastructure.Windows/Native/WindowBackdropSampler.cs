using System.ComponentModel;
using System.Runtime.InteropServices;
using CedroModernDock.Core.Application;
namespace CedroModernDock.Infrastructure.Windows.Native;
/// <summary>Memory-only, bounded live screen samples with both Dock windows excluded from capture.</summary>
public sealed class WindowBackdropSampler:IDisposable
{
    public sealed record Frame(byte[] Pixels,int Width,int Height,WindowZoomRect Bounds);
    private readonly object _gate=new();
    private readonly List<(IntPtr Window,uint Previous)> _affinities=new();
    private bool _disposed;
    public WindowBackdropSampler(params IntPtr[] windows)
    {
        if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,19041))throw new PlatformNotSupportedException("Capture exclusion requires Windows 10 2004.");
        try
        {
            foreach(var window in windows.Distinct())
            {
                if(window==IntPtr.Zero||!GetWindowDisplayAffinity(window,out var prior))throw new Win32Exception(Marshal.GetLastWin32Error());
                if(!SetWindowDisplayAffinity(window,0x11))throw new Win32Exception(Marshal.GetLastWin32Error());
                _affinities.Add((window,prior));
            }
            DwmFlush();
        }
        catch{Dispose();throw;}
    }
    public Frame? Capture(WindowZoomRect requested)
    {
        lock(_gate)
        {
            if(_disposed)return null;
            var screen=System.Windows.Forms.SystemInformation.VirtualScreen;
            int left=Math.Max(screen.Left,requested.X),top=Math.Max(screen.Top,requested.Y),right=Math.Min(screen.Right,requested.X+requested.Width),bottom=Math.Min(screen.Bottom,requested.Y+requested.Height);
            int width=right-left,height=bottom-top;if(width<=0||height<=0)return null;
            double scale=Math.Min(1,Math.Sqrt(220_000d/(width*(double)height)));
            int w=Math.Max(1,(int)Math.Ceiling(width*scale)),h=Math.Max(1,(int)Math.Ceiling(height*scale));
            IntPtr priorDpi=SetThreadDpiAwarenessContext(new(-4)),screenDC=IntPtr.Zero,dc=IntPtr.Zero,bitmap=IntPtr.Zero,previous=IntPtr.Zero;
            try
            {
                screenDC=GetDC(IntPtr.Zero);dc=CreateCompatibleDC(screenDC);
                var info=new BitmapInfo{Size=40,Width=w,Height=-h,Planes=1,BitCount=32};
                bitmap=CreateDIBSection(dc,ref info,0,out var bits,IntPtr.Zero,0);
                if(screenDC==IntPtr.Zero||dc==IntPtr.Zero||bitmap==IntPtr.Zero)throw new InvalidOperationException("Backdrop memory unavailable.");
                previous=SelectObject(dc,bitmap);SetStretchBltMode(dc,4);
                // CAPTUREBLT makes the compositor hide/re-show its cursor plane on every sample.
                // Plain SRCCOPY preserves the hardware cursor; window exclusion remains session-scoped.
                if(!StretchBlt(dc,0,0,w,h,screenDC,left,top,width,height,0x00CC0020))throw new Win32Exception(Marshal.GetLastWin32Error());
                var pixels=new byte[checked(w*h*4)];Marshal.Copy(bits,pixels,0,pixels.Length);
                for(int i=3;i<pixels.Length;i+=4)pixels[i]=255;
                return new(pixels,w,h,new(left,top,width,height));
            }
            finally
            {
                if(previous!=IntPtr.Zero)SelectObject(dc,previous);if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);if(dc!=IntPtr.Zero)DeleteDC(dc);if(screenDC!=IntPtr.Zero)ReleaseDC(IntPtr.Zero,screenDC);if(priorDpi!=IntPtr.Zero)SetThreadDpiAwarenessContext(priorDpi);
            }
        }
    }
    public void Dispose()
    {
        lock(_gate){if(_disposed)return;_disposed=true;foreach(var (window,prior) in _affinities)if(User32.IsWindow(window))SetWindowDisplayAffinity(window,prior);_affinities.Clear();}
    }
    [StructLayout(LayoutKind.Sequential)]private struct BitmapInfo{public uint Size;public int Width,Height;public ushort Planes,BitCount;public uint Compression,ImageSize;public int XPels,YPels;public uint Used,Important;}
    [DllImport("user32.dll",SetLastError=true)]private static extern bool SetWindowDisplayAffinity(IntPtr window,uint value);
    [DllImport("user32.dll",SetLastError=true)]private static extern bool GetWindowDisplayAffinity(IntPtr window,out uint value);
    [DllImport("dwmapi.dll")]private static extern int DwmFlush();
    [DllImport("user32.dll")]private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")]private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")]private static extern int ReleaseDC(IntPtr window,IntPtr dc);
    [DllImport("gdi32.dll")]private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")]private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")]private static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32.dll")]private static extern IntPtr SelectObject(IntPtr dc,IntPtr value);
    [DllImport("gdi32.dll")]private static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapInfo info,uint usage,out IntPtr bits,IntPtr section,uint offset);
    [DllImport("gdi32.dll")]private static extern int SetStretchBltMode(IntPtr dc,int mode);
    [DllImport("gdi32.dll",SetLastError=true)]private static extern bool StretchBlt(IntPtr destination,int x,int y,int width,int height,IntPtr source,int sourceX,int sourceY,int sourceWidth,int sourceHeight,uint operation);
}