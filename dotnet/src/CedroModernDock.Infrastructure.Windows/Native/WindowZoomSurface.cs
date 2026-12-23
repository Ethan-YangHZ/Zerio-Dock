using System.Runtime.InteropServices;
using System.IO.Compression;
using CedroModernDock.Core.Application;
namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>A disposable compositor copy. No source window styles, size or position are changed.</summary>
public sealed class WindowZoomSurface : IDisposable
{
    // UI-thread owned. While a preload is being encoded the worker and UI
    // can both read its flushed, immutable DIB. Only the UI retires that DIB.
    private sealed record LiveSource(IntPtr Handle, FrozenSource Frame, long CapturedAt)
    {
        public GenieCompositeCanvas.Pixels? Pending { get; init; }
        public long Size => Pending == null ? Frame.Bytes.LongLength : (long)Pending.Width * Pending.Height * 4;
    }
    private static bool _preloadEncoding;
    private const long LiveByteBudget = 32L * 1024 * 1024;
    private const int PreloadIntervalMs = 550;
    private sealed record FrozenSource(uint Process,WindowZoomRect Bounds,byte[] Bytes,long Sequence)
    {
        public bool Compressed {get;init;}
        public bool Usable=>Compressed||WindowGeniePixels.IsUsableFrame(Bytes,Bounds.Width,Bounds.Height);
        public byte[] Decode()
        {
            if(!Compressed)return Bytes;
            using var input=new MemoryStream(Bytes,false);
            using var decoder=new DeflateStream(input,CompressionMode.Decompress);
            var pixels=new byte[checked(Bounds.Width*Bounds.Height*4)];
            decoder.ReadExactly(pixels);return pixels;
        }
    }
    private static readonly List<LiveSource> Live=new();
    private static readonly Dictionary<IntPtr,FrozenSource> Frozen=new();
    private sealed record CaptureResult(uint Process, FrozenSource? Frame);
    private static readonly GenieCaptureQueue<CaptureResult> Captures=new(2,16);
    private const long FrozenByteBudget=48L*1024*1024;
    private static int _snapshotGeneration;
    private static long _captureSequence;
    private readonly GenieCompositeCanvas _canvas;
    private readonly WindowZoomRect _source,_icon;
    private readonly DockEdge _edge;
    private bool _disposed;
    private WindowZoomSurface(GenieCompositeCanvas canvas,WindowZoomRect source,WindowZoomRect icon,DockEdge edge){_canvas=canvas;_source=source;_icon=icon;_edge=edge;}
    /// <summary>Refreshes a bounded, memory-only copy of the foreground app before Windows hides it.</summary>
    public static bool PrimeSnapshot(IntPtr source,WindowZoomRect bounds)
        => CaptureDesktop(source, bounds, false);

    public static bool PreloadSnapshot(IntPtr source, WindowZoomRect bounds)
        => CaptureDesktop(source, bounds, true);

    private static bool CaptureDesktop(IntPtr source, WindowZoomRect bounds, bool speculative)
    {
        if (User32.GetWindowThreadProcessId(source, out uint pid) == 0) return false;
        var prior = Live.Find(s => s.Handle == source);
        bool same = prior != null && prior.Frame.Process == pid && prior.Frame.Bounds == bounds;
        if (speculative && same && Environment.TickCount64 - prior!.CapturedAt < PreloadIntervalMs)
            return false;
        if (!CanCopyVisibleFrame(source, bounds)) return false;

        var pixels = new GenieCompositeCanvas.Pixels(bounds.Width, bounds.Height);
        bool transferred = false;
        try
        {
            if (!pixels.Capture(bounds) || !GdiFlush())
                throw new InvalidOperationException("Window image capture unavailable.");
            var sequence = Interlocked.Increment(ref _captureSequence);
            double radius = CornerRadius(source);
            if (speculative && !_preloadEncoding && SynchronizationContext.Current != null)
            {
                var data = MemoryMarshal.AsBytes(pixels.Buffer);
                WindowGeniePixels.PrepareOpaqueFrame(data, bounds.Width, bounds.Height, radius);
                if (!WindowGeniePixels.IsUsableFrame(data, bounds.Width, bounds.Height)) return false;
                var marker = new FrozenSource(pid, bounds, Array.Empty<byte>(), sequence);
                var entry = new LiveSource(source, marker, Environment.TickCount64) { Pending = pixels };
                PublishLive(prior, entry);
                transferred = true;
                _preloadEncoding = true;
                _ = EncodePreloadAsync(entry);
                return true;
            }

            // An actual click must never wait on a speculative encoder.
            if (prior != null) Live.Remove(prior);
            var reuse = same && prior is { Pending: null, Frame.Compressed: false } ? prior.Frame.Bytes : null;
            var captured = pixels.Freeze(radius, reuse);
            if (!WindowGeniePixels.IsUsableFrame(captured, bounds.Width, bounds.Height)) return false;
            PublishLive(null, new(source, new(pid, bounds, captured, sequence), Environment.TickCount64));
            return true;
        }
        finally { if (!transferred) pixels.Dispose(); }
    }

