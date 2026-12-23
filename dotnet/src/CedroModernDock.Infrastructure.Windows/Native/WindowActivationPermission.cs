using System.Runtime.InteropServices;
using System.Security.Principal;
namespace CedroModernDock.Infrastructure.Windows.Native;
public static class WindowActivationPermission
{
    public static bool RequiresElevation(bool callerElevated,bool targetElevated)=>targetElevated&&!callerElevated;
    internal static void Check(IntPtr window)
    {
        using var identity=WindowsIdentity.GetCurrent();
        if(new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))return;
        User32.GetWindowThreadProcessId(window,out uint pid);
        var process=Kernel32.OpenProcess(0x1000,false,pid);
        if(process==IntPtr.Zero)return;
        try
        {
            if(!OpenProcessToken(process,8,out var token))return;
            try
            {
                if(GetTokenInformation(token,20,out int elevated,4,out _)&&RequiresElevation(false,elevated!=0))
                    throw new UnauthorizedAccessException("目标应用正以管理员权限运行。请以管理员身份重新启动 Zerio Dock 后再唤回此窗口；不会重新打开目标应用。");
            }
            finally{Kernel32.CloseHandle(token);}
        }
        finally{Kernel32.CloseHandle(process);}
    }
    [DllImport("advapi32.dll")]private static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
    [DllImport("advapi32.dll")]private static extern bool GetTokenInformation(IntPtr token,int informationClass,out int value,uint length,out uint required);
}
