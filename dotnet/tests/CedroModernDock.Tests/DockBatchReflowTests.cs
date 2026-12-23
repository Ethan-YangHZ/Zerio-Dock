using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
namespace CedroModernDock.Tests;
public partial class DockSectionsTests
{
    [AvaloniaFact]
    public void ASizeChangeCommitsOneLayoutInsteadOfQueuingItsOwnResizeAgain()
    {
        var repo=new Memory();repo.Model.AutoHide=new(){Enabled=false};var services=Services(new(repo));var vm=new MainWindowViewModel(services);var window=new CedroModernDock.Views.MainWindow{DataContext=vm};window.SetAppServices(services);window.Show();vm.UpdateDockUI();vm.Shutdown();
        try
        {
            Dispatcher.UIThread.RunJobs();window.UpdateLayout();var field=typeof(CedroModernDock.Views.MainWindow).GetField("_layoutCommitSerial",BindingFlags.Instance|BindingFlags.NonPublic)!;
            int before=(int)field.GetValue(window)!;
            vm.IconsSize=64;Dispatcher.UIThread.RunJobs();window.UpdateLayout();Dispatcher.UIThread.RunJobs();
            Assert.Equal(before+1,(int)field.GetValue(window)!);
        }
        finally{window.Close();vm.Shutdown();}
    }
    [AvaloniaTheory][InlineData(false)][InlineData(true)]
    public void BatchWindowCardsNeverStackAtTheOldSurfaceEdge(bool vertical)
    {
        var repo=new Memory();repo.Model.VerticalDock=vertical;repo.Model.AutoHide=new(){Enabled=false,DisplayMode=DockDisplayMode.AlwaysVisible};repo.Model.AuroraOptions=new(){MagnificationEnabled=false};
        var services=Services(new(repo));var vm=new MainWindowViewModel(services);var window=new MorphWindow{DataContext=vm};window.SetAppServices(services);window.Show();vm.UpdateDockUI();vm.Shutdown();
        try
        {
            Dispatcher.UIThread.RunJobs();window.UpdateLayout();PresentationFrame(window,1000);
            for(int batch=0;batch<4;batch++)
            {
                FlightCall(window,"CaptureDockMorph");
                if(batch==0)for(int i=0;i<6;i++)vm.MinimizedWindows.Add(new((IntPtr)(9000+i),@"D:\Apps\batch.exe","Doc"+i));
                else if(batch==1) {vm.MinimizedWindows.RemoveAt(1);vm.MinimizedWindows.RemoveAt(2);}
                else if(batch==2)for(int i=0;i<3;i++)vm.MinimizedWindows.Add(new((IntPtr)(9100+i),@"D:\Apps\batch.exe","New"+i));
                else vm.MinimizedWindows.Clear();
                typeof(MainWindowViewModel).GetMethod("NotifyRightSection",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(vm,null);
                FlightCall(window,"FitDockToAvailableSize",new Size(1920,1080));window.UpdateLayout();FlightCall(window,"StartDockMorph");
                // Interrupt successive transitions before they settle, as quick
                // minimize/restore events do; finish only the final transition.
                int frames=batch<3?4:16;
                for(int i=0;i<=frames;i++)
                {
                PresentationFrame(window,1000+batch*64+i*16);
                var rects=window.GetVisualDescendants().OfType<Button>().Where(b=>b.IsEffectivelyVisible)
                    .Select(b=>new Rect(b.Bounds.Size).TransformToAABB(b.TransformToVisual(window)!.Value)).OrderBy(r=>vertical?r.Top:r.Left).ToArray();
                for(int j=1;j<rects.Length;j++)Assert.True(vertical?rects[j-1].Bottom<=rects[j].Top+.5:rects[j-1].Right<=rects[j].Left+.5,$"batch {batch}, frame {i}: {rects[j-1]} overlaps {rects[j]}");
                }
            }
        }
        finally{window.Close();vm.Shutdown();}
    }
}
