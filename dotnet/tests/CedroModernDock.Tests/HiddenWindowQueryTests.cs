using System.Diagnostics;
using CedroModernDock.Core.Domain;
using CedroModernDock.Infrastructure.Windows.Adapters;
using CedroModernDock.Infrastructure.Windows.Native;
using System.Windows.Forms;

namespace CedroModernDock.Tests;

public class HiddenWindowQueryTests
{
    [Fact]
    public void NativeQueryFindsHiddenMainWindowAndRejectsItsMessageAndToolWindows()
    {
        Exception? failure=null;
        var thread=new Thread(()=>
        {
            try
            {
                using var main=new HiddenWindow("Fixture chat",0x00CF0000,0);
                using var message=new HiddenWindow("Fixture tray callback",0x00C00000,0);
                using var tool=new HiddenWindow("Fixture tool",0x00CF0000,0x80);
                using var owned=new HiddenWindow("Fixture dialog",0x00CF0000,0,main.Handle);
                using var tiny=new HiddenWindow("Fixture helper",0x00CF0000,0,width:20,height:20);
                var windows=Win32WindowQuery.GetHiddenMainWindows();
                Assert.Contains(windows,w=>w.Handle==main.Handle);
                Assert.DoesNotContain(windows,w=>w.Handle==message.Handle||w.Handle==tool.Handle||w.Handle==owned.Handle||w.Handle==tiny.Handle);
                Assert.DoesNotContain(Win32WindowQuery.GetTaskbarWindows(),w=>w.Handle==main.Handle);
                var gateway=new Win32WindowQueryGateway();
                string path=Process.GetCurrentProcess().MainModule!.FileName;
                Assert.Equal(BackgroundApplicationRestoreResult.Unavailable,gateway.RestoreBackgroundApplication(path));
                Assert.False(User32.IsWindowVisible(main.Handle));
                Assert.DoesNotContain(gateway.FindOpenWindows(path),w=>w.Handle==main.Handle);
                Assert.Equal(BackgroundApplicationRestoreResult.NotRunning,gateway.RestoreBackgroundApplication(@"D:\OtherInstallation\chat.exe"));
            }
            catch(Exception error){failure=error;}
        });
        thread.SetApartmentState(ApartmentState.STA);thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)),"Hidden native lookup must be bounded.");
        if(failure!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    private sealed class HiddenWindow:NativeWindow,IDisposable
    {
        public HiddenWindow(string title,int style,int extended,IntPtr owner=default,int width=640,int height=480)
            =>CreateHandle(new CreateParams{Caption=title,Style=style,ExStyle=extended,Parent=owner,Width=width,Height=height});
        public void Dispose()=>DestroyHandle();
    }
}
