using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Native;
using CedroModernDock.ViewModels;
using CedroModernDock.Views;
namespace CedroModernDock.Tests;
public partial class DockSectionsTests
{
    [AvaloniaFact]
    public void ThumbnailBadgeStaysInTheWindowCardAcrossHideAndReveal()
    {
        using var icon = new Avalonia.Media.Imaging.WriteableBitmap(new PixelSize(4,4),new Vector(96,96),
            Avalonia.Platform.PixelFormat.Bgra8888,Avalonia.Platform.AlphaFormat.Premul);
        var repo = new Memory();
        repo.Model.AutoHide = new() { Enabled = false, DisplayMode = DockDisplayMode.AlwaysVisible };
        var services = Services(new(repo));
        var vm = new MainWindowViewModel(services);
        var window = new ThumbnailWindow { DataContext = vm };
        window.SetAppServices(services);
        window.Show();
        try
        {
            vm.UpdateDockUI();
            vm.ApplyRunningWindows([new RunningWindowInfo((IntPtr)719,"Document",@"D:\Apps\doc.exe",IsMinimized:true)]);
            vm.Shutdown();
            Assert.Single(vm.MinimizedWindows).Icon = icon;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            FlightCall(window,"UpdateMinimizedThumbnails");
            var badge = window.GetVisualDescendants().OfType<Border>().Single(b=>b.Name=="WindowBadge");
            Assert.Same(window,badge.GetVisualRoot());
            Assert.Same(icon,Assert.IsType<Avalonia.Controls.Image>(badge.Child).Source);
            Assert.Equal(1,badge.Opacity);
            var controller=(AutoHideController)typeof(MainWindow).GetField("_autoController",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!;
            controller.Configure(new(DockDisplayMode.AutoHide,0,0,0,0,false),0);
            for(int cycle=0;cycle<5;cycle++)
            {
                controller.Hide(2*cycle);FlightCall(window,"ApplyAutoHidePosition");
                Assert.False(window.PictureVisible); Assert.Equal(0,badge.Opacity);
                controller.Reveal(2*cycle+1);FlightCall(window,"ApplyAutoHidePosition");
                Assert.True(window.PictureVisible); Assert.Equal(1,badge.Opacity);
            }
        }
        finally { window.Close(); vm.Shutdown(); }
    }
    [AvaloniaTheory][InlineData(false)][InlineData(true)]
    public void CompletingAFlightImmediatelySettlesTheSlotUsingTheLatestWindowState(bool minimized)
    {
        var vm=new MainWindowViewModel(Services(new(new Memory())));
        var row=new RunningWindowInfo((IntPtr)710,"Document",@"D:\Apps\document.exe",IsMinimized:true);
        try
        {
            vm.ApplyRunningWindows(new[]{row});var card=Assert.Single(vm.MinimizedWindows);
            vm.HoldMinimizedWindow(row.Handle,true);
            vm.ApplyRunningWindows(new[]{row with{IsMinimized=false}});
            vm.CompleteMinimizedWindowFlight(row.Handle,minimized);
            if(minimized)Assert.Same(card,Assert.Single(vm.MinimizedWindows));
            else Assert.Empty(vm.MinimizedWindows);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact]
    public void ReMinimizingDuringRestoreKeepsOneVisibleCard()
    {
        var vm = new MainWindowViewModel(Services(new(new Memory())));
        var row = new RunningWindowInfo((IntPtr)710, "Document", @"D:\Apps\document.exe", IsMinimized:true);
        try
        {
            vm.ApplyRunningWindows([row]);
            var card = Assert.Single(vm.MinimizedWindows);
            vm.HoldMinimizedWindow(row.Handle,true);
            vm.ApplyRunningWindows([row with { IsMinimized=false }]);
            vm.ApplyRunningWindows([row]);
            vm.CompleteMinimizedWindowFlight(row.Handle,true);
            Assert.Same(card,Assert.Single(vm.MinimizedWindows));
        }
        finally { vm.Shutdown(); }
    }
    [AvaloniaFact]
    public void TransparentFlightPaddingDoesNotKeepAutoHideOpenWhenWaveIsDisabled()
    {
        var repo=new Memory();repo.Model.AutoHide=new(){Enabled=false,DisplayMode=DockDisplayMode.AlwaysVisible};repo.Model.AuroraOptions=new(){MagnificationEnabled=false};
        var services=Services(new(repo));var vm=new MainWindowViewModel(services);var window=new FlightWindow{DataContext=vm};window.SetAppServices(services);window.Show();
        try
        {
            vm.UpdateDockUI();vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)712,"Document",@"D:\Apps\doc.exe",IsMinimized:true)});vm.Shutdown();Dispatcher.UIThread.RunJobs();window.UpdateLayout();
            window.Now=1000;
            FlightCall(window,"RenderDockMorph",typeof(MainWindow).GetField("_dockMorphGeneration",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!);
            window.UpdateLayout();
            var surface=window.FindControl<Border>("DockSurface")!;
            var rect=new Rect(surface.Bounds.Size).TransformToAABB(surface.TransformToVisual(window)!.Value);
            window.Pointer=new POINT{X=window.Position.X+(int)rect.Center.X,Y=window.Position.Y+(int)rect.Center.Y};
            Assert.True(((AutoHideInput)FlightCall(window,"ReadAutoHideInput")!).DockPointer,$"surface={rect}, position={window.Position}, dock={FlightCall(window,"WaveDockBounds",window.Position)}");
            window.Pointer=new POINT{X=window.Position.X+(int)rect.Center.X,Y=window.Position.Y+(int)rect.Top-12};
            Assert.False(((AutoHideInput)FlightCall(window,"ReadAutoHideInput")!).DockPointer);
        }
        finally{window.Close();vm.Shutdown();}
    }
    private static object? FlightCall(MainWindow window,string method,params object[] args)=>typeof(MainWindow).GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,args);
    private sealed class FlightWindow:MainWindow
    {
        public double Now;public POINT? Pointer;
        protected override double DockMorphNow=>Now;
        protected override bool DockLayoutAnimationsEnabled=>true;
        protected override POINT? ReadDockCursor()=>Pointer;
    }
}