    private static void PublishLive(LiveSource? prior, LiveSource entry)
    {
        if (prior != null) Live.Remove(prior);
        Live.Add(entry);
        while (Live.Count > 2 || Live.Sum(s => s.Size) > LiveByteBudget) Live.RemoveAt(0);
    }

    private static async Task EncodePreloadAsync(LiveSource entry)
    {
        var frame = entry.Frame;
        var pixels = entry.Pending!;
        try
        {
            var encoded = await Task.Run(() => EncodeFrame(frame.Process, frame.Bounds,
                MemoryMarshal.AsBytes(pixels.Buffer), frame.Sequence, null));
            // A click, expiry, closed HWND or new capture may already have
            // superseded this entry. Never resurrect a retired screenshot.
            int index = Live.FindIndex(item => ReferenceEquals(item, entry));
            if (index >= 0) Live[index] = new(entry.Handle, encoded, entry.CapturedAt);
        }
        catch (IOException error) { System.Diagnostics.Debug.WriteLine(error); }
        finally
        {
            Live.Remove(entry);
            pixels.Dispose();
            _preloadEncoding = false;
        }
    }

    public static void ReleaseIdlePreloads()
    {
        // A minimized window may still need its last good frame, including
        // windows minimized outside the Dock. Visible windows can be recaptured.
        PruneSnapshots();
        Live.RemoveAll(s => !Win32WindowQuery.IsMinimized(s.Handle));
        foreach (var handle in Frozen.Keys.Where(h => !Win32WindowQuery.IsMinimized(h)).ToArray())
            Frozen.Remove(handle);
    }

    private static bool CanCopyVisibleFrame(IntPtr source,WindowZoomRect bounds)
    {
        if(!User32.IsWindowVisible(source)||Win32WindowQuery.IsMinimized(source)||Win32WindowQuery.GetForegroundTaskbarWindow()!=source)return false;
        var rect=new System.Drawing.Rectangle(bounds.X,bounds.Y,bounds.Width,bounds.Height);
        if(!System.Windows.Forms.Screen.FromRectangle(rect).Bounds.Contains(rect))return false;
        // A modal, menu or a foreground overlay can still cover the foreground app.
        int insetX=Math.Min(18,bounds.Width/4),insetY=Math.Min(18,bounds.Height/4);
        for(int row=0;row<5;row++)
        for(int col=0;col<5;col++)
        {
            var point=new POINT{X=bounds.X+insetX+(bounds.Width-1-2*insetX)*col/4,
                Y=bounds.Y+insetY+(bounds.Height-1-2*insetY)*row/4};
            if(GetAncestor(WindowFromPoint(point),2)!=source)return false;
        }
        return true;
    }
    public static void ClearSnapshots(){++_snapshotGeneration;Live.Clear();Frozen.Clear();Captures.Clear();}
    private static FrozenSource FreezeSource(uint process,WindowZoomRect bounds,byte[] bytes,long sequence)
        => EncodeFrame(process, bounds, bytes, sequence, bytes);

    private static FrozenSource EncodeFrame(uint process, WindowZoomRect bounds, ReadOnlySpan<byte> pixels,
        long sequence, byte[]? owned)
    {
        using var output = new FrameOutput(pixels.Length);
        using (var encoder = new DeflateStream(output, CompressionLevel.Fastest, true))
            encoder.Write(pixels);
        return output.Length < pixels.Length
            ? new(process,bounds,output.ToArray(),sequence){Compressed=true}
            : new(process,bounds,owned ?? pixels.ToArray(),sequence);
    }

