using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.ViewModels;
using CedroModernDock.Views;
using System.Reflection;
namespace CedroModernDock.Tests;
public partial class DockSectionsTests
{
    [AvaloniaFact]public void WindowTargetIncludesTheCurrentDockLayoutTransform()
    {
        var repo=new Memory();repo.Model.AutoHide=new(){Enabled=false};repo.Model.AuroraOptions=new(){MagnificationEnabled=false};
        var services=Services(new(repo));var vm=new MainWindowViewModel(services);var window=new MorphWindow{DataContext=vm};window.SetAppServices(services);window.Show();
        object? Call(string name,params object[] args)=>typeof(MainWindow).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,args);
        try
        {
            vm.UpdateDockUI();vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)991,"Target",@"D:\Apps\target.exe",IsMinimized:true)});vm.Shutdown();
            Dispatcher.UIThread.RunJobs();window.UpdateLayout();window.Now=1000;Call("FinishDockMorph");Call("RebuildWaveGeometry");
            var image=window.GetVisualDescendants().OfType<Border>().First(b=>b.Name=="WindowThumbnail");var button=image.FindAncestorOfType<Button>()!;
            var before=(WindowZoomRect)Call("WindowGenieTargetBounds",image)!;
            var icons=(Array)typeof(MainWindow).GetField("_waveIcons",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(window)!;
            var icon=icons.Cast<object>().Single(i=>ReferenceEquals(i.GetType().GetField("Control")!.GetValue(i),button));
            var transform=(MatrixTransform)icon.GetType().GetField("LayoutShift")!.GetValue(icon)!;
            transform.Matrix=Matrix.CreateTranslation(23,0);
            var after=(WindowZoomRect)Call("WindowGenieTargetBounds",image)!;
            Assert.InRange(Math.Abs(after.X-before.X-23*window.RenderScaling),0,1);
            Assert.Equal(before.Width,after.Width);
            var anchor=Call("CaptureRestoreTarget",button);Assert.NotNull(anchor);
            var whole=(WindowZoomRect)Call("RestoreTargetAt",anchor!,1d)!;
            var half=(WindowZoomRect)Call("RestoreTargetAt",anchor!,.5d)!;
            Assert.InRange(Math.Abs(half.Width-whole.Width*.5),0,1);Assert.Equal(whole.Height,half.Height);
        }
        finally{window.Close();vm.Shutdown();}
    }
    [Theory][InlineData(DockEdge.Bottom)][InlineData(DockEdge.Top)][InlineData(DockEdge.Left)][InlineData(DockEdge.Right)]
    public void ThumbnailRevealsByClippingInsteadOfScalingItsSource(DockEdge edge)
    {
        Rect Clip(Rect full,double reveal,DockEdge edge)=>(Rect)typeof(MainWindow).GetMethod("ClipMinimizedThumbnail",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,new object[]{full,reveal,edge})!;
        var full=new Rect(-200,40,120,80);
        var zero=Clip(full,0,edge);Assert.Equal(0,zero.Width*zero.Height);
        Assert.Equal(full,Clip(full,1,edge));
        var half=Clip(full,.5,edge);Assert.Equal(full.Width*full.Height/2,half.Width*half.Height,6);
        Assert.True(half.Left>=full.Left&&half.Right<=full.Right&&half.Top>=full.Top&&half.Bottom<=full.Bottom);
    }
}