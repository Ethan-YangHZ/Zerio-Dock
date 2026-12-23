using CedroModernDock.Infrastructure.Windows.Native;
using System.Runtime.InteropServices;

namespace CedroModernDock.Tests;

public class GenieNativeCapabilityTests
{
    [Fact]
    public Task ReadyBackgroundWindowDoesNotLoseItsAnimationWhenAnotherWindowHasFocus()=>CheckOnFreshThread(false);

    [Fact]
    public Task PendingPaintDoesNotPreventPreparingAColdWindowCapture()=>CheckOnFreshThread(true);

    private static async Task CheckOnFreshThread(bool pendingPaint)
    {
        // xUnit reuses non-pumping worker threads. Windows can mark their old
        // message queues hung during the full suite; use a fresh native owner.
        var completed=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var owner=new Thread(()=>
        {
            try{CheckBackgroundReadiness(pendingPaint);completed.SetResult();}
            catch(Exception error){completed.SetException(error);}
        });
        owner.SetApartmentState(ApartmentState.STA);owner.Start();
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private static void CheckBackgroundReadiness(bool pendingPaint)
    {
        // Offscreen, no-activate tool window: exercise real native readiness
        // without taking focus from the user's application.
        var window=User32.CreateWindowEx(0x08000080,"STATIC","Zerio background readiness regression",0x90000000,
            -32000,-32000,100,100,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        Assert.NotEqual(IntPtr.Zero,window);
        try
        {
            UpdateWindow(window);
            if(pendingPaint)InvalidateRect(window,IntPtr.Zero,false);
            using var presentation=new WindowGeniePresentation(window);
            Assert.NotEqual(window,Win32WindowQuery.GetForegroundTaskbarWindow());
            Assert.True(presentation.IsRestoredAndVisible);
        }
        finally{User32.DestroyWindow(window);}
    }

    [DllImport("user32.dll")]private static extern bool UpdateWindow(IntPtr window);
    [DllImport("user32.dll")]private static extern bool InvalidateRect(IntPtr window,IntPtr rectangle,bool erase);

    [Fact]
    public void NativeTransitionCapabilityDoesNotRequireReadingAWriteOnlyDwmAttribute()
    {
        var window=User32.CreateWindowEx(0,"STATIC","Zerio Genie capability regression",0x80000000,
            -32000,-32000,100,100,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        Assert.NotEqual(IntPtr.Zero,window);
        try
        {
            using var presentation=new WindowGeniePresentation(window);
            Assert.True(presentation.Alive);
            Assert.True(presentation.SupportsTransitions);
        }
        finally{User32.DestroyWindow(window);}
    }

    [Fact]
    public void InvalidWindowCannotStartANativeTransition()
    {
        using var presentation=new WindowGeniePresentation(IntPtr.Zero);
        Assert.False(presentation.Alive);
        Assert.False(presentation.SupportsTransitions);
    }
}
