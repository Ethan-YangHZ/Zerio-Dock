using System.Runtime.InteropServices;
using CedroModernDock.Core.Application;
namespace CedroModernDock.Infrastructure.Windows.Native;
/// <summary>Read-only Shell folder locations, queried alongside the existing window snapshot.</summary>
internal static class ShellModuleWindows
{
    public static Dictionary<IntPtr,string> Read(IReadOnlySet<IntPtr> candidates)
    {
        var result=new Dictionary<IntPtr,string>();
        if(candidates.Count==0)return result;
        object? shell=null,windows=null;
        try
        {
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!);
            windows=((dynamic)shell!).Windows();
            int count=Math.Min((int)((dynamic)windows).Count,128);
            for(int i=0;i<count;i++)
            {
                object? view=null,document=null,folder=null,item=null;
                try
                {
                    view=((dynamic)windows).Item(i);if(view==null)continue;
                    var hwnd=new IntPtr((long)((dynamic)view).HWND);
                    if(!candidates.Contains(hwnd))continue;
                    document=((dynamic)view).Document;folder=((dynamic)document).Folder;item=((dynamic)folder).Self;
                    if(WindowsModuleIdentity.ForFolder((string)((dynamic)item).Path) is {} identity)result[hwnd]=identity;
                }
                catch(Exception e) when(e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException){System.Diagnostics.Debug.WriteLine(e);}
                finally{Release(item);Release(folder);Release(document);Release(view);}
            }
        }
        catch(Exception e) when(e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException){System.Diagnostics.Debug.WriteLine(e);}
        finally{Release(windows);Release(shell);}
        return result;
    }
    private static void Release(object? value){if(value!=null&&Marshal.IsComObject(value))Marshal.ReleaseComObject(value);}
}
