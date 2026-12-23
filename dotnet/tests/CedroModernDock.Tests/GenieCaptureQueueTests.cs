using CedroModernDock.Core.Application;

namespace CedroModernDock.Tests;

public class GenieCaptureQueueTests
{
    [Fact]
    public async Task CompletedResultIsNotRootedUntilTheNextWindowEvent()
    {
        var queue = new GenieCaptureQueue<byte[]>();
        var pending = (System.Collections.IDictionary)typeof(GenieCaptureQueue<byte[]>)
            .GetField("_pending", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic)!.GetValue(queue)!;
        Assert.NotNull(await queue.GetOrStart((IntPtr)1, () => new byte[1024]));
        var gate = typeof(GenieCaptureQueue<byte[]>).GetField("_gate",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(queue)!;
        Assert.True(SpinWait.SpinUntil(() => {lock(gate) return pending.Count == 0;}, 2000));
    }

    [Fact]
    public async Task FiveCapturesCompleteWithOnlyTwoNativeJobsAtOnce()
    {
        var queue=new GenieCaptureQueue<string>(2,16);
        using var release=new ManualResetEventSlim();
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int active=0,peak=0,started=0;
        string Capture(int id)
        {
            int count=Interlocked.Increment(ref active);
            lock(entered)peak=Math.Max(peak,count);
            if(Interlocked.Increment(ref started)==2)entered.TrySetResult();
            try{if(!release.Wait(TimeSpan.FromSeconds(3)))throw new TimeoutException();return id.ToString();}
            finally{Interlocked.Decrement(ref active);}
        }
        var tasks=new List<Task<string?>>{queue.GetOrStart((IntPtr)1,()=>Capture(1)),queue.GetOrStart((IntPtr)2,()=>Capture(2))};
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            for(int i=3;i<=5;i++){int id=i;tasks.Add(queue.GetOrStart((IntPtr)id,()=>Capture(id)));}
            Assert.All(tasks,t=>Assert.False(t.IsCompleted));
            release.Set();
            Assert.Equal(new[]{"1","2","3","4","5"},await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(3)));
            Assert.Equal(2,peak);
        }
        finally{release.Set();await Task.WhenAll(tasks);}
    }

    [Fact]
    public async Task DuplicateWindowUsesOneCaptureAndClearKeepsTheNativeLimit()
    {
        var queue=new GenieCaptureQueue<string>(1,16);
        using var release=new ManualResetEventSlim();
        var entered=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first=queue.GetOrStart((IntPtr)1,()=>{entered.SetResult();release.Wait(TimeSpan.FromSeconds(3));return "first";});
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.Same(first,queue.GetOrStart((IntPtr)1,()=>"duplicate"));
            queue.Clear();
            var second=queue.GetOrStart((IntPtr)2,()=>"second");
            Assert.False(second.IsCompleted);
            release.Set();
            Assert.Equal("first",await first);Assert.Equal("second",await second);
        }
        finally{release.Set();await first;}
    }
}
