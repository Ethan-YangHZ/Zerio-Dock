using System.Runtime.InteropServices;
using System.Text;

namespace CedroModernDock.Infrastructure.Windows.Native;

public static partial class Win32WindowQuery
{
    /// <summary>Hidden main windows are separate from the
    /// taskbar snapshot or previews. Message-only/tool/owned windows are excluded.</summary>
    public static List<RunningWindowInfo> GetHiddenMainWindows()
    {
        var windows=new List<RunningWindowInfo>();
        User32.EnumWindows((handle,_)=>
        {
            if(User32.IsWindowVisible(handle)||DwmThumbnailInterop.IsCloaked(handle)||IsProgman(handle))return true;
            long style=User32.GetWindowLongPtr(handle,-16).ToInt64();
            long extended=User32.GetWindowLongPtr(handle,Win32Constants.GWL_EXSTYLE).ToInt64();
            // A normal application frame has a resizable/minimizable frame or
            // explicitly opts into the taskbar. Caption-only tray message windows
            // can have titles and large rectangles; they are not user windows.
            if((style&0x40000000)!=0||(extended&(Win32Constants.WS_EX_TOOLWINDOW|Win32Constants.WS_EX_NOACTIVATE))!=0||
                User32.GetWindow(handle,Win32Constants.GW_OWNER)!=IntPtr.Zero||
                ((style&0x00070000)==0&&(extended&Win32Constants.WS_EX_APPWINDOW)==0))return true;
            if(!GetHiddenWindowRect(handle,out var bounds)||bounds.Right-bounds.Left<96||bounds.Bottom-bounds.Top<64)return true;
            var title=new StringBuilder(1024);User32.GetWindowText(handle,title,title.Capacity);
            string label=title.ToString().Trim();
            if(label.Length>0&&GetProcessPath(handle) is {} path)windows.Add(new(handle,label,path));
            return true;
        },IntPtr.Zero);
        return windows;
    }
    [DllImport("user32.dll",EntryPoint="GetWindowRect")]
    private static extern bool GetHiddenWindowRect(IntPtr window,out RECT bounds);
}
