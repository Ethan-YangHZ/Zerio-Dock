using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
using CedroModernDock.Views;
namespace CedroModernDock.Tests;
public partial class DockSectionsTests
{
    [AvaloniaFact]
    public void StartupIgnoresLegacyDynamicCoordinates()
    {
        var repo=new Memory();repo.Model.PositioningMode=DockPositioningMode.DYNAMIC;repo.Model.BottomFlush=false;repo.Model.SetDockPosition(240,180);repo.Model.AutoHide=new(){Enabled=false};repo.Model.AuroraOptions=new(){MagnificationEnabled=false};
        var services=Services(new(repo));var vm=new MainWindowViewModel(services);var window=new MorphWindow{DataContext=vm};window.SetAppServices(services);window.Show();vm.UpdateDockUI();vm.Shutdown();
        try
        {
            Dispatcher.UIThread.RunJobs();window.UpdateLayout();PresentationFrame(window,1000);
            var origin=window.FindControl<Border>("DockBar")!.TranslatePoint(default,window)??default;
            var bar = window.FindControl<Border>("DockBar")!;
            var bounds = window.Screens.Primary!.Bounds;
            var scale = window.RenderScaling;
            Assert.InRange(Math.Abs(window.Position.X+(origin.X+bar.Bounds.Width/2)*scale-(bounds.X+bounds.Width/2d)),0,1);
            Assert.InRange(Math.Abs(window.Position.Y+(origin.Y+bar.Bounds.Height)*scale-bounds.Bottom),0,1);
        }
        finally{window.Close();vm.Shutdown();}
    }
    [AvaloniaTheory][InlineData(false)][InlineData(true)]
    public void ContentChangesDoNotResizeTheNativeRenderHost(bool vertical)
    {
        var repo=new Memory();repo.Model.VerticalDock=vertical;repo.Model.AutoHide=new(){Enabled=false,DisplayMode=DockDisplayMode.AlwaysVisible};repo.Model.AuroraOptions=new(){MagnificationEnabled=false};var services=Services(new(repo));var vm=new MainWindowViewModel(services);var window=new MorphWindow{DataContext=vm};window.SetAppServices(services);window.Show();vm.UpdateDockUI();vm.Shutdown();
        try
        {
            Dispatcher.UIThread.RunJobs();window.UpdateLayout();PresentationFrame(window,1000);
            FlightCall(window,"FitDockToAvailableSize",new Size(1920,1080));window.UpdateLayout();
            var host=new Size(window.Width,window.Height);var bar=window.FindControl<Border>("DockBar")!;double small=vertical?bar.Bounds.Height:bar.Bounds.Width;
            PixelRect Backing(int width)=>(PixelRect)typeof(GlassSurface).GetMethod("BackingBounds",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,new object[]{window,new PixelRect(bar.PointToScreen(default),new PixelSize(width,50))})!;
            var backing=Backing(100);
            for(int i=0;i<20;i++)vm.MinimizedWindows.Add(new((IntPtr)(2200+i),@"D:\Apps\host.exe","Doc"+i));
            typeof(MainWindowViewModel).GetMethod("NotifyRightSection",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(vm,null);
            FlightCall(window,"FitDockToAvailableSize",new Size(1920,1080));window.UpdateLayout();
            Assert.Equal(host,new Size(window.Width,window.Height));Assert.True((vertical?bar.Bounds.Height:bar.Bounds.Width)>small);
            Assert.Equal(backing.Size,Backing(500).Size);
            vm.MinimizedWindows.Clear();typeof(MainWindowViewModel).GetMethod("NotifyRightSection",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(vm,null);FlightCall(window,"FitDockToAvailableSize",new Size(1920,1080));window.UpdateLayout();
            Assert.Equal(host,new Size(window.Width,window.Height));Assert.Equal(small,vertical?bar.Bounds.Height:bar.Bounds.Width,3);
            FlightCall(window,"UpdateWaveSurface");
            var presentation=(Rect)typeof(MainWindow).GetMethod("DockPresentationBounds",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,null)!;
            Assert.True((vertical?presentation.Height:presentation.Width)<(vertical?window.ClientSize.Height:window.ClientSize.Width));
            var origin=bar.TranslatePoint(default,window)??default;
            Assert.True(presentation.Contains(new Rect(origin,bar.Bounds.Size)));
        }
        finally{window.Close();vm.Shutdown();}
    }
    [AvaloniaFact]public void RepeatedPositionRefreshWithoutContentChangeDoesNotStartAnotherBusyAnimation()
    {
        var repo=new Memory();repo.Model.AutoHide=new(){Enabled=false,DisplayMode=DockDisplayMode.AlwaysVisible};repo.Model.AuroraOptions=new(){MagnificationEnabled=false};var services=Services(new(repo));var vm=new MainWindowViewModel(services);var window=new MorphWindow{DataContext=vm};window.SetAppServices(services);window.Show();vm.UpdateDockUI();
        vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)2100,"App",@"D:\Apps\unchanged.exe",IsMinimized:true)});vm.Shutdown();
        try
        {
            Dispatcher.UIThread.RunJobs();window.UpdateLayout();PresentationFrame(window,1000);
            for(int i=0;i<4;i++)
            {
                FlightCall(window,"CaptureDockMorph");FlightCall(window,"StartDockMorph");
                Assert.False((bool)typeof(MainWindow).GetField("_dockMorphActive",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!);
            }
        }
        finally{window.Close();vm.Shutdown();}
    }
    [AvaloniaFact]public void AnOffscreenDockDoesNotStartALayoutAnimationThatCanHoldAutoHideBusy()
    {
        var repo=new Memory();repo.Model.AutoHide=new(){Enabled=false,DisplayMode=DockDisplayMode.AlwaysVisible};var services=Services(new(repo));var vm=new MainWindowViewModel(services);var window=new MorphWindow{DataContext=vm};window.SetAppServices(services);window.Show();vm.UpdateDockUI();vm.Shutdown();
        try
        {
            Dispatcher.UIThread.RunJobs();window.UpdateLayout();PresentationFrame(window,1000);
            var controller=(AutoHideController)typeof(MainWindow).GetField("_autoController",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!;
            controller.Configure(new(DockDisplayMode.AutoHide,0,0,0,0,false),0);controller.Hide(0);
            FlightCall(window,"CaptureDockMorph");
            Assert.Null(typeof(MainWindow).GetField("_dockMorphSnapshot",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window));
        }
        finally{window.Close();vm.Shutdown();}
    }
    [AvaloniaFact]public void OrdinaryWindowListRefreshDoesNotStartAGroupOfIncomingFlights()
    {
        var repo=new Memory();repo.Model.AutoHide=new(){Enabled=false,DisplayMode=DockDisplayMode.AlwaysVisible};repo.Model.AuroraOptions=new(){MagnificationEnabled=false};var services=Services(new(repo));var vm=new MainWindowViewModel(services);var window=new MorphWindow{DataContext=vm};window.SetAppServices(services);window.Show();vm.UpdateDockUI();
        try
        {
            vm.ApplyRunningWindows(Enumerable.Range(0,6).Select(i=>new RunningWindowInfo((IntPtr)(1900+i),"Doc"+i,$@"D:\Apps\refresh{i}.exe",IsMinimized:true)).ToArray());vm.Shutdown();Dispatcher.UIThread.RunJobs();window.UpdateLayout();
            Assert.Empty((System.Collections.IDictionary)typeof(MainWindow).GetField("_genieRuns",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!);
        }
        finally{window.Close();vm.Shutdown();}
    }
    private static void PresentationFrame(MorphWindow window,double now)
    {
        window.Now=now;FlightCall(window,"RenderDockMorph",typeof(MainWindow).GetField("_dockMorphGeneration",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!);
    }
    [AvaloniaTheory][InlineData(false)][InlineData(true)]public void OrdinaryReflowNeverCompensatesTheHostsAutoHideAxis(bool vertical)
    {
        var repo=new Memory();repo.Model.VerticalDock=vertical;repo.Model.AutoHide=new(){Enabled=false,DisplayMode=DockDisplayMode.AlwaysVisible};repo.Model.AuroraOptions=new(){MagnificationEnabled=false};
        var services=Services(new(repo));var vm=new MainWindowViewModel(services);var window=new MorphWindow{DataContext=vm};window.SetAppServices(services);window.Show();vm.UpdateDockUI();vm.Shutdown();
        try
        {
            Dispatcher.UIThread.RunJobs();window.UpdateLayout();PresentationFrame(window,1000);
            FlightCall(window,"CaptureDockMorph");window.Position+=vertical?new PixelVector(40,0):new PixelVector(0,40);FlightCall(window,"StartDockMorph");
            for(int frame=0;frame<16;frame++)
            {
                PresentationFrame(window,1000+frame*16);
                foreach(var button in window.GetVisualDescendants().OfType<Button>().Where(b=>b.DataContext is DockItemViewModel||b.Name=="LaunchpadButton"))
                {var matrix=((TransformGroup)button.RenderTransform!).Children.OfType<MatrixTransform>().Single().Matrix;Assert.Equal(0,vertical?matrix.M31:matrix.M32,5);}
                var bar=window.FindControl<Border>("DockBar")!;var surface=window.FindControl<Border>("DockSurface")!;
                var origin=bar.TranslatePoint(default,window)!.Value;
                Assert.Equal(vertical?origin.X:origin.Y,vertical?surface.Bounds.X:surface.Bounds.Y,4);
            }
        }
        finally{window.Close();vm.Shutdown();}
    }
    [AvaloniaFact]public void CollapsedThumbnailSectionCannotLeaveNativePicturesVisible()
    {
        var repo=new Memory();repo.Model.AutoHide=new(){Enabled=false,DisplayMode=DockDisplayMode.AlwaysVisible};var services=Services(new(repo));var vm=new MainWindowViewModel(services);var window=new ThumbnailWindow{DataContext=vm};window.SetAppServices(services);window.Show();
        try
        {
            vm.UpdateDockUI();vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)1700,"Document",@"D:\Apps\present.exe",IsMinimized:true)});vm.Shutdown();Dispatcher.UIThread.RunJobs();window.UpdateLayout();
            FlightCall(window,"UpdateMinimizedThumbnails");Assert.True(window.PictureVisible);
            window.FindControl<ItemsControl>("MinimizedItems")!.IsVisible=false;
            FlightCall(window,"UpdateMinimizedThumbnails");Assert.False(window.PictureVisible);
        }
        finally{window.Close();vm.Shutdown();}
    }
    [AvaloniaFact]public void InterruptedShrinkReleasesTheOldHostBufferAndMatchesRemainingContent()
    {
        var repo=new Memory();repo.Model.AutoHide=new(){Enabled=false,DisplayMode=DockDisplayMode.AlwaysVisible};repo.Model.AuroraOptions=new(){MagnificationEnabled=false};var services=Services(new(repo));var vm=new MainWindowViewModel(services);var window=new MorphWindow{DataContext=vm};window.SetAppServices(services);window.Show();vm.UpdateDockUI();vm.Shutdown();
        try
        {
            for(int i=0;i<8;i++)vm.MinimizedWindows.Add(new((IntPtr)(1800+i),@"D:\Apps\present.exe","Doc"+i));
            typeof(MainWindowViewModel).GetMethod("NotifyRightSection",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(vm,null);
            Dispatcher.UIThread.RunJobs();window.UpdateLayout();PresentationFrame(window,1000);double expanded=window.FindControl<Border>("DockSurface")!.Bounds.Width;
            for(int i=0;i<8;i++)
            {
                FlightCall(window,"CaptureDockMorph");vm.MinimizedWindows.RemoveAt(vm.MinimizedWindows.Count-1);typeof(MainWindowViewModel).GetMethod("NotifyRightSection",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(vm,null);FlightCall(window,"FitDockToAvailableSize",new Size(1920,1080));window.UpdateLayout();FlightCall(window,"StartDockMorph");PresentationFrame(window,1000+i*20);
            }
            PresentationFrame(window,2000);
            var target=(Size)typeof(MainWindow).GetField("_dockMorphTargetSize",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!;
            Assert.True(window.FindControl<Border>("DockSurface")!.Bounds.Width<expanded,$"visible surface did not shrink from {expanded}");
            Assert.Equal(target.Width,window.Width,3);
            var surface=window.FindControl<Border>("DockSurface")!;var last=window.GetVisualDescendants().OfType<Button>().Where(b=>b.IsEffectivelyVisible).Max(b=>new Rect(b.Bounds.Size).TransformToAABB(b.TransformToVisual(window)!.Value).Right);
            Assert.InRange(surface.Bounds.Right-last,0,24);
        }
        finally{window.Close();vm.Shutdown();}
    }
}
