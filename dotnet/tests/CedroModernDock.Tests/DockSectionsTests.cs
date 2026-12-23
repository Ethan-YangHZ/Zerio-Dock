using Avalonia.Headless.XUnit;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
using CedroModernDock.Views;
namespace CedroModernDock.Tests;
public partial class DockSectionsTests
{
    [AvaloniaTheory][InlineData(false)][InlineData(true)]
    public void EveryReflowFramePreservesExistingIconOrderAndStartsAtItsRenderedSize(bool crowded)
    {
        var repo=new Memory();repo.Model.AutoHide=new(){Enabled=false,DisplayMode=DockDisplayMode.AlwaysVisible};repo.Model.AuroraOptions=new(){MagnificationEnabled=false};
        var services=Services(new(repo));var vm=new MainWindowViewModel(services);var window=new MorphWindow{DataContext=vm};window.SetAppServices(services);window.Show();vm.UpdateDockUI();
        vm.ApplyRunningWindows(Enumerable.Range(0,3).Select(i=>new RunningWindowInfo((IntPtr)(901+i),"App"+i,$@"D:\Apps\frame{i}.exe")).ToArray());vm.Shutdown();
        void Call(string method,params object[] args)=>typeof(MainWindow).GetMethod(method,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.Invoke(window,args);
        void Frame(){var generation=(int)typeof(MainWindow).GetField("_dockMorphGeneration",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;Call("RenderDockMorph",generation);}
        Rect Bounds(Control c)=>new Rect(c.Bounds.Size).TransformToAABB(c.TransformToVisual(window)!.Value);
        try
        {
            Dispatcher.UIThread.RunJobs();window.UpdateLayout();window.Now=1000;Frame();
            var controls=window.GetVisualDescendants().OfType<Button>().Where(b=>b.DataContext is DockItemViewModel or RunningAppViewModel||b.Name=="LaunchpadButton").OrderBy(b=>Bounds(b).Left).ToArray();
            var widths=controls.Select(c=>Bounds(c).Width).ToArray();
            Call("CaptureDockMorph");
            Assert.NotNull(typeof(MainWindow).GetField("_dockMorphSnapshot",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(window));
            vm.MinimizedWindows.Add(new((IntPtr)950,@"D:\Apps\new.exe","New"));Call("FitDockToAvailableSize",new Size(crowded?220:1920,1080));window.UpdateLayout();Call("StartDockMorph");
            for(int i=0;i<controls.Length;i++)Assert.True(Math.Abs(widths[i]-Bounds(controls[i]).Width)<.11,$"start width {i}: {widths[i]} -> {Bounds(controls[i]).Width}");
            for(int frame=0;frame<=15;frame++)
            {
                window.Now=1000+frame*16;Frame();
                for(int i=1;i<controls.Length;i++)Assert.True(Bounds(controls[i-1]).Right<=Bounds(controls[i]).Left+1,$"overlap at frame {frame}: {Bounds(controls[i-1])} / {Bounds(controls[i])}");
            }
        }
        finally{window.Close();vm.Shutdown();}
    }
    [AvaloniaFact] public void ForegroundAndZOrderChangesDoNotSwapExistingMiddleOrMinimizedSlots()
    {
        var repo=new Memory();var vm=new MainWindowViewModel(Services(new(repo)));
        var rows=Enumerable.Range(0,3).Select(i=>new RunningWindowInfo((IntPtr)(801+i),"App"+i,$@"D:\Apps\stable{i}.exe")).ToArray();
        try
        {
            vm.ApplyRunningWindows(rows);var middle=vm.RunningApps.ToArray();
            vm.ApplyRunningWindows(rows.Reverse().Select(w=>w with{IsForeground=w.Handle==rows[2].Handle}).ToArray());
            Assert.Equal(middle,vm.RunningApps);Assert.Equal(rows[2].ExecutablePath,repo.Model.RecentApplications[0].ExecutablePath);
            vm.ApplyRunningWindows(rows.Select(w=>w with{IsMinimized=true}).ToArray());var minimized=vm.MinimizedWindows.ToArray();
            vm.ApplyRunningWindows(rows.Reverse().Select(w=>w with{IsMinimized=true}).ToArray());Assert.Equal(minimized,vm.MinimizedWindows);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact] public void FlyingWindowKeepsItsSlotUntilTheExitCompletes()
    {
        var vm=new MainWindowViewModel(Services(new(new Memory())));var source=new RunningWindowInfo((IntPtr)701,"Document",@"D:\Apps\document.exe",IsMinimized:true);
        try
        {
            vm.ApplyRunningWindows(new[]{source});var card=Assert.Single(vm.MinimizedWindows);
            vm.HoldMinimizedWindow(source.Handle,true);vm.ApplyRunningWindows(new[]{source with{IsMinimized=false}});
            Assert.Same(card,Assert.Single(vm.MinimizedWindows));
            vm.HoldMinimizedWindow(source.Handle,false);vm.ApplyRunningWindows(new[]{source with{IsMinimized=false}});Assert.Empty(vm.MinimizedWindows);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact] public void DockMorphInterpolatesTheBarAndSettlesWithoutChangingItsHeight()
    {
        var repo=new Memory();repo.Model.AutoHide=new(){Enabled=false,DisplayMode=DockDisplayMode.AlwaysVisible};var services=Services(new(repo));var vm=new MainWindowViewModel(services);
        var window=new MorphWindow{DataContext=vm};window.SetAppServices(services);window.Show();vm.UpdateDockUI();vm.Shutdown();
        void Call(string method,params object[] args)=>typeof(MainWindow).GetMethod(method,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.Invoke(window,args);
        void Frame(){var generation=(int)typeof(MainWindow).GetField("_dockMorphGeneration",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;Call("RenderDockMorph",generation);}
        try
        {
            Dispatcher.UIThread.RunJobs();window.UpdateLayout();window.Now=1000;Frame();
            var surface=window.FindControl<Border>("DockSurface")!;double height=surface.Bounds.Height,oldWidth=surface.Bounds.Width;
            Call("CaptureDockMorph");vm.MinimizedWindows.Add(new((IntPtr)702,@"D:\Apps\test.exe","Test"));
            Call("FitDockToAvailableSize",new Size(1920,1080));window.UpdateLayout();Call("StartDockMorph");
            double target=window.FindControl<Border>("DockBar")!.Bounds.Width;
            window.Now=1120;Frame();Assert.InRange(surface.Bounds.Width,Math.Min(oldWidth,target),Math.Max(oldWidth,target)+1);Assert.Equal(height,surface.Bounds.Height,3);
            window.Now=1400;Frame();Assert.Equal(target,surface.Bounds.Width,2);Assert.Equal(height,surface.Bounds.Height,3);
        }
        finally{window.Close();vm.Shutdown();}
    }
    private sealed class MorphWindow:MainWindow
    {
        public double Now;
        protected override double DockMorphNow=>Now;
        protected override bool DockLayoutAnimationsEnabled=>true;
    }
    [AvaloniaFact] public void ThumbnailReturnsAfterHideWithoutLayoutOrClickAndRecoversNativeFailure()
    {
        var repo=new Memory();repo.Model.AutoHide=new(){Enabled=false,DisplayMode=DockDisplayMode.AlwaysVisible};
        var dock=new DockService(repo);var services=Services(dock);var vm=new MainWindowViewModel(services);
        var window=new ThumbnailWindow{DataContext=vm};window.SetAppServices(services);window.Show();
        void Call(string name)=>typeof(MainWindow).GetMethod(name,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.Invoke(window,null);
        try
        {
            vm.UpdateDockUI();vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)601,"Document",@"D:\Apps\document.exe",IsMinimized:true)});
            vm.Shutdown(); // Keep the real-window polling fake from replacing this snapshot.
            Dispatcher.UIThread.RunJobs();window.UpdateLayout();Call("UpdateMinimizedThumbnails");Assert.True(window.PictureVisible,$"visible={window.IsVisible}, state={window.VisibilityState}, min={vm.MinimizedWindows.Count}, queries={window.Queries}, draws={window.Draws}, areas={string.Join(';',window.GetVisualDescendants().OfType<Border>().Where(b=>b.Name=="WindowThumbnail").Select(b=>b.Bounds))}");
            var controller=(AutoHideController)typeof(MainWindow).GetField("_autoController",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
            var refresh=(DispatcherTimer)typeof(MainWindow).GetField("_thumbnailRefresh",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
            Assert.False(refresh.IsEnabled);
            controller.Configure(new(DockDisplayMode.AutoHide,0,0,0,0,false),0);
            controller.Hide(0);Call("ApplyAutoHidePosition");Call("UpdateMinimizedThumbnails");Assert.False(window.PictureVisible);
            Assert.False(refresh.IsEnabled);
            controller.Reveal(1);Call("ApplyAutoHidePosition");Assert.True(window.PictureVisible);
            Assert.False(refresh.IsEnabled);
            var beforeSizeFailure=window.Released;window.FailSize=true;Call("UpdateMinimizedThumbnails");Assert.Equal(beforeSizeFailure,window.Released);Assert.True(window.PictureVisible);
            window.FailSize=false;Call("UpdateMinimizedThumbnails");Assert.True(window.PictureVisible);
            var released=window.Released;window.FailDraw=true;Call("UpdateMinimizedThumbnails");Assert.True(window.Released>released);
            Assert.True(refresh.IsEnabled);
            var recovering=typeof(MainWindow).GetField("_thumbnailRecovering",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!;
            recovering.SetValue(window,true);
            try{for(int i=0;i<4;i++)Call("UpdateMinimizedThumbnails");Assert.False(refresh.IsEnabled);}
            finally{recovering.SetValue(window,false);}
            window.FailDraw=false;Call("UpdateMinimizedThumbnails");Assert.True(window.PictureVisible);
            window.Close();Assert.False(refresh.IsEnabled);
        }
        finally{window.Close();vm.Shutdown();}
    }
    private sealed class ThumbnailWindow:MainWindow
    {
        public bool PictureVisible,FailSize,FailDraw;public int Released,Queries,Draws;private int _next;
        protected override IntPtr ThumbnailDestination=>(IntPtr)1;
        protected override bool RegisterThumbnail(IntPtr destination,IntPtr source,out IntPtr thumbnail){thumbnail=(IntPtr)(++_next);return true;}
        protected override bool QueryThumbnailSize(IntPtr thumbnail,out CedroModernDock.Infrastructure.Windows.Native.DwmThumbnailInterop.DwmSize size){Queries++;size=new(){Cx=1200,Cy=800};return !FailSize;}
        protected override bool DrawThumbnail(IntPtr thumbnail,CedroModernDock.Infrastructure.Windows.Native.DwmThumbnailInterop.RECT dest,CedroModernDock.Infrastructure.Windows.Native.DwmThumbnailInterop.RECT source,bool visible){Draws++;PictureVisible=visible&&!FailDraw;return !FailDraw;}
        protected override void ReleaseThumbnail(IntPtr thumbnail){Released++;PictureVisible=false;}
    }
    [AvaloniaFact] public void DistinctShellAppsSharingExecutableKeepSeparateRecentEntries()
    {
        var repo=new Memory();var vm=new MainWindowViewModel(Services(new(repo)));vm.UpdateDockUI();
        const string exe=@"D:\Apps\browser.exe",first="shell-app-id:First.WebApp",second="shell-app-id:Second.WebApp";
        try
        {
            var windows=new[]{new RunningWindowInfo((IntPtr)504,"First",exe,first),new RunningWindowInfo((IntPtr)505,"Second",exe,second)};
            vm.ApplyRunningWindows(windows);vm.ApplyRunningWindows(windows);
            Assert.Equal(2,vm.RunningApps.Count);Assert.Equal(2,repo.Model.RecentApplications.Count);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact] public void RecentExecutableIdentityUpgradesToWindowAppIdWithoutDuplicate()
    {
        var repo=new Memory();var vm=new MainWindowViewModel(Services(new(repo)));vm.UpdateDockUI();
        const string exe=@"D:\Apps\assistant.exe";const string id="shell-app-id:Example.Assistant!App";
        try
        {
            vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)501,"Assistant",exe)});
            vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)501,"Assistant",exe,id)});
            Assert.Equal(id,Assert.Single(vm.RunningApps).WindowIdentity);
            Assert.Equal(id,Assert.Single(repo.Model.RecentApplications).Identity);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>());
            Assert.Empty(vm.RunningApps);
            Assert.Equal(id,Assert.Single(repo.Model.RecentApplications).Identity);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact] public void RecentLauncherAliasMergesWithRuntimeButDifferentInstallationsStaySeparate()
    {
        var repo=new Memory();const string launcher=@"D:\Apps\assistant.exe",runtime=@"D:\Apps\app\assistant.exe",other=@"E:\Other\assistant.exe";
        repo.Model.RecentApplications.Add(new(launcher,launcher,"Assistant"));
        var vm=new MainWindowViewModel(Services(new(repo)));vm.UpdateDockUI();
        try
        {
            vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)502,"Assistant",runtime),new RunningWindowInfo((IntPtr)503,"Other",other)},
                new Dictionary<string,string?>{{launcher,runtime},{runtime,runtime},{other,other}});
            Assert.Equal(2,vm.RunningApps.Count);Assert.Single(vm.RunningApps.Where(a=>a.WindowIdentity==runtime));
            Assert.Equal(2,repo.Model.RecentApplications.Count);
        }
        finally{vm.Shutdown();}
    }
    [Theory][InlineData(28,24)][InlineData(0,0)][InlineData(12,8)][InlineData(60,60)]
    public void PreviewTilesCoverThePictureExceptTheForegroundBadge(double x,double y)
    {
        var picture=new Rect(0,0,48,36);var badge=new Rect(x,y,20,20);
        var tiles=(Rect[])typeof(MainWindow).GetMethod("MinimizedThumbnailTiles",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!.Invoke(null,new object[]{picture,badge})!;
        foreach(var tile in tiles){Assert.True(picture.Contains(tile));var overlap=tile.Intersect(badge);Assert.True(overlap.Width<=0||overlap.Height<=0);}
        var covered=picture.Intersect(badge);double excluded=Math.Max(0,covered.Width)*Math.Max(0,covered.Height);
        Assert.Equal(picture.Width*picture.Height-excluded,tiles.Sum(t=>t.Width*t.Height),4);
    }
    [AvaloniaFact]public void MiddleIncludesEveryUnpinnedVisibleAppInAdditionToThreeRecentEntries()
    {
        var repo=new Memory();var vm=new MainWindowViewModel(Services(new(repo)));vm.UpdateDockUI();
        try
        {
            var visible=Enumerable.Range(0,4).Select(i=>new RunningWindowInfo((IntPtr)(300+i),"App"+i,$@"D:\Apps\active{i}.exe")).ToArray();
            vm.ApplyRunningWindows(visible.Concat(new[]{visible[0] with{Handle=(IntPtr)400},new RunningWindowInfo((IntPtr)401,"Pinned",@"D:\Apps\pinned.exe")}).ToArray());
            Assert.Equal(4,vm.RunningApps.Count);Assert.Equal(4,repo.Model.RecentApplications.Count);
            Assert.All(visible,w=>Assert.Single(vm.RunningApps.Where(app=>app.ExecutablePath==w.ExecutablePath)));
            Assert.DoesNotContain(vm.RunningApps,app=>app.ExecutablePath==@"D:\Apps\pinned.exe");
            vm.ApplyRunningWindows(visible.Concat(new[]{visible[0] with{Handle=(IntPtr)400,IsMinimized=true}}).ToArray());
            Assert.Equal(4,vm.RunningApps.Count);Assert.Single(vm.MinimizedWindows);
            var outsideRecent=visible[0];
            var minimized=visible.Select(w=>w with{IsMinimized=true}).ToArray();vm.ApplyRunningWindows(minimized);
            Assert.Equal(4,vm.RunningApps.Count);Assert.Equal(4,vm.MinimizedWindows.Count);
            vm.ApplyRunningWindows(minimized.Select(w=>w.Handle==outsideRecent.Handle?w with{IsMinimized=false}:w).ToArray());
            Assert.Equal(4,vm.RunningApps.Count);Assert.Equal(3,vm.MinimizedWindows.Count);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>());
            Assert.Empty(vm.RunningApps);
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact] public void ThreeSectionsSeparateFoldersAndMinimizedWindowsAndHoverNeverLoadsPreviews()
    {
        var repo=new Memory();repo.Model.Items.Add(new DockFolderItemModel("Folder",@"D:\Folder"));
        var dock=new DockService(repo);var gateway=new Windows();var services=new AppServices(dock,new(dock),new(dock,new Screen()),new(new Launcher(),new Launcher(),new Launcher()),new(gateway),new Icons(),new(dock));
        var vm=new MainWindowViewModel(services);var window=new MainWindow{DataContext=vm};window.SetAppServices(services);window.Show();
        try
        {
            vm.UpdateDockUI();vm.ApplyRunningWindows(new[]{new RunningWindowInfo((IntPtr)123,"Specific document",@"D:\Apps\app.exe",IsMinimized:true)});
            vm.Shutdown();Dispatcher.UIThread.RunJobs();window.UpdateLayout();
            Assert.True(window.FindControl<ItemsControl>("PinnedItems")!.ItemCount==1,$"apps={vm.AppItems.Count}, folders={vm.FolderItems.Count}, items={vm.Items.Count}");
            Assert.Single(window.FindControl<ItemsControl>("FolderItems")!.Items);
            Assert.Single(window.FindControl<ItemsControl>("MinimizedItems")!.Items);
            var minimized=window.GetVisualDescendants().OfType<Button>().Single(b=>b.DataContext is MinimizedWindowViewModel);
            Assert.Equal("Specific document",ToolTip.GetTip(minimized));
            var badge=minimized.GetVisualDescendants().OfType<Border>().SingleOrDefault(b=>b.Name=="WindowBadge");Assert.NotNull(badge);
            Assert.True(((MinimizedWindowViewModel)minimized.DataContext!).BadgeSize>=vm.DisplayIconSize*.5);
            Assert.NotNull(badge.Background);Assert.True(badge.BorderThickness.Left>=1);
            var area=minimized.GetVisualDescendants().OfType<Border>().Single(b=>b.Name=="WindowThumbnail");
            Assert.Equal(default,area.BorderThickness);Assert.Equal(0,((Avalonia.Media.ISolidColorBrush)area.Background!).Color.A);Assert.Null(area.Child);
            var nativeRect=(Rect)typeof(MainWindow).GetMethod("MinimizedThumbnailArea",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!.Invoke(null,new object[]{new Rect(area.Bounds.Size).TransformToAABB(area.TransformToVisual(window)!.Value)})!;
            Assert.True(nativeRect.Height>0);Assert.True(nativeRect.Bottom>badge.TranslatePoint(default,window)!.Value.Y);
            minimized.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));Dispatcher.UIThread.RunJobs();
            Assert.Equal((IntPtr)123,Assert.Single(gateway.Activated));
            var windowsBeforeHover = window.OwnedWindows.ToArray();
            foreach(var button in window.GetVisualDescendants().OfType<Button>())
                window.MouseMove(button.TranslatePoint(button.Bounds.Center,window)??default);
            Dispatcher.UIThread.RunJobs();Assert.Equal(0,gateway.PreviewQueries);
            Assert.Equal(windowsBeforeHover, window.OwnedWindows.ToArray());
            vm.MoveSectionItem(vm.FolderItems[0],0);Assert.Equal(2,vm.Items.Count);
        }
        finally{window.Close();vm.Shutdown();}
    }
    [AvaloniaFact] public void ForegroundChangeUpdatesRecentOrderAndPinningRemovesDuplicate()
    {
        var repo=new Memory();var dock=new DockService(repo);var vm=new MainWindowViewModel(Services(dock));vm.UpdateDockUI();
        try
        {
            var rows=Enumerable.Range(0,4).Select(i=>new RunningWindowInfo((IntPtr)(100+i),"App"+i,$@"D:\Apps\app{i}.exe")).ToArray();
            vm.ApplyRunningWindows(rows);vm.ApplyRunningWindows(rows.Select(w=>w.Handle==(IntPtr)103?w with{IsForeground=true}:w).ToArray());
            Assert.Equal(@"D:\Apps\app3.exe",repo.Model.RecentApplications[0].ExecutablePath);
            Assert.Equal(rows.Select(w=>w.ExecutablePath),vm.RunningApps.Select(app=>app.ExecutablePath));
            dock.AddItem(new DockProgramItemModel("Now pinned",@"D:\Apps\app3.exe"));vm.UpdateDockUI();vm.ApplyRunningWindows(rows);
            Assert.DoesNotContain(vm.RunningApps,r=>r.ExecutablePath==@"D:\Apps\app3.exe");Assert.DoesNotContain(repo.Model.RecentApplications,r=>r.ExecutablePath==@"D:\Apps\app3.exe");
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact] public void HistorySurvivesExitAndReloadWithoutPopulatingTheMiddle()
    {
        var repo=new Memory();var dock=new DockService(repo);var services=Services(dock);var vm=new MainWindowViewModel(services);
        try
        {
            vm.ApplyRunningWindows(Enumerable.Range(0,4).Select(i=>new RunningWindowInfo((IntPtr)(100+i),"Window"+i,$@"D:\Apps\app{i}.exe")).ToArray());
            Assert.Equal(4,vm.RunningApps.Count);
            vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>());
            Assert.Empty(vm.RunningApps);
            Assert.Equal(4,repo.Model.RecentApplications.Count);
            var reopened=new MainWindowViewModel(Services(new(repo)));
            try{Assert.Empty(reopened.RunningApps);Assert.False(reopened.HasRunningApps);}finally{reopened.Shutdown();}
        }
        finally{vm.Shutdown();}
    }
    [AvaloniaFact] public void MinimizingMultipleWindowsKeepsDistinctRightSideEntries()
    {
        var dock=new DockService(new Memory());var vm=new MainWindowViewModel(Services(dock));
        try
        {
            var minimizedProperty=typeof(RunningWindowInfo).GetProperty("IsMinimized");Assert.NotNull(minimizedProperty);
            RunningWindowInfo Window(int handle,string title){var w=new RunningWindowInfo((IntPtr)handle,title,@"D:\Apps\same.exe");minimizedProperty.SetValue(w,true);return w;}
            var windows=new[]{Window(201,"Document A"),Window(202,"Document B")};vm.ApplyRunningWindows(windows);
            var collection=typeof(MainWindowViewModel).GetProperty("MinimizedWindows");Assert.NotNull(collection);
            var rows=((System.Collections.IEnumerable)collection.GetValue(vm)!).Cast<RunningAppViewModel>().ToArray();
            Assert.Equal(new[]{"Document A","Document B"},rows.Select(r=>r.Label));
            Assert.Single(vm.RunningApps);vm.ApplyRunningWindows(Array.Empty<RunningWindowInfo>());
            Assert.Empty(((System.Collections.IEnumerable)collection.GetValue(vm)!).Cast<object>());
        }
        finally{vm.Shutdown();}
    }

    [AvaloniaFact]
    public void AuroraKeepsPinnedOrderAndPlacesTrashAfterTheWindowCards()
    {
        var repo = new Memory();
        repo.Model.Items.Add(new DockWindowsModuleItemModel("Trash", "trash"));
        repo.Model.Items.Add(new DockProgramItemModel("Second", @"D:\Apps\second.exe"));
        repo.Model.Items.Add(new DockFolderItemModel("Folder", @"D:\Folder"));
        var services = Services(new(repo));
        var vm = new MainWindowViewModel(services);
        var window = new MainWindow { DataContext = vm };
        window.SetAppServices(services);
        window.Show();
        try
        {
            vm.UpdateDockUI();
            vm.ApplyRunningWindows([new((IntPtr)712, "Document", @"D:\Apps\active.exe", IsMinimized: true)]);
            vm.Shutdown();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.Equal(new[] { "Pinned", "Second" }, vm.AppItems.Select(item => item.Label));
            Assert.Single(vm.FolderItems);
            Assert.Single(vm.TerminalItems);
            Assert.True(window.FindControl<ItemsControl>("TerminalItems")!.Bounds.Left
                > window.FindControl<ItemsControl>("MinimizedItems")!.Bounds.Left);
            Assert.Contains(window.FindControl<ItemsControl>("TerminalItems")!.GetVisualDescendants(), visual => visual is Button);
        }
        finally { window.Close(); vm.Shutdown(); }
    }

    [AvaloniaFact]
    public void AuroraRemovesTheTileAfterExitEvenWhenApplicationIsInHistory()
    {
        var repo = new Memory();
        var vm = new MainWindowViewModel(Services(new(repo)));
        string path = Environment.ProcessPath!;
        var running = new RunningWindowInfo((IntPtr)721, "Recent", path);
        try
        {
            vm.UpdateDockUI();
            vm.ApplyRunningWindows([running]);
            Assert.True(Assert.Single(vm.RunningApps).IsRunning);
            vm.ApplyRunningWindows([]);
            Assert.Empty(vm.RunningApps);
            Assert.False(vm.HasRunningApps);
            Assert.Single(repo.Model.RecentApplications);
            vm.ApplyRunningWindows([running]);
            Assert.True(Assert.Single(vm.RunningApps).IsRunning);
        }
        finally { vm.Shutdown(); }
    }

    [AvaloniaFact]
    public async Task AuroraHoverShowsTheWindowTitleAndClearsItWhenThePointerLeaves()
    {
        var repo = new Memory();
        repo.Model.AutoHide = new() { Enabled = false, DisplayMode = DockDisplayMode.AlwaysVisible };
        var services = Services(new(repo));
        var vm = new MainWindowViewModel(services);
        var window = new MainWindow { DataContext = vm };
        window.SetAppServices(services);
        window.Show();
        try
        {
            vm.UpdateDockUI();
            vm.ApplyRunningWindows([new((IntPtr)722, "Specific window title", @"D:\Apps\active.exe", IsMinimized: true)]);
            vm.Shutdown();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var tile = window.GetVisualDescendants().OfType<Button>().Single(button => button.DataContext is MinimizedWindowViewModel);
            Assert.False(ToolTip.GetServiceEnabled(tile));
            window.MouseMove(tile.TranslatePoint(new Point(tile.Bounds.Width / 2, tile.Bounds.Height / 2), window)!.Value);
            await Task.Delay(250);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Specific window title", window.FindControl<TextBlock>("AuroraCaptionText")!.Text);
            Assert.True(window.FindControl<Border>("AuroraCaption")!.IsVisible);
            window.MouseMove(new Point(1, 1));
            Dispatcher.UIThread.RunJobs();
            Assert.False(window.FindControl<Border>("AuroraCaption")!.IsVisible);
        }
        finally { window.Close(); vm.Shutdown(); }
    }
    private static AppServices Services(DockService dock,Windows? windows=null)=>new(dock,new(dock),new(dock,new Screen()),new(new Launcher(),new Launcher(),new Launcher()),new(windows??new Windows()),new Icons(),new(dock));
    private class Memory:IDockRepository{public DockModel Model=new(){Items=new(){new DockProgramItemModel("Pinned",@"D:\Apps\pinned.exe")}};public DockModel Load()=>Model;public void Save(DockModel model){} }
    private class Screen:IScreenBoundsProvider{public ScreenBounds GetPrimaryScreenBounds()=>new(0,0,1920,1080);}
    private class Icons:IIconGateway{public string? ResolveProgramIcon(string p)=>null;public string? ResolveFolderIcon(string p)=>null;public void CacheProgramIcon(string p){}public void CacheFolderIcon(string p){} }
    private class Windows:IWindowQueryGateway{public int PreviewQueries;public List<IntPtr> Activated=new();public List<RunningWindowInfo> Snapshot=new();public List<WindowInfo> FindOpenWindows(string? p){PreviewQueries++;return new();}public List<RunningWindowInfo> FindTaskbarWindows()=>Snapshot;public void Activate(WindowInfo w){Activated.Add(w.Handle);}public void Close(WindowInfo w){} }
    private class Launcher:IProgramLauncher,IFolderLauncher,IWindowsModuleLauncher{public bool Launch(string p,string l)=>true;void IFolderLauncher.Launch(string p,string l){}void IWindowsModuleLauncher.Launch(string p,string l){} }
}
