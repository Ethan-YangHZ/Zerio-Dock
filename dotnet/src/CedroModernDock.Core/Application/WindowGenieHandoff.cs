using System.Diagnostics;
namespace CedroModernDock.Core.Application;

/// <summary>Keep the final overlay alive while the restored native window reaches presentation.</summary>
public static class WindowGenieHandoff
{
    public static async Task<bool> PrepareRestoredPresentationAsync(Action cover,Func<Task> committed,Action restore,
        Func<bool> visible,Func<int,Task<bool>> captureFreshFrame,Func<Task> nextFrame,Func<bool> current)
    {
        if(!await CoverThenApplyAsync(cover,committed,restore,visible,nextFrame,current))return false;
        // Some renderers paint their placeholder first. A usable frame must
        // come from this restore, never from the old Genie texture.
        var wait=Stopwatch.StartNew();
        for(int attempt=0;attempt<6&&current();attempt++)
        {
            // A native visibility event can arrive while the app is still
            // presenting its placeholder. Retry on genuine render boundaries,
            // within one deadline even when a foreign capture call hangs.
            if(attempt>0)await committed();
            int remaining=350-(int)wait.ElapsedMilliseconds;
            if(remaining<=0||!current())break;
            if(await captureFreshFrame(remaining))return current();
        }
        return false;
    }

    public static async Task<bool> CoverThenApplyAsync(Action cover,Func<Task> committed,Action apply,Func<bool> stateReady,Func<Task> nextFrame,Func<bool> current)
    {
        if(!current())return false;
        cover();await committed();
        if(!current())return false;
        apply();return await WaitReady(stateReady,nextFrame,current);
    }
    public static async Task<bool> RevealAsync(Action reveal,Func<Task> committed,Func<bool> current)
    {
        if(!current())return false;
        reveal();await committed();return current();
    }
    private static async Task<bool> WaitReady(Func<bool> ready,Func<Task> frame,Func<bool> current)
    {
        var wait=Stopwatch.StartNew();
        // This is a failed-operation deadline, not a visual delay. A ready
        // native operation proceeds immediately; cancellation invalidates it.
        while(current()&&!ready()&&wait.ElapsedMilliseconds<350)await frame();
        return current()&&ready();
    }
    public static async Task<bool> RestoreAsync(Action restore,Func<bool> restored,Func<Task> nextFrame,Func<bool> alive)
    {
        if(!alive())return false;
        restore();
        var wait=Stopwatch.StartNew();
        while(alive()&&!restored()&&wait.ElapsedMilliseconds<350)await nextFrame();
        if(!alive()||!restored())return false;
        for(int i=0;i<2;i++){await nextFrame();if(!alive())return false;}
        return true;
    }
}