    // Deflate writes incrementally. Avoid a doubling MemoryStream and its
    // abandoned large arrays, especially for video and high-entropy frames.
    private sealed class FrameOutput(int limit) : Stream
    {
        private const int Chunk = 64 * 1024;
        private static readonly System.Buffers.ArrayPool<byte> Pool =
            System.Buffers.ArrayPool<byte>.Create(Chunk, 4);
        private readonly List<byte[]> _blocks = new();
        private int _count;
        public override long Length => _count;
        public override void Write(byte[] data, int offset, int count) => Write(data.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> data)
        {
            if (data.Length >= limit - _count) { _count = limit; return; }
            while (!data.IsEmpty)
            {
                int offset = _count % Chunk;
                if (offset == 0) _blocks.Add(Pool.Rent(Chunk));
                int size = Math.Min(data.Length, Chunk - offset);
                data[..size].CopyTo(_blocks[^1].AsSpan(offset));
                data = data[size..];
                _count += size;
            }
        }
        public byte[] ToArray()
        {
            var result = GC.AllocateUninitializedArray<byte>(_count);
            int offset = 0;
            foreach (var block in _blocks)
            {
                int size = Math.Min(Chunk, _count - offset);
                block.AsSpan(0, size).CopyTo(result.AsSpan(offset));
                offset += size;
            }
            return result;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var block in _blocks) Pool.Return(block, clearArray: true);
                _blocks.Clear();
            }
            base.Dispose(disposing);
        }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Position { get => _count; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    // Synchronous only. The span points into a worker-owned DIB and never escapes it.
    private static CaptureResult? ReadCapturedPixels(Span<byte> pixels, uint pid,
        WindowZoomRect bounds, double radius, bool validateOnly)
    {
        WindowGeniePixels.PrepareOpaqueFrame(pixels, bounds.Width, bounds.Height, radius);
        if (!WindowGeniePixels.IsUsableFrame(pixels, bounds.Width, bounds.Height)) return null;
        if (validateOnly) return new(pid, null);
        return new(pid, EncodeFrame(pid, bounds, pixels, Interlocked.Increment(ref _captureSequence), null));
    }

    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
    private static void TrimFrozen()
    {
        long total=Frozen.Values.Sum(s=>(long)s.Bytes.Length);
        while(total>FrozenByteBudget&&Frozen.Count>0)
        {
            var oldest=Frozen.MinBy(p=>p.Value.Sequence);total-=oldest.Value.Bytes.Length;Frozen.Remove(oldest.Key);
        }
    }
    public static async Task<bool> PrepareSnapshotAsync(IntPtr source,WindowZoomRect bounds,bool allowDesktopCopy,bool requireFresh=false,int waitMilliseconds=350,bool validateOnly=false)
    {
        int generation=_snapshotGeneration;
        bool UseCached()=>!validateOnly&&!requireFresh&&generation==_snapshotGeneration&&HasUsableSnapshot(source);
        if(Win32WindowQuery.IsMinimized(source))return UseCached();
        bounds=ReadBounds(source)??bounds;
        if(allowDesktopCopy)
            try{if(PrimeSnapshot(source,bounds))return true;}catch(InvalidOperationException){}
        User32.GetWindowThreadProcessId(source,out uint pid);double radius=CornerRadius(source);
        var capture=Captures.GetOrStart(source,()=>
        {
            if(Volatile.Read(ref _snapshotGeneration)!=generation||Win32WindowQuery.IsMinimized(source)
                ||User32.GetWindowThreadProcessId(source,out uint currentPid)==0||currentPid!=pid)return null;
            try
            {
                using var pixels = GenieCompositeCanvas.Pixels.CaptureWindow(source, bounds);
                if (pixels == null) return null;
                var data = MemoryMarshal.AsBytes(pixels.Buffer[..(bounds.Width * bounds.Height)]);
                return ReadCapturedPixels(data, pid, bounds, radius, validateOnly);
            }
            catch(InvalidOperationException){return null;}
        });
        // A foreign renderer can hang in PrintWindow. Bound waiting and the
        // number of outstanding jobs; the worker owns its GDI resources.
        if(await Task.WhenAny(capture,Task.Delay(waitMilliseconds))!=capture)return UseCached();
        var result = await capture;
        if(generation!=_snapshotGeneration)return false;
        if(result!=null && User32.IsWindow(source) &&
            User32.GetWindowThreadProcessId(source,out uint actual)!=0 && actual==result.Process)
        {
            // Coalesced callers can share a full frame, never use a probe as a texture.
            if (result.Frame is { } frame) StoreSnapshot(source,frame);
            return validateOnly || result.Frame != null;
        }
        return UseCached();
    }
    private static void StoreSnapshot(IntPtr source,FrozenSource frame)
    {
        if(Frozen.TryGetValue(source,out var previous)&&previous.Process==frame.Process&&previous.Sequence>frame.Sequence)return;
        Live.RemoveAll(s => s.Handle == source &&
            (s.Frame.Process != frame.Process || s.Frame.Sequence <= frame.Sequence));
        Frozen[source]=frame;
        TrimFrozen();
    }
    private static async Task CompressLiveSnapshotAsync(IntPtr source,FrozenSource frame)
    {
        try
        {
            var compressed=await Task.Run(()=>FreezeSource(frame.Process,frame.Bounds,frame.Bytes,frame.Sequence));
            if(Frozen.TryGetValue(source,out var current)&&ReferenceEquals(current,frame))StoreSnapshot(source,compressed);
        }
        catch(IOException error){System.Diagnostics.Debug.WriteLine(error);}
    }
    private static FrozenSource? LatestSnapshot(IntPtr source, bool forRendering = false)
    {
        User32.GetWindowThreadProcessId(source,out uint pid);
        if(pid==0)return null;
        Frozen.TryGetValue(source,out var frozen);
        if(frozen?.Process!=pid||!frozen.Usable)frozen=null;
        var live=Live.FirstOrDefault(s=>s.Handle==source&&s.Frame.Process==pid);
        if (live == null || frozen != null && frozen.Sequence >= live.Frame.Sequence) return frozen;
        // Metadata probes must not allocate a texture. During an immediate click
        // take an independent copy instead of waiting for compression on the UI.
        return forRendering && live.Pending is { } pending
            ? live.Frame with { Bytes = MemoryMarshal.AsBytes(pending.Buffer).ToArray() }
            : live.Frame;
    }
    public static WindowZoomRect? ReadSnapshotBounds(IntPtr source)=>LatestSnapshot(source)?.Bounds;
    public static WindowZoomSurface? Create(IntPtr source,WindowZoomRect bounds,WindowZoomRect icon,DockEdge edge,bool minimize,bool checkPermission=true,bool showInitialFrame=true,bool refreshSnapshot=true)
    {
        if(!User32.IsWindow(source)||(!User32.IsWindowVisible(source)&&!Win32WindowQuery.IsMinimized(source))||!IsWindowEnabled(source))return null;
        if(checkPermission)WindowActivationPermission.Check(source);
        try
        {
            if(refreshSnapshot&&!Win32WindowQuery.IsMinimized(source))PrimeSnapshot(source,bounds);
            var snapshot=LatestSnapshot(source, forRendering: true);
            if(snapshot==null)return null;
            var decoded=snapshot.Decode();
            if(!WindowGeniePixels.IsUsableFrame(decoded,snapshot.Bounds.Width,snapshot.Bounds.Height))return null;
            var canvas=new GenieCompositeCanvas(bounds,icon,decoded,snapshot.Bounds);
            if(!Frozen.TryGetValue(source,out var stored)||stored.Sequence!=snapshot.Sequence||stored.Process!=snapshot.Process)
            {
                StoreSnapshot(source,snapshot);
                if(!snapshot.Compressed)_=CompressLiveSnapshotAsync(source,snapshot);
            }
            else TrimFrozen();
            var surface=new WindowZoomSurface(canvas,bounds,icon,edge);
            try{if(showInitialFrame)surface.Frame(minimize?0:1);return surface;}
            catch{surface.Dispose();throw;}
        }
        catch(Exception error) when(error is InvalidOperationException or IOException){return null;}
    }
    public static void PruneSnapshots()
    {
        bool Alive(IntPtr h,uint pid)=>User32.IsWindow(h)&&User32.GetWindowThreadProcessId(h,out uint actual)!=0&&actual==pid;
        Live.RemoveAll(s => !Alive(s.Handle, s.Frame.Process));
        foreach(var pair in Frozen.Where(p=>!Alive(p.Key,p.Value.Process)).ToArray())Frozen.Remove(pair.Key);
    }
    public static bool HasUsableSnapshot(IntPtr source)=>LatestSnapshot(source)!=null;
    public static WindowZoomSurface FromPixels(WindowZoomRect bounds,WindowZoomRect icon,DockEdge edge,byte[] pixels)
        =>new(new GenieCompositeCanvas(bounds,icon,pixels),bounds,icon,edge);
    public static IDisposable SuspendNativeTransitions(IntPtr source)=>new WindowGeniePresentation(source);
    public static void PresentFrame(){DwmFlush();}
    private static double CornerRadius(IntPtr source)
    {
        if(IsZoomed(source))return 0;
        if(DwmGetIntAttribute(source,33,out int preference,4)==0&&preference==1)return 0;
        return (preference==3?4:8)*GetDpiForWindow(source)/96d;
    }
    [DllImport("dwmapi.dll")]private static extern int DwmFlush();
    [DllImport("dwmapi.dll")]private static extern int DwmGetWindowAttribute(IntPtr window,int attribute,out RECT rect,int size);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]private static extern int DwmGetIntAttribute(IntPtr window,int attribute,out int value,int size);
    [DllImport("user32.dll")]private static extern bool IsZoomed(IntPtr window);
    [DllImport("user32.dll")]private static extern uint GetDpiForWindow(IntPtr window);
    public static void CheckAccess(IntPtr source)=>WindowActivationPermission.Check(source);
    public double RevealProgress {get;private set;}
    public void Frame(double progress,WindowZoomRect? target=null,double? auroraBend=null)
    {
        if(_disposed)return;
        if(progress<=0){RevealProgress=0;_canvas.DrawUndeformed(_source);return;}
        var mesh = auroraBend is { } bend
            ? AuroraSheet.Build(_source, target ?? _icon, progress, _edge, bend)
            : WindowGenieGeometry.CreateMesh(_source, target ?? _icon, progress, _edge);
        RevealProgress = mesh.Reveal;
        _canvas.Draw(mesh);
    }
    public void Dispose(){if(_disposed)return;_disposed=true;_canvas.Dispose();}
    public void SetDockLayer(IntPtr layer) => _canvas.DockLayer = layer;
    public void EnsureAboveSource(){if(!_disposed)_canvas.EnsureAboveSource();}
    public static WindowZoomRect? ReadBounds(IntPtr source)
    {
        if(!User32.IsWindow(source))return null;
        RECT rect;
        if(Win32WindowQuery.IsMinimized(source))
        {
            var placement=new Placement{Length=Marshal.SizeOf<Placement>()};
            if(!GetWindowPlacement(source,ref placement))return null;
            rect=placement.Normal;
            var monitor=new Monitor{Size=Marshal.SizeOf<Monitor>()};
            if(GetMonitorInfo(MonitorFromWindow(source,2),ref monitor))
            {
                if((placement.Flags&2)!=0)rect=monitor.Work;
                else
                {
                    // WINDOWPLACEMENT normal coordinates use the monitor workspace.
                    int dx=monitor.Work.Left-monitor.Bounds.Left,dy=monitor.Work.Top-monitor.Bounds.Top;
                    rect.Left+=dx;rect.Right+=dx;rect.Top+=dy;rect.Bottom+=dy;
                }
            }
        }
        else if(DwmGetWindowAttribute(source,9,out rect,Marshal.SizeOf<RECT>())!=0&&!GetWindowRect(source,out rect))return null;
        if(rect.Right-rect.Left<32||rect.Bottom-rect.Top<32)return null;
        return new(rect.Left,rect.Top,rect.Right-rect.Left,rect.Bottom-rect.Top);
    }
    [StructLayout(LayoutKind.Sequential)]private struct Placement{public int Length;public int Flags;public int Show;public POINT Min;public POINT Max;public RECT Normal;}
    [StructLayout(LayoutKind.Sequential)]private struct Monitor{public int Size;public RECT Bounds;public RECT Work;public uint Flags;}
    [DllImport("user32.dll")]private static extern bool GetWindowRect(IntPtr window,out RECT rect);
    [DllImport("user32.dll")]private static extern bool GetWindowPlacement(IntPtr window,ref Placement placement);
    [DllImport("user32.dll")]private static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32.dll")]private static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll")]private static extern IntPtr GetAncestor(IntPtr window,uint flags);
    [DllImport("user32.dll")]private static extern IntPtr MonitorFromWindow(IntPtr window,uint flags);
    [DllImport("user32.dll",EntryPoint="GetMonitorInfoW")]private static extern bool GetMonitorInfo(IntPtr monitor,ref Monitor info);
}
