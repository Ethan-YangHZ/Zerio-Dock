using System.Runtime.InteropServices;
namespace CedroModernDock.Infrastructure.Windows.Native;
public static class WindowsMotionPreferences
{
    public static bool ReduceMotion=>OperatingSystem.IsWindows()&&SystemParametersInfo(0x1042,0,out bool enabled,0)&&!enabled;
    [DllImport("user32.dll",EntryPoint="SystemParametersInfoW")]
    [return:MarshalAs(UnmanagedType.Bool)]private static extern bool SystemParametersInfo(uint action,uint parameter,[MarshalAs(UnmanagedType.Bool)]out bool value,uint flags);
}