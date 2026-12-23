using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
using CedroModernDock.Views;
using System.Reflection;

namespace CedroModernDock.Tests;
public partial class DockSectionsTests
{
    [AvaloniaFact]
    public void AuroraFrameUsesIndependentTileSizeAndPinnedAndRunningMenus()
    {
        var repo = new Memory();
        repo.Model.AutoHide = new() { Enabled = false, DisplayMode = DockDisplayMode.AlwaysVisible };
        var services = Services(new(repo));
        var model = new MainWindowViewModel(services);
        var window = new MainWindow { DataContext = model };
        window.SetAppServices(services);
        window.Show();
        try
        {
            model.UpdateDockUI();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var tile = window.GetVisualDescendants().OfType<Button>().First(b=>b.DataContext is DockItemViewModel);
            var launch = window.FindControl<Button>("LaunchpadButton")!;
            Assert.Equal(48, tile.Bounds.Width, 1);
            Assert.Equal(64,tile.TranslatePoint(default,window)!.Value.X-launch.TranslatePoint(default,window)!.Value.X,1);
            Assert.Equal(80,window.FindControl<Border>("DockSurface")!.Bounds.Height,1);
            Assert.True(window.FindControl<AuroraFloor>("AuroraMaterial")!.IsVisible);
            var method = typeof(MainWindow).GetMethod("BuildAuroraMenu",BindingFlags.Instance|BindingFlags.NonPublic)!;
            var menu = (ContextMenu)method.Invoke(window,[null,typeof(MainWindow).Assembly.Location,"Tool",null,new List<WindowInfo>{new((IntPtr)755,"Report")}])!;
            var rows = menu.Items.OfType<MenuItem>().ToArray();
            Assert.Equal("Report",rows[0].Header);
            Assert.DoesNotContain(rows, row => row.Header?.ToString() == "选项");
            Assert.Equal("保留在程序坞",rows[1].Header);
            Assert.Equal("在文件资源管理器中显示",rows[2].Header);
            Assert.Equal("属性",rows[3].Header);
            Assert.Contains(rows,i=>i.Header?.ToString()=="最小化");
            var pin = (ContextMenu)method.Invoke(window,[repo.Model.Items[0],"tool.exe","Tool",null,new List<WindowInfo>()])!;
            Assert.Equal("从程序坞移除",pin.Items.OfType<MenuItem>().First().Header);
            repo.Model.AuroraOptions = new() { IconSize = 33, Gap = 10 };
            model.UpdateDockUI();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(window.FindControl<AuroraFloor>("AuroraMaterial")!.IsVisible);
            Assert.Equal(33, tile.Bounds.Width, 1);
            Assert.Equal(43,tile.TranslatePoint(default,window)!.Value.X-launch.TranslatePoint(default,window)!.Value.X,1);
        }
        finally { window.Close(); model.Shutdown(); }
    }
}
public class AuroraRebuildTests
{
    [Theory]
    [InlineData(-20)]
    [InlineData(0)]
    [InlineData(80)]
    [InlineData(120)]
    public void TransparencyIsFixedForAllSavedValues(int value)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(new { auroraOptions = new { transparency = value } });
        var dock = System.Text.Json.JsonSerializer.Deserialize<DockModel>(json)!;
        Assert.Equal(80, dock.EffectiveAuroraOptions.Transparency);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"auroraGlass":false,"frostedTransparency":85,"Wave":{"Enabled":false}}""")]
    public void OldThemeKeysCannotOverrideAuroraDefaults(string json)
    {
        var dock = System.Text.Json.JsonSerializer.Deserialize<DockModel>(json)!;
        Assert.Equal(AuroraDockOptions.Default, dock.EffectiveAuroraOptions);
        var saved = System.Text.Json.JsonSerializer.Serialize(dock);
        Assert.DoesNotContain("auroraGlass", saved);
        Assert.DoesNotContain("frostedTransparency", saved);
        Assert.DoesNotContain("\"Wave\"", saved);
    }

    [Fact] public void ReferencePeakMatchesSampleAndNeighborsNeverOverlap()
    {
        var lens = new AuroraMotion.Lens(0,64,1.16);
        Assert.Equal(103.68,48*lens.Tile(0).Scale,3);
        Assert.Equal(1,lens.Tile(256).Scale,6);
        for (int x=-300;x<=300;x++)
        {
            var a=lens.Tile(x);
            var b=lens.Tile(x+64);
            Assert.True(x+a.Offset+24*a.Scale <= x+64+b.Offset-24*b.Scale);
        }
        Assert.Equal(3,AuroraMotion.Dot(32));
        Assert.Equal(4,AuroraMotion.Dot(33));
        Assert.Equal(0,AuroraMotion.Launch(0));
        Assert.Equal(1,AuroraMotion.Launch(.5));
        Assert.Equal(0,AuroraMotion.Launch(1));
    }

    [Theory]
    [InlineData(DockEdge.Left)]
    [InlineData(DockEdge.Right)]
    [InlineData(DockEdge.Top)]
    [InlineData(DockEdge.Bottom)]
    public void SheetHasExactEndsOrderedUvsAndReversibleSlot(DockEdge edge)
    {
        var window=new WindowZoomRect(-200,100,1250,790);
        var target=edge switch {
            DockEdge.Bottom=>new WindowZoomRect(900,1010,48,30),
            DockEdge.Top=>new WindowZoomRect(670,5,48,30),
            DockEdge.Left=>new WindowZoomRect(-1920,650,32,48),
            _=>new WindowZoomRect(1010,400,32,48)};
        for(int frame=0;frame<=100;frame++)
        {
            double t=frame/100d;
            var mesh=AuroraSheet.Build(window,target,t,edge,1);
            var rows=mesh.Rows;
            Assert.InRange(rows.Length,2,129);
            Assert.Equal(0,rows[0].Texture,6);
            Assert.Equal(1,rows[^1].Texture,6);
            for(int i=1;i<rows.Length;i++)
            {
                Assert.True(rows[i].Axis>rows[i-1].Axis);
                Assert.True(rows[i].Right>rows[i].Left);
                Assert.True(rows[i].Texture>rows[i-1].Texture);
            }
            Assert.Equal(AuroraMotion.Slot(t,true),1-AuroraMotion.Slot(1-t,false),6);
            if(frame!=0 && frame!=100) continue;
            var r=frame==0 ? window : target;
            Assert.Equal(mesh.Horizontal?r.Y:r.X,rows[0].Axis,4);
            Assert.Equal(mesh.Horizontal?r.Y+r.Height:r.X+r.Width,rows[^1].Axis,4);
            Assert.All(rows,row=>Assert.Equal(mesh.Horizontal?r.Width:r.Height,row.Right-row.Left,4));
            Assert.Equal(t,mesh.Reveal,5);
        }
    }
}
