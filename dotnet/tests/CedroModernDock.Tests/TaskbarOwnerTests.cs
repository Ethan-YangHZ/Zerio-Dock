using System.Runtime.InteropServices;
using CedroModernDock.Infrastructure.Windows.Native;
namespace CedroModernDock.Tests;
public class TaskbarOwnerTests
{
    [Theory][InlineData(0,false)][InlineData(0x40000,true)]
    public void OwnedPopupUsesTaskbarOwnerUnlessExplicitlyIndependent(int extended,bool independent)
    {
        var owner=CreateWindowEx(0,"STATIC","Test owner",0,0,0,1,1,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        Assert.NotEqual(IntPtr.Zero,owner);
        var popup=CreateWindowEx(extended,"STATIC","Test dialog",unchecked((int)0x80000000),0,0,1,1,owner,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        try{Assert.NotEqual(IntPtr.Zero,popup);Assert.Equal(independent?popup:owner,Win32WindowQuery.TaskbarOwner(popup));}
        finally{DestroyWindow(popup);DestroyWindow(owner);}
    }
    [Fact]public void MissingWindowHasNoOwner()=>Assert.Equal(IntPtr.Zero,Win32WindowQuery.TaskbarOwner(IntPtr.Zero));
    [DllImport("user32.dll",EntryPoint="CreateWindowExW",CharSet=CharSet.Unicode)]private static extern IntPtr CreateWindowEx(int ex,string cls,string title,int style,int x,int y,int w,int h,IntPtr owner,IntPtr menu,IntPtr instance,IntPtr param);
    [DllImport("user32.dll")]private static extern bool DestroyWindow(IntPtr hwnd);
}
