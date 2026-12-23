using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Application;
using CedroModernDock.Infrastructure.Windows.Native;
using CedroModernDock.ViewModels;
namespace CedroModernDock.Views;
public partial class MainWindow
{
    protected virtual IntPtr ThumbnailDestination=>TryGetPlatformHandle() is {HandleDescriptor:"HWND"} platform?platform.Handle:IntPtr.Zero;
    protected virtual bool RegisterThumbnail(IntPtr destination,IntPtr source,out IntPtr thumbnail)=>DwmThumbnailInterop.Register(destination,source,out thumbnail);
    protected virtual bool QueryThumbnailSize(IntPtr thumbnail,out DwmThumbnailInterop.DwmSize size)=>DwmThumbnailInterop.QuerySourceSize(thumbnail,out size);
    protected virtual bool DrawThumbnail(IntPtr thumbnail,DwmThumbnailInterop.RECT dest,DwmThumbnailInterop.RECT source,bool visible)=>DwmThumbnailInterop.UpdateRegion(thumbnail,dest,source,visible);
    protected virtual void ReleaseThumbnail(IntPtr thumbnail)=>DwmThumbnailInterop.Unregister(thumbnail);
    internal static Rect ClipMinimizedThumbnail(Rect full,double reveal,DockEdge edge)
    {
        reveal=Math.Clamp(reveal,0,1);
        return edge switch
        {
            DockEdge.Top=>new(full.X,full.Bottom-full.Height*reveal,full.Width,full.Height*reveal),
            DockEdge.Left=>new(full.Right-full.Width*reveal,full.Y,full.Width*reveal,full.Height),
            DockEdge.Right=>new(full.X,full.Y,full.Width*reveal,full.Height),
            _=>new(full.X,full.Y,full.Width,full.Height*reveal)
        };
    }
    internal static Rect MinimizedThumbnailArea(Rect area)
    {
        return area.Deflate(1);
    }
    internal static Rect BadgePixelBounds(Rect logical, double scale)
    {
        // Round outwards once so adjacent DWM tiles share integral edges at fractional DPI.
        return new Rect(new Point(Math.Floor(logical.Left * scale), Math.Floor(logical.Top * scale)),
                        new Point(Math.Ceiling(logical.Right * scale), Math.Ceiling(logical.Bottom * scale)));
    }
    internal static Rect[] MinimizedThumbnailTiles(Rect area,Rect badge)
    {
        var clip=area.Intersect(badge);
        if(clip.Width<=0||clip.Height<=0)return new[]{area};
        return new[]{new Rect(area.Left,area.Top,area.Width,clip.Top-area.Top),
            new Rect(area.Left,clip.Bottom,area.Width,area.Bottom-clip.Bottom),
            new Rect(area.Left,clip.Top,clip.Left-area.Left,clip.Height),
            new Rect(clip.Right,clip.Top,area.Right-clip.Right,clip.Height)}.Where(r=>r.Width>=1&&r.Height>=1).ToArray();
    }
    private readonly Dictionary<IntPtr,List<IntPtr>> _minimizedThumbnails=new();
    private readonly Dictionary<IntPtr,DwmThumbnailInterop.DwmSize> _thumbnailSourceSizes=new();
    private readonly Avalonia.Threading.DispatcherTimer _thumbnailRefresh=new(){Interval=TimeSpan.FromMilliseconds(500)};
    private int _thumbnailRetries=3;
    private bool _thumbnailRecovering;
    private void ReleaseMinimizedThumbnail(IntPtr source)
    {
        _thumbnailSourceSizes.Remove(source);
        if(!_minimizedThumbnails.Remove(source,out var thumbnails))return;
        foreach(var thumbnail in thumbnails)ReleaseThumbnail(thumbnail);
    }
    private void InitializeMinimizedThumbnails()
    {
        LayoutUpdated+=(_,_)=>UpdateMinimizedThumbnails();
        Opened+=(_,_)=>UpdateMinimizedThumbnails();
        PropertyChanged+=(_,args)=>{if(args.Property==IsVisibleProperty||args.Property==OpacityProperty)UpdateMinimizedThumbnails();};
        PositionChanged+=(_,_)=>UpdateMinimizedThumbnails();
        _thumbnailRefresh.Tick+=(_,_)=>{_thumbnailRefresh.Stop();_thumbnailRecovering=true;try{UpdateMinimizedThumbnails();}finally{_thumbnailRecovering=false;}};
        Closed+=(_,_)=>{_thumbnailRefresh.Stop();foreach(var source in _minimizedThumbnails.Keys.ToArray())ReleaseMinimizedThumbnail(source);};
    }
    private void UpdateMinimizedThumbnails()
    {
        if(_committingDockLayout||_dockMorphMeasuring||_applyingAutoPosition)return;
        _thumbnailRefresh.Stop();if(!_thumbnailRecovering)_thumbnailRetries=3;
        var destination=ThumbnailDestination;
        if(_dockClosed||destination==IntPtr.Zero||DataContext is not MainWindowViewModel model)return;
        ApplyMonitorClip();
        bool visible=IsEffectivelyVisible&&Opacity>0&&VisibilityState!=DockVisibilityState.Hidden;
        bool retry=false;
        var buttons=this.FindControl<ItemsControl>("MinimizedItems")?.GetVisualDescendants().OfType<Button>().ToArray()??Array.Empty<Button>();
        var handles=buttons.Select(b=>((MinimizedWindowViewModel)b.DataContext!).Handle).ToHashSet();
        foreach(var stale in _minimizedThumbnails.Keys.Where(h=>!handles.Contains(h)).ToArray())
            ReleaseMinimizedThumbnail(stale);
        foreach(var button in buttons)
        {
            var item=(MinimizedWindowViewModel)button.DataContext!;
            if(!button.IsEffectivelyVisible){ReleaseMinimizedThumbnail(item.Handle);continue;}
            var area=button.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Name=="WindowThumbnail");
            if(area==null||area.Bounds.Width<1||area.TransformToVisual(this) is not {} matrix){ReleaseMinimizedThumbnail(item.Handle);continue;}
            if(!_minimizedThumbnails.TryGetValue(item.Handle,out var thumbnails))
            {
                if(!RegisterThumbnail(destination,item.Handle,out var first)){retry=true;continue;}
                _minimizedThumbnails[item.Handle]=thumbnails=new(){first};
            }
            var badge=button.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Name=="WindowBadge");
            if(badge==null||badge.TransformToVisual(this) is not {} badgeMatrix){ReleaseMinimizedThumbnail(item.Handle);continue;}
            // Keep the glyph in WindowCard. Only DWM picture tiles are native,
            // all targeting the Dock HWND. No owned popup can outlive or
            // independently rise above the glass, hit region or fullscreen app.
            var rect=MinimizedThumbnailArea(new Rect(area.Bounds.Size).TransformToAABB(matrix));
            if(rect.Width<1||rect.Height<1){ReleaseMinimizedThumbnail(item.Handle);continue;}
            bool queried=QueryThumbnailSize(thumbnails[0],out var size)&&size.Cx>0&&size.Cy>0;
            if(queried)_thumbnailSourceSizes[item.Handle]=size;
            else
            {
                retry=true;
                // Minimize/restore can transiently invalidate the size query
                // without invalidating the registered compositor visual.
                if(!_thumbnailSourceSizes.TryGetValue(item.Handle,out size))continue;
            }
            {
                double ratio=Math.Min(rect.Width/size.Cx,rect.Height/size.Cy);
                rect=new Rect(rect.Center.X-size.Cx*ratio/2,rect.Center.Y-size.Cy*ratio/2,size.Cx*ratio,size.Cy*ratio);
            }
            var full=new Rect(Math.Round(rect.Left*RenderScaling),Math.Round(rect.Top*RenderScaling),Math.Max(1,Math.Round(rect.Width*RenderScaling)),Math.Max(1,Math.Round(rect.Height*RenderScaling)));
            var badgeRect=new Rect(badge.Bounds.Size).TransformToAABB(badgeMatrix);
            var mask = BadgePixelBounds(badgeRect, RenderScaling);
            var card=button.GetVisualDescendants().OfType<Grid>().FirstOrDefault(g=>g.Name=="WindowCard");
            bool cardVisible=visible&&(card?.Opacity??1)>0;
            double reveal=1;
            if(_genieRuns.TryGetValue(item.Handle,out var run)){reveal=run.Timeline.Minimize?run.Reveal:0;cardVisible&=reveal>0;}
            var visibleArea=ClipMinimizedThumbnail(full,reveal,_triggerEdge);
            badge.Opacity = cardVisible && (reveal >= 1 || visibleArea.Intersects(mask)) ? 1 : 0;
            var tiles=MinimizedThumbnailTiles(full,mask)
                .Select(tile=>tile.Intersect(visibleArea)).Where(tile=>tile.Width>=1&&tile.Height>=1).ToArray();
            while(thumbnails.Count<tiles.Length){if(!RegisterThumbnail(destination,item.Handle,out var added))break;thumbnails.Add(added);}
            while(thumbnails.Count>Math.Max(1,tiles.Length)){ReleaseThumbnail(thumbnails[^1]);thumbnails.RemoveAt(thumbnails.Count-1);}
            bool failed=false;
            for(int i=0;i<thumbnails.Count;i++)
            {
                if(i>=tiles.Length){failed|=!DrawThumbnail(thumbnails[i],default,default,false);continue;}
                var tile=tiles[i];
                int SourceX(double x)=>(int)Math.Round((x-full.Left)*size.Cx/full.Width);
                int SourceY(double y)=>(int)Math.Round((y-full.Top)*size.Cy/full.Height);
                var source=new DwmThumbnailInterop.RECT{Left=SourceX(tile.Left),Top=SourceY(tile.Top),Right=SourceX(tile.Right),Bottom=SourceY(tile.Bottom)};
                if(source.Right<=source.Left||source.Bottom<=source.Top){failed|=!DrawThumbnail(thumbnails[i],default,default,false);continue;}
                var dest=new DwmThumbnailInterop.RECT{Left=(int)tile.Left,Top=(int)tile.Top,Right=(int)tile.Right,Bottom=(int)tile.Bottom};
                failed|=!DrawThumbnail(thumbnails[i],dest,source,cardVisible);
            }
            if(failed){ReleaseMinimizedThumbnail(item.Handle);retry=true;}
        }
        // DWM updates live pixels itself. Only transient native failures need
        // bounded retries; idle/hidden Docks never poll thumbnail geometry.
        if(retry&&visible&&_thumbnailRetries-->0)_thumbnailRefresh.Start();
    }
    private async void OnMinimizedWindowClicked(object? sender,Avalonia.Interactivity.RoutedEventArgs args)
    {
        if(_sorting||sender is not Button button||button.DataContext is not MinimizedWindowViewModel item||_appServices==null)return;
        var window = new WindowInfo(item.Handle,item.Label);
        await StartWindowZoom(button,window,false,()=>_appServices.WindowPreviewService.Activate(window));
    }
    private MenuItem WindowChoice(WindowInfo window, Button? button, bool minimized)
    {
        var entry = new MenuItem { Header = string.IsNullOrWhiteSpace(window.Title) ? "无标题窗口" : window.Title };
        if (minimized) entry.Icon = new TextBlock { Text = "◇" };
        entry.Click += async (_,_) => await StartWindowZoom(button,window,false,()=>_appServices!.WindowPreviewService.Activate(window));
        return entry;
    }
}
