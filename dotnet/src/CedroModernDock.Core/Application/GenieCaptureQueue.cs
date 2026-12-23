namespace CedroModernDock.Core.Application;

/// <summary>Bounded pending requests share a fixed native capture capacity.</summary>
public sealed class GenieCaptureQueue<T>(int concurrency=2,int maximumPending=16) where T:class
{
    private readonly object _gate=new();
    private readonly Dictionary<IntPtr,Task<T?>> _pending=new();
    private readonly SemaphoreSlim _slots=new(concurrency,concurrency);
    public Task<T?> GetOrStart(IntPtr window,Func<T?> capture)
    {
        lock(_gate)
        {
            if (_pending.TryGetValue(window, out var existing))
            {
                if (!existing.IsCompleted) return existing;
                _pending.Remove(window);
            }
            if(_pending.Count>=maximumPending)return Task.FromResult<T?>(null);
            var task = Run(capture);
            _pending[window] = task;
            _ = task.ContinueWith(done =>
            {
                _ = done.Exception;
                lock (_gate)
                {
                    if (_pending.TryGetValue(window, out var current) && ReferenceEquals(current, done))
                        _pending.Remove(window);
                }
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return task;
        }
    }
    private async Task<T?> Run(Func<T?> capture)
    {
        // A failed foreign renderer cannot occupy an unbounded queue. This
        // deadline never delays a request when a real capture slot is ready.
        if(!await _slots.WaitAsync(TimeSpan.FromMilliseconds(350)).ConfigureAwait(false))return null;
        try{return await Task.Run(capture).ConfigureAwait(false);}
        finally{_slots.Release();}
    }
    // Existing jobs retain the same semaphore until they finish. Clearing a
    // configuration generation must not double the number of native workers.
    public void Clear(){lock(_gate)_pending.Clear();}
}
