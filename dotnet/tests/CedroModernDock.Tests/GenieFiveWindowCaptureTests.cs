using System.Collections;
using System.Reflection;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Infrastructure.Windows.Native;

namespace CedroModernDock.Tests;

[CollectionDefinition("Genie five window capture",DisableParallelization=true)]
public class GenieFiveWindowCaptureCollection { }

[Collection("Genie five window capture")]
public class GenieFiveWindowCaptureTests
{
    private delegate void Compact(Span<uint> pixels, int stride, int x, int y, int width, int height);

    [Theory]
    [InlineData(0, 0, 120, 100)]
    [InlineData(8, 0, 104, 92)]
    [InlineData(0, 7, 120, 90)]
    [InlineData(5, 8, 110, 87)]
    public void NativeCropMatchesIndependentRows(int x, int y, int width, int height)
    {
        var pixels = Enumerable.Range(0,120*100).Select(i => (uint)i).ToArray();
        var expected = Enumerable.Range(y,height)
            .SelectMany(row => pixels.Skip(row*120+x).Take(width)).ToArray();
        var type = typeof(WindowZoomSurface).Assembly
            .GetType("CedroModernDock.Infrastructure.Windows.Native.GenieCompositeCanvas+Pixels")!;
        var crop = type.GetMethod("CompactRows",BindingFlags.NonPublic|BindingFlags.Static)!
            .CreateDelegate<Compact>();
        crop(pixels,120,x,y,width,height);
        Assert.Equal(expected,pixels[..(width*height)]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ChunkedFramesPreserveHighEntropyAndPartialBlocks(bool random)
    {
        var area = new WindowZoomRect(-80,-240,757,511);
        var source = new byte[area.Width*area.Height*4];
        new Random(214).NextBytes(source);
        if (!random) source.AsSpan(source.Length/3).Clear();
        var method = typeof(WindowZoomSurface).GetMethod("FreezeSource",BindingFlags.Static|BindingFlags.NonPublic)!;
        var frame = method.Invoke(null,new object[]{1u,area,source,7L})!;
        var bytes = (byte[])frame.GetType().GetProperty("Bytes")!.GetValue(frame)!;
        if(random) Assert.Same(source,bytes);
        else Assert.InRange(bytes.Length,65537,source.Length-1);
        Assert.Equal(source,(byte[])frame.GetType().GetMethod("Decode")!.Invoke(frame,null)!);
    }

    [Fact]
    public void SnapshotIncludesCurrentProcessAndExecutable()
    {
        uint id = (uint)Environment.ProcessId;
        var processes = RuntimeProcessSnapshot.Capture(new[]{id,id});
        Assert.True(processes.ContainsKey(id));
        var path = ShellApplicationIds.NormalizeExecutablePath(Environment.ProcessPath!);
        Assert.Equal(path,processes[id].Path,ignoreCase:true);
        Assert.Contains(path,RuntimeProcessSnapshot.FindMatchingExecutables(new[]{path}));
    }

    [Fact]
    public void AnimationBorrowsTheOriginalFullResolutionFrame()
    {
        var bounds = new WindowZoomRect(0,0,1920,1080);
        var pixels = new byte[bounds.Width*bounds.Height*4];
        using var surface = WindowZoomSurface.FromPixels(bounds,new(0,0,48,48),DockEdge.Bottom,pixels);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var canvas = typeof(WindowZoomSurface).GetField("_canvas",flags)!.GetValue(surface)!;
        Assert.Same(pixels,canvas.GetType().GetField("_source",flags)!.GetValue(canvas));
        Assert.Throws<InvalidOperationException>(() => WindowZoomSurface.FromPixels(bounds,
            new(0,0,48,48),DockEdge.Bottom,new byte[4]));
    }

    [Fact]
    public void PromotionProtectsPixelsFromFutureCaptureReuse()
    {
        var type = typeof(WindowZoomSurface);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var live = (IList)type.GetField("Live",flags)!.GetValue(null)!;
        var frozen = (IDictionary)type.GetField("Frozen",flags)!.GetValue(null)!;
        var handle = (IntPtr)42;
        var frameType = type.GetNestedType("FrozenSource",BindingFlags.NonPublic)!;
        var liveType = type.GetNestedType("LiveSource",BindingFlags.NonPublic)!;
        object Frame(long sequence) => Activator.CreateInstance(frameType,1u,
            new WindowZoomRect(0,0,64,64),new byte[64*64*4],sequence)!;
        var publish = type.GetMethod("StoreSnapshot",flags)!;
        WindowZoomSurface.ClearSnapshots();
        try
        {
            var first = Frame(1);
            live.Add(Activator.CreateInstance(liveType,handle,first,0L));
            publish.Invoke(null,new object[]{handle,first});
            Assert.Empty(live);
            Assert.Same(first,frozen[handle]);
            live.Add(Activator.CreateInstance(liveType,handle,Frame(2),0L));
            publish.Invoke(null,new object[]{handle,Frame(1)});
            Assert.Single(live);
        }
        finally { WindowZoomSurface.ClearSnapshots(); }
    }

    private delegate object? ReadCapture(Span<byte> bytes, uint pid, WindowZoomRect area,
        double radius, bool validateOnly);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CaptureProbeRejectsPlaceholdersAndColdFramesOwnTheirBytes(bool checkOnly)
    {
        var read = typeof(WindowZoomSurface).GetMethod("ReadCapturedPixels",
            BindingFlags.NonPublic | BindingFlags.Static)!.CreateDelegate<ReadCapture>();
        var rect = new WindowZoomRect(-128,0,128,96);
        var data = new byte[rect.Width*rect.Height*4];
        Assert.Null(read(data,1,rect,8,checkOnly));
        new Random(134).NextBytes(data);
        var expected = data.ToArray();
        WindowGeniePixels.PrepareOpaqueFrame(expected,rect.Width,rect.Height,8);
        var result = read(data,1,rect,8,checkOnly);
        Assert.NotNull(result);
        var frame = result.GetType().GetProperty("Frame")!.GetValue(result);
        if (checkOnly) { Assert.Null(frame); return; }
        Assert.NotNull(frame);
        Array.Clear(data);
        Assert.Equal(expected,(byte[])frame.GetType().GetMethod("Decode")!.Invoke(frame,null)!);
    }

    [Fact]
    public void AFullSizeWarmProbeDoesNotAllocateAScreenBuffer()
    {
        var read = typeof(WindowZoomSurface).GetMethod("ReadCapturedPixels",
            BindingFlags.NonPublic | BindingFlags.Static)!.CreateDelegate<ReadCapture>();
        var rect = new WindowZoomRect(0,0,2560,1440);
        var data = new byte[rect.Width*rect.Height*4];
        Array.Fill<byte>(data, 255, 0, data.Length/2);
        Assert.NotNull(read(data,1,rect,0,true));
        long before = GC.GetAllocatedBytesForCurrentThread();
        var result = read(data,1,rect,0,true);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.NotNull(result);
        Assert.InRange(allocated,0,4096);
    }

    [Fact]
    public void ExpiryKeepsMinimizedWindowsAndDropsRestoredOnes()
    {
        var visible = User32.CreateWindowEx(0x08000080,"STATIC","",0x90000000,
            -32000,-32000,64,64,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        var minimized = User32.CreateWindowEx(0x08000080,"STATIC","",0xb0000000,
            -32000,-32000,64,64,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        try
        {
            WindowZoomSurface.ClearSnapshots();
            var type=typeof(WindowZoomSurface);
            var frozen=(IDictionary)type.GetField("Frozen",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)!;
            var frame=type.GetNestedType("FrozenSource",BindingFlags.NonPublic)!;
            foreach (var hwnd in new[]{visible,minimized})
            {
                Assert.NotEqual(IntPtr.Zero,hwnd);
                User32.GetWindowThreadProcessId(hwnd,out uint pid);
                frozen.Add(hwnd,Activator.CreateInstance(frame,pid,new WindowZoomRect(0,0,64,64),new byte[16384],1L));
            }
            WindowZoomSurface.ReleaseIdlePreloads();
            Assert.False(frozen.Contains(visible));
            Assert.True(frozen.Contains(minimized));
        }
        finally
        {
            WindowZoomSurface.ClearSnapshots();
            if(visible!=IntPtr.Zero) User32.DestroyWindow(visible);
            if(minimized!=IntPtr.Zero) User32.DestroyWindow(minimized);
        }
    }

    [Fact]
    public void FullSizeFrameCompressionPreservesEveryPixel()
    {
        const int width=2560,height=1600;
        var pixels=new byte[width*height*4];
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)
        {
            int i=(y*width+x)*4;
            pixels[i]=(byte)(x/16);pixels[i+1]=(byte)(y/16);pixels[i+2]=220;pixels[i+3]=255;
        }
        var encode=typeof(WindowZoomSurface).GetMethod("FreezeSource",BindingFlags.Static|BindingFlags.NonPublic)!;
        var encoded=encode.Invoke(null,new object[]{(uint)Environment.ProcessId,new WindowZoomRect(0,0,width,height),pixels,1L})!;
        var bytes=(byte[])encoded.GetType().GetProperty("Bytes")!.GetValue(encoded)!;
        Assert.True(bytes.Length<pixels.Length/4);
        Assert.Equal(pixels,(byte[])encoded.GetType().GetMethod("Decode")!.Invoke(encoded,null)!);
    }

    [Fact]
    public void ByteBudgetEvictsOldestCaptureRatherThanDictionaryInsertionOrder()
    {
        WindowZoomSurface.ClearSnapshots();
        try
        {
            var type=typeof(WindowZoomSurface);
            var frozen=(IDictionary)type.GetField("Frozen",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)!;
            var frame=type.GetNestedType("FrozenSource",BindingFlags.NonPublic)!;
            var bytes=new byte[2048*1536*4]; // Five logical 12 MiB frames exceed the 48 MiB budget.
            for(int i=5;i>=1;i--)frozen.Add((IntPtr)i,Activator.CreateInstance(frame,(uint)Environment.ProcessId,new WindowZoomRect(0,0,2048,1536),bytes,(long)i));
            type.GetMethod("TrimFrozen",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,null);
            Assert.False(frozen.Contains((IntPtr)1));
            Assert.True(frozen.Contains((IntPtr)5));Assert.Equal(4,frozen.Count);
        }
        finally{WindowZoomSurface.ClearSnapshots();}
    }

    [Fact]
    public void UsingAFifthFrameDoesNotDiscardOtherValidWindowFrames()
    {
        var windows=Enumerable.Range(0,5).Select(_=>User32.CreateWindowEx(0x08000080,"STATIC","",0x90000000,
            -32000,-32000,64,64,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero)).ToArray();
        try
        {
            WindowZoomSurface.ClearSnapshots();
            var type=typeof(WindowZoomSurface);
            var frozen=(IDictionary)type.GetField("Frozen",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)!;
            var frame=type.GetNestedType("FrozenSource",BindingFlags.NonPublic)!;
            var bounds=new WindowZoomRect(0,0,64,64);
            var pixels=new byte[64*64*4];
            for(int y=0;y<64;y++)for(int x=0;x<64;x++)
            {
                int i=(y*64+x)*4;pixels[i+3]=255;
                if(x<32)pixels[i]=pixels[i+1]=pixels[i+2]=255;
            }
            // Seed validated content, so this regression isolates retention
            // from another application's ability to implement PrintWindow.
            for(int i=0;i<windows.Length;i++)
            {
                Assert.NotEqual(IntPtr.Zero,windows[i]);
                User32.GetWindowThreadProcessId(windows[i],out uint pid);
                frozen.Add(windows[i],Activator.CreateInstance(frame,pid,bounds,pixels,(long)i+1));
            }
            Assert.All(windows,h=>Assert.True(WindowZoomSurface.HasUsableSnapshot(h)));
            using var sheet=WindowZoomSurface.Create(windows[^1],bounds,new(80,0,32,32),DockEdge.Bottom,false,
                showInitialFrame:false,refreshSnapshot:false);
            Assert.NotNull(sheet);
            Assert.All(windows,h=>Assert.True(WindowZoomSurface.HasUsableSnapshot(h)));
        }
        finally{WindowZoomSurface.ClearSnapshots();foreach(var h in windows)if(h!=IntPtr.Zero)User32.DestroyWindow(h);}
    }
}
