using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Adapters;
using CedroModernDock.ViewModels;
using CedroModernDock.Views;

namespace CedroModernDock.Tests;

public class LaunchpadInteractionTests
{

    [AvaloniaFact]
    public void CopyIsAvailableOnlyForExistingFileSystemEntries()
    {
        using var fixture=new Fixture();
        var directory=Path.Combine(Path.GetTempPath(),"cedro-copy-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var file=Path.Combine(directory,"中文 文件.txt");
        var link=Path.Combine(directory,"shortcut.lnk");
        File.WriteAllText(file,"test");
        File.WriteAllText(link,"test shortcut placeholder");
        var copied=new List<string>();
        typeof(LaunchpadWindow).GetProperty("CopyItemToClipboard",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(fixture.Window,(Action<string>)copied.Add);
        try
        {
            var entries=fixture.Repository.Model.Launchpad!.Entries;
            entries.Clear();
            entries.Add(new("File",file));
            entries.Add(new("Folder",directory));
            entries.Add(new("Shortcut",link){ApplicationPath=file});
            entries.Add(new("Web","https://example.com"));
            entries.Add(new("Missing",Path.Combine(directory,"missing.txt")));
            fixture.Window.Refresh();Settle(fixture.Window);

            ContextMenu? opened=null;
            using var subscription=MenuBase.OpenedEvent.AddClassHandler<ContextMenu>((menu,_)=>opened=menu);
            foreach(var button in fixture.Buttons())
            {
                opened=null;
                var point=Center(button,fixture.Window);
                fixture.Window.MouseDown(point,MouseButton.Right);fixture.Window.MouseUp(point,MouseButton.Right);Settle(fixture.Window);
                var menu=Assert.IsType<ContextMenu>(opened);
                AssertBrowserMenu(menu);
                try
                {
                    var entry=Assert.IsType<DockItemViewModel>(button.DataContext).Item;
                    var copy=menu.Items.OfType<MenuItem>().Where(item=>Equals(item.Header,"复制")).ToArray();
                    if(entry.Path==file||entry.Path==directory||entry.Path==link)
                    {
                        var command=Assert.Single(copy);
                        Assert.True(command.IsEnabled);
                        command.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
                        Assert.Equal(entry.Path,copied[^1]);
                    }
                    else
                        Assert.Empty(copy);
                }
                finally{menu.Close();Settle(fixture.Window);}
            }
            Assert.Equal(new[]{directory,file,link},copied);
            Assert.Equal("test",File.ReadAllText(file));
            Assert.Equal(0,fixture.Launcher.Launches);
        }
        finally{Directory.Delete(directory,true);}
    }

    [AvaloniaFact]
    public void VerticalListContainsAllEntriesAndSearchResetsScroll()
    {
        using var f=new Fixture();for(int i=0;i<60;i++)f.Repository.Model.Launchpad!.Entries.Add(new($"Scroll {i}",$@"D:\OwnedFixture\scroll{i}.txt"));
        f.Window.Refresh();Settle(f.Window);
        var scroll=f.Window.FindControl<ScrollViewer>("EntryScroll");Assert.NotNull(scroll);
        Assert.Null(f.Window.FindControl<Button>("NextPage"));Assert.Null(f.Window.FindControl<TextBlock>("PageText"));
        Assert.Equal(62,f.Buttons().Length);Assert.True(scroll.Extent.Height>scroll.Viewport.Height);
        var before=f.Repository.Model.Launchpad!.Entries.ToArray();scroll.Offset=new Vector(0,scroll.Extent.Height);Settle(f.Window);
        Assert.True(scroll.Offset.Y>0);Assert.Equal(before,f.Repository.Model.Launchpad.Entries);
        f.Window.FindControl<TextBox>("SearchBox")!.Text="Scroll 59";Settle(f.Window);
        Assert.Single(f.Buttons());Assert.Equal(0,scroll.Offset.Y);
    }
    [AvaloniaFact]
    public void LaunchpadIconsMatchBrowserSizeWithoutChangingEntryOrder()
    {
        using var fixture=new Fixture();var buttons=fixture.Buttons();
        Assert.Equal(61,fixture.Window.FindControl<Grid>("DragGhost")!.Width);
        foreach(var button in buttons)
        {
            var icon=(Control)button.GetVisualDescendants().OfType<Image>().First().Parent!;
            Assert.Equal(61,icon.Bounds.Width);Assert.Equal(61,icon.Bounds.Height);
        }
    }
    [Theory]
    [InlineData(0,48,2560,1552,1.5)]
    [InlineData(-1920,0,1920,1040,1)]
    [InlineData(1920,-200,2560,1400,2)]
    [InlineData(0,0,800,600,2)]
    public void CompactPlacementStaysCenteredWithinMonitorWorkArea(int x,int y,int width,int height,double scaling)
    {
        var (size,position)=LaunchpadWindow.CompactPlacement(new PixelRect(x,y,width,height),scaling);
        Assert.True(size.Width<=1060&&size.Height<=700);
        Assert.InRange(Math.Abs(position.X+size.Width*scaling/2-x-width/2d),0,.5);
        Assert.InRange(Math.Abs(position.Y+size.Height*scaling/2-y-height/2d),0,.5);
        Assert.True(position.X>=x&&position.Y>=y&&position.X+size.Width*scaling<=x+width&&position.Y+size.Height*scaling<=y+height);
    }
    [AvaloniaFact]
    public void LaunchpadOpensCompactAndCenteredAgainAfterBeingMoved()
    {
        using var fixture=new Fixture();var window=fixture.Window;
        window.OpenFor(window);Settle(window);
        Assert.True(window.Width<=1060);Assert.True(window.Height<=700);
        var panel=(Avalonia.Controls.Primitives.UniformGrid)window.FindControl<ItemsControl>("EntryGrid")!.ItemsPanelRoot!;
        Assert.Equal(102,panel.Bounds.Height/panel.Rows);
        var screen=window.Screens.ScreenFromWindow(window)??window.Screens.Primary;Assert.NotNull(screen);
        var area=screen.WorkingArea;
        Assert.InRange(Math.Abs(window.Position.X+window.ClientSize.Width*screen.Scaling/2-area.X-area.Width/2d),0,1);
        Assert.InRange(Math.Abs(window.Position.Y+window.ClientSize.Height*screen.Scaling/2-area.Y-area.Height/2d),0,1);
        var centered=window.Position;window.Hide();window.Position=new PixelPoint(50,70);window.OpenFor(window);Settle(window);
        Assert.Equal(centered,window.Position);
    }
    [AvaloniaFact]
    public void SystemNewMenuUsesSharedGlassThemeAndPreservesSystemCommands()
    {
        using var fixture=new Fixture();uint selected=0;
        var entries=new[]{new CedroModernDock.Infrastructure.Windows.Native.WindowsNewMenu.Entry("系统文件夹",19,true,false,Array.Empty<CedroModernDock.Infrastructure.Windows.Native.WindowsNewMenu.Entry>()),
            new CedroModernDock.Infrastructure.Windows.Native.WindowsNewMenu.Entry("",0,false,true,Array.Empty<CedroModernDock.Infrastructure.Windows.Native.WindowsNewMenu.Entry>()),
            new CedroModernDock.Infrastructure.Windows.Native.WindowsNewMenu.Entry("系统文档",42,false,false,Array.Empty<CedroModernDock.Infrastructure.Windows.Native.WindowsNewMenu.Entry>())};
        var menu=LaunchpadWindow.CreateSystemNewMenu(entries,id=>selected=id);
        try
        {
            menu.Open(fixture.Window.FindControl<Button>("NewButton")!);Dispatcher.UIThread.RunJobs();fixture.Window.UpdateLayout();
            AssertBrowserMenu(menu);
            Assert.True(menu.CornerRadius.TopLeft>=14);Assert.True(menu.Background is Avalonia.Media.IGradientBrush||menu.Background is Avalonia.Media.ISolidColorBrush{Color.A:<240});
            Assert.Equal(3,menu.Items.Count);Assert.Equal("系统文件夹",((MenuItem)menu.Items[0]!).Header);Assert.IsType<Separator>(menu.Items[1]);Assert.False(((MenuItem)menu.Items[2]!).IsEnabled);
            ((MenuItem)menu.Items[0]!).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));Assert.Equal(19u,selected);
        }
        finally{menu.Close();}
    }
    [AvaloniaFact]
    public void NewButtonRequestsDesktopNewMenuAndBlankContextDoesNothing()
    {
        using var fixture=new Fixture();int shown=0;
        var property=typeof(LaunchpadWindow).GetProperty("ShowNewMenu");Assert.NotNull(property);
        property.SetValue(fixture.Window,(Action<IntPtr,string,int,int>)((_,path,_,_)=>{Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),path);shown++;}));
        var grid=fixture.Window.FindControl<ItemsControl>("EntryGrid")!;
        grid.RaiseEvent(new ContextRequestedEventArgs{RoutedEvent=Control.ContextRequestedEvent});
        Assert.Equal(0,shown);
        var create=fixture.Window.FindControl<Button>("NewButton")!;var add=fixture.Window.FindControl<Button>("AddButton")!;
        Assert.Equal("新建",create.Content);Assert.True(Grid.GetColumn(create)<Grid.GetColumn(add));Assert.Equal(add.Padding,create.Padding);Assert.Equal(add.Background,create.Background);
        var displayed=grid.ItemsSource;int changes=0;fixture.Window.Changed=()=>changes++;
        create.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Same(displayed,grid.ItemsSource);Assert.Equal(0,changes);
        Assert.Equal(1,shown);Assert.True(fixture.Window.IsVisible);
        var surface=fixture.Window.FindControl<Border>("LaunchpadSurface")!;
        surface.RaiseEvent(new ContextRequestedEventArgs{RoutedEvent=Control.ContextRequestedEvent});Assert.Equal(1,shown);
        property.SetValue(fixture.Window,(Action<IntPtr,string,int,int>)((_,_,_,_)=>throw new IOException("test creation failure")));
        create.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Contains("test creation failure",fixture.Window.FindControl<TextBlock>("ActionStatus")!.Text);Assert.True(fixture.Window.IsVisible);
    }
    [AvaloniaFact]
    public async Task LaunchpadCloseWaitsForOneGenieTransitionAndRestoresOpacity()
    {
        using var fixture=new Fixture();var ready=new TaskCompletionSource();int calls=0;
        fixture.Window.GenieTransition=(_,closing)=>{Assert.True(closing);calls++;return ready.Task;};
        fixture.Window.Hide();fixture.Window.Hide();
        Assert.Equal(1,calls);Assert.True(fixture.Window.IsVisible);Assert.True(fixture.Window.IsGenieTransitioning);
        ready.SetResult();await Task.Yield();Dispatcher.UIThread.RunJobs();
        Assert.False(fixture.Window.IsVisible);Assert.False(fixture.Window.IsGenieTransitioning);Assert.Equal(1,fixture.Window.Opacity);
    }
    [AvaloniaFact]
    public async Task OutsideCloseDuringLaunchpadOpenIsAppliedAfterTheOpeningTransition()
    {
        using var fixture=new Fixture();fixture.Window.Hide();var ready=new TaskCompletionSource();var phases=new List<bool>();
        fixture.Window.GenieTransition=(_,closing)=>{phases.Add(closing);return closing?Task.CompletedTask:ready.Task;};
        fixture.Window.OpenFor(fixture.Window);fixture.Window.Hide();
        Assert.True(fixture.Window.IsGenieTransitioning);Assert.Equal(new[]{false},phases);
        ready.SetResult();await Task.Yield();Dispatcher.UIThread.RunJobs();
        Assert.Equal(new[]{false,true},phases);Assert.False(fixture.Window.IsVisible);Assert.Equal(1,fixture.Window.Opacity);
    }
    [AvaloniaFact]
    public void LaunchpadKeepsBackgroundInsideRoundedSurfaceWithoutWindowWideBlur()
    {
        using var fixture=new Fixture();
        foreach(bool glass in new[]{true,false,true})
        {
            fixture.Window.Refresh();Settle(fixture.Window);
            Assert.Equal(new[]{WindowTransparencyLevel.Transparent},fixture.Window.TransparencyLevelHint);
            Assert.Equal(Avalonia.Media.Brushes.Transparent,fixture.Window.Background);
            Assert.NotNull(fixture.Window.FindControl<Border>("LaunchpadSurface")!.Background);
            var shadow=fixture.Window.FindControl<Border>("LaunchpadSurface")!.BoxShadow;
            Assert.NotEqual(default(Avalonia.Media.BoxShadows),shadow);
        }
    }
    [AvaloniaFact]
    public void GlassLaunchpadTextRetainsContrastEvenOverAWhiteBackdrop()
    {
        using var fixture=new Fixture();
        fixture.Window.Refresh();Settle(fixture.Window);
        var brush=Assert.IsType<Avalonia.Media.LinearGradientBrush>(fixture.Window.FindControl<Border>("LaunchpadSurface")!.Background);
        static double Channel(double value)=>value<=.04045?value/12.92:Math.Pow((value+.055)/1.055,2.4);
        static double Luminance(double r,double g,double b)=>.2126*Channel(r)+.7152*Channel(g)+.0722*Channel(b);
        var caption = fixture.Buttons()[0].GetVisualDescendants().OfType<TextBlock>().First(x => x.Text == "A");
        var fg = Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(caption.Foreground).Color;
        double text=Luminance(fg.R/255d,fg.G/255d,fg.B/255d);
        foreach(var stop in brush.GradientStops)
        {
            var c=stop.Color;double a=c.A/255d;
            double background=Luminance(c.R/255d*a+1-a,c.G/255d*a+1-a,c.B/255d*a+1-a);
            Assert.True((background+.05)/(text+.05)>=4.5);
            Assert.True((Luminance(c.R/255d*a,c.G/255d*a,c.B/255d*a)+.05)/(text+.05)>=4.5);
        }
    }
    [AvaloniaFact]
    public void ControlAndShiftMouseClicksSelectWithoutLaunchingAndSurviveSearch()
    {
        using var fixture=new Fixture();
        var first=Center(fixture.Buttons()[0],fixture.Window);
        fixture.Window.MouseDown(first,MouseButton.Left,RawInputModifiers.Control);fixture.Window.MouseUp(first,MouseButton.Left,RawInputModifiers.Control);Settle(fixture.Window);
        Assert.Equal(0,fixture.Launcher.Launches);Assert.Contains("1",fixture.Window.FindControl<TextBlock>("SelectionCount")!.Text);
        var second=Center(fixture.Buttons()[1],fixture.Window);
        fixture.Window.MouseDown(second,MouseButton.Left,RawInputModifiers.Shift);fixture.Window.MouseUp(second,MouseButton.Left,RawInputModifiers.Shift);Settle(fixture.Window);
        Assert.Equal(0,fixture.Launcher.Launches);Assert.Contains("2",fixture.Window.FindControl<TextBlock>("SelectionCount")!.Text);
        fixture.Window.FindControl<TextBox>("SearchBox")!.Text="B";Settle(fixture.Window);
        Assert.True(((DockItemViewModel)Assert.Single(fixture.Buttons()).DataContext!).IsSelected);
        Assert.Contains("2",fixture.Window.FindControl<TextBlock>("SelectionCount")!.Text);
    }
    [AvaloniaFact]
    public void BulkManagementEntryIsAvailableAndDoesNotLaunchApplications()
    {
        using var fixture=new Fixture();
        var manage=fixture.Window.FindControl<Button>("ManageButton");Assert.NotNull(manage);
        manage.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Settle(fixture.Window);
        var point=Center(fixture.Buttons()[0],fixture.Window);
        fixture.Window.MouseDown(point,MouseButton.Left);fixture.Window.MouseUp(point,MouseButton.Left);Settle(fixture.Window);
        Assert.Equal(0,fixture.Launcher.Launches);Assert.Contains("1",fixture.Window.FindControl<TextBlock>("SelectionCount")!.Text);
    }
    [AvaloniaFact]
    public void RealMouseDragReordersAndDoesNotLaunchEitherEntry()
    {
        using var fixture = new Fixture();
        var buttons = fixture.Buttons();
        var from = Center(buttons[0], fixture.Window);
        var to = Center(buttons[1], fixture.Window);
        fixture.Window.MouseDown(from, MouseButton.Left);
        var diagnostic = GestureState(fixture.Window, from);
        fixture.Window.MouseMove(new Point(from.X + 12, from.Y), RawInputModifiers.LeftMouseButton);
        diagnostic += " | after first move: " + GestureState(fixture.Window, to);
        fixture.Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        diagnostic += " | after target move: " + GestureState(fixture.Window, to);
        Assert.True((bool)typeof(LaunchpadWindow).GetField("_dragging", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(fixture.Window)!, diagnostic);
        fixture.Window.MouseUp(to, MouseButton.Left);
        Settle(fixture.Window);
        Assert.Equal(new[] { "B", "A" }, fixture.Repository.Model.Launchpad!.Entries.Select(item => item.Label));
        Assert.Equal(0, fixture.Launcher.Launches);
        Assert.Null(Pressed(fixture.Window));
    }

    [AvaloniaFact]
    public void NormalMouseClickLaunchesOnceAndClearsPressEvenWhenButtonHandlesRelease()
    {
        using var fixture = new Fixture();
        var point = Center(fixture.Buttons()[0], fixture.Window);
        fixture.Window.MouseDown(point, MouseButton.Left);
        fixture.Window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, fixture.Launcher.Launches);
        Assert.Null(Pressed(fixture.Window));
    }

    [AvaloniaFact]
    public void ShortcutTargetChangeRefreshesCachedViewModelAndPinsNewExecutable()
    {
        using var fixture = new Fixture();
        var entry = fixture.Repository.Model.Launchpad!.Entries[0];
        var before = Assert.IsType<DockItemViewModel>(fixture.Buttons()[0].DataContext);
        Assert.Equal(@"D:\OwnedFixture\old.exe", before.ExecutablePath);
        entry.ApplicationPath = @"D:\OwnedFixture\new.exe";
        fixture.Window.Refresh();
        Settle(fixture.Window);
        var after = Assert.IsType<DockItemViewModel>(fixture.Buttons()[0].DataContext);
        Assert.Same(before, after);
        Assert.Equal(entry.ApplicationPath, after.ExecutablePath);
        Assert.True(new DockPinningService(fixture.Dock).PinProgram(after.ExecutablePath!, after.Label));
        var pin = Assert.Single(fixture.Repository.Model.Items.OfType<DockProgramItemModel>());
        Assert.Equal(@"D:\OwnedFixture\new.exe", pin.ExecutablePath);
    }

    [AvaloniaFact]
    public async Task DraggingLaunchpadIconOntoDockPinsCopyAtDropSlotWithoutLaunchingOrRemovingSource()
    {
        using var fixture=new Fixture(); fixture.Window.Hide();
        var dock=new MainWindow(); dock.SetAppServices(fixture.Services);
        dock.DataContext=new MainWindowViewModel(fixture.Services); dock.Show(); Settle(dock);
        try
        {
            dock.FindControl<Button>("LaunchpadButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            var launchpad=(LaunchpadWindow)typeof(MainWindow).GetField("_launchpadWindow",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(dock)!;
            Settle(launchpad); dock.Position=new PixelPoint(300,1100); Settle(dock);
            var entry=launchpad.FindControl<ItemsControl>("EntryGrid")!.GetVisualDescendants().OfType<Button>().First(b=>b.DataContext is DockItemViewModel);
            var from=Center(entry,launchpad);
            var pinButton=dock.FindControl<ItemsControl>("PinnedItems")!.GetVisualDescendants().OfType<Button>().First(b=>b.DataContext is DockItemViewModel);
            // Headless windows do not implement cross-window screen origins. Adapt only
            // that platform boundary; exercise the real drop handler and mouse capture.
            var dockPoint=dock.PointToScreen(Center(pinButton,dock)-new Point(pinButton.Bounds.Width/4,0));
            var drop=typeof(MainWindow).GetMethod("PinLaunchpadDropAsync",BindingFlags.Instance|BindingFlags.NonPublic)!;
            launchpad.PinToDock=(item,_) => (Task<bool>)drop.Invoke(dock,new object[]{item,dockPoint})!;
            var target=new Point(from.X,launchpad.Bounds.Height+50);
            launchpad.MouseDown(from,MouseButton.Left);
            launchpad.MouseMove(new Point(from.X+12,from.Y),RawInputModifiers.LeftMouseButton);
            launchpad.MouseMove(target,RawInputModifiers.LeftMouseButton);
            launchpad.MouseUp(target,MouseButton.Left);
            await Task.Delay(100); Settle(launchpad); Settle(dock);
            Assert.True(fixture.Repository.Model.Items.Count==2,$"from={from}, target={target}, launcher={launchpad.Position}/{launchpad.Bounds}, dock={dock.Position}/{dock.Bounds}, callback={launchpad.PinToDock!=null}, error={launchpad.FindControl<TextBlock>("EmptyText")!.Text}, pins={string.Join(",",fixture.Repository.Model.Items.Select(i=>i.Label))}");
            var pin=Assert.IsType<DockFolderItemModel>(fixture.Repository.Model.Items[0]);
            Assert.Equal(@"D:\OwnedFixture\a.lnk",pin.Path); Assert.Equal(@"D:\OwnedFixture\old.exe",pin.ApplicationPath);
            Assert.Equal(new[]{"A","B"},fixture.Repository.Model.Launchpad!.Entries.Select(i=>i.Label));
            Assert.NotSame(fixture.Repository.Model.Launchpad.Entries[0],pin); Assert.Equal(0,fixture.Launcher.Launches);
            Assert.False((bool)typeof(MainWindow).GetField("_externalDrag",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(dock)!);
            launchpad.Close();
        }
        finally{dock.Close();}
    }

    [AvaloniaFact] public void ScrollingKeepsUniformRowsAndAllEntries()
    {
        using var f=new Fixture();for(int i=0;i<50;i++)f.Repository.Model.Launchpad!.Entries.Add(new($"Item{i}",$@"D:\OwnedFixture\{i}.txt"));
        f.Window.Refresh();Settle(f.Window);var scroll=f.Window.FindControl<ScrollViewer>("EntryScroll")!;
        var grid=(Avalonia.Controls.Primitives.UniformGrid)f.Window.FindControl<ItemsControl>("EntryGrid")!.ItemsPanelRoot!;
        Assert.Equal(52,f.Buttons().Length);Assert.Equal(102,grid.Bounds.Height/grid.Rows);
        var height=grid.Bounds.Height;scroll.Offset=new Vector(0,scroll.Extent.Height);Settle(f.Window);
        Assert.True(scroll.Offset.Y>0);Assert.Equal(height,grid.Bounds.Height);Assert.Equal(52,f.Buttons().Length);
    }

    [AvaloniaFact] public void ScrolledListKeepsIconCentersOnFixedColumnsRegardlessOfLabelWidth()
    {
        using var f=new Fixture();f.Repository.Model.Launchpad!.Entries.Clear();
        string[] names={"工业大数据存储与管理","动漫共和国概念版","腾讯会议","DataGrip 2026.1.3","Legion Zone","短名"};
        for(int i=0;i<65;i++)f.Repository.Model.Launchpad.Entries.Add(new(names[i%names.Length]+$" {i}",$@"D:\OwnedFixture\column{i}.txt"));
        f.Window.Refresh();Settle(f.Window);var scroll=f.Window.FindControl<ScrollViewer>("EntryScroll")!;
        double[]? centers=null;
        foreach(double offset in new[]{0d,250d,1000d})
        {
            scroll.Offset=new Vector(0,offset);Settle(f.Window);
            var panel=(Avalonia.Controls.Primitives.UniformGrid)f.Window.FindControl<ItemsControl>("EntryGrid")!.ItemsPanelRoot!;
            var cells=panel.Children.Where(c=>c.IsVisible).ToArray();var buttons=f.Buttons();
            var origin=panel.TranslatePoint(default,f.Window)!.Value;
            var expected=cells.Take(panel.Columns).Select(c=>origin.X+c.Bounds.Center.X).ToArray();centers??=expected;
            for(int i=0;i<cells.Length;i++)
            {
                var image=buttons[i].GetVisualDescendants().OfType<Image>().Single();
                double actual=image.TranslatePoint(new Point(image.Bounds.Width/2,0),f.Window)!.Value.X;
                Assert.InRange(Math.Abs(actual-centers[i%panel.Columns]),0,1.5);
                Assert.InRange(Math.Abs(cells[i].Bounds.Top-(i/panel.Columns)*102),0,1.5);
            }
        }
        f.Window.FindControl<TextBox>("SearchBox")!.Text="Legion Zone 64";Settle(f.Window);Assert.Single(f.Buttons());Assert.Equal(0,scroll.Offset.Y);
    }
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DesktopDeleteMenuRecyclesOnlyAfterSelectionAndPreservesEntryOnCancellation(bool cancel)
    {
        var root=Path.Combine(Path.GetTempPath(),"LaunchpadDeleteMenu",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var source=Path.Combine(root,"document.txt");File.WriteAllText(source,"owned fixture");
        var recycled=Path.Combine(root,"recycled.txt");
        var deletion=new DesktopEntryDeletionService(new[]{root},(path,isDirectory)=>
        {
            if(cancel)throw new OperationCanceledException();
            File.Move(path,recycled);
        });
        using var f=new Fixture(deletion);
        var entries=f.Repository.Model.Launchpad!.Entries;entries.Clear();
        var entry=new DockFolderItemModel("Desktop document",source){DesktopSourcePath=source};entries.Add(entry);
        f.Window.Refresh();Settle(f.Window);
        ContextMenu? opened=null;
        using var subscription=MenuBase.OpenedEvent.AddClassHandler<ContextMenu>((menu,_)=>opened=menu);
        var point=Center(Assert.Single(f.Buttons()),f.Window);
        f.Window.MouseDown(point,MouseButton.Right);f.Window.MouseUp(point,MouseButton.Right);Settle(f.Window);
        Assert.NotNull(opened);
        var delete=Assert.Single(opened.Items.OfType<MenuItem>().Where(item=>item.Header?.ToString()=="删除桌面文件（移至回收站）"));
        Assert.True(delete.IsEnabled);Assert.True(File.Exists(source));Assert.Contains(entry,entries);
        delete.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        for(int i=0;i<100&&string.IsNullOrEmpty(f.Window.FindControl<TextBlock>("ActionStatus")!.Text);i++)
        {await Task.Delay(10);Settle(f.Window);}
        if(cancel)
        {
            Assert.True(File.Exists(source));Assert.Contains(entry,entries);
            Assert.Contains("已取消",f.Window.FindControl<TextBlock>("ActionStatus")!.Text);
        }
        else
        {
            Assert.False(File.Exists(source));Assert.True(File.Exists(recycled));Assert.DoesNotContain(entry,entries);
            Assert.Contains("回收站",f.Window.FindControl<TextBlock>("ActionStatus")!.Text);
        }
        Assert.Equal(0,f.Launcher.Launches);opened.Close();
    }
    [AvaloniaFact]
    public void DesktopDeleteIsDisabledForNonDesktopEntry()
    {
        using var f=new Fixture(new DesktopEntryDeletionService(Array.Empty<string>(),(_,_)=>throw new InvalidOperationException()));
        ContextMenu? opened=null;
        using var subscription=MenuBase.OpenedEvent.AddClassHandler<ContextMenu>((menu,_)=>opened=menu);
        var point=Center(f.Buttons()[0],f.Window);
        f.Window.MouseDown(point,MouseButton.Right);f.Window.MouseUp(point,MouseButton.Right);Settle(f.Window);
        Assert.NotNull(opened);
        Assert.False(Assert.Single(opened.Items.OfType<MenuItem>().Where(item=>item.Header?.ToString()=="删除桌面文件（移至回收站）")).IsEnabled);
        Assert.Equal(2,f.Repository.Model.Launchpad!.Entries.Count);Assert.Equal(0,f.Launcher.Launches);opened.Close();
    }
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void DraggingIntoCellMarginsOrEmptyTailMovesEntryAndShowsFeedback(bool emptyTail)
    {
        using var f=new Fixture();
        var buttons=f.Buttons();var start=Center(buttons[0],f.Window);
        var panel=f.Window.FindControl<ItemsControl>("EntryGrid")!.ItemsPanelRoot!;
        var target=emptyTail?panel.TranslatePoint(new Point(panel.Bounds.Width-2,panel.Bounds.Height-2),f.Window)!.Value
            :((Control)buttons[1].Parent!).TranslatePoint(new Point(1,1),f.Window)!.Value;
        f.Window.MouseDown(start,MouseButton.Left);
        f.Window.MouseMove(new Point(start.X+12,start.Y),RawInputModifiers.LeftMouseButton);
        f.Window.MouseMove(target,RawInputModifiers.LeftMouseButton);Settle(f.Window);
        Assert.True(f.Window.FindControl<Control>("DragGhost")?.IsVisible==true);
        f.Window.MouseUp(target,MouseButton.Left);Settle(f.Window);
        Assert.Equal(new[]{"B","A"},f.Repository.Model.Launchpad!.Entries.Select(i=>i.Label));
        Assert.Equal(0,f.Launcher.Launches);Assert.False(f.Window.FindControl<Control>("DragGhost")!.IsVisible);
    }

    [AvaloniaFact] public async Task DraggingAtBottomScrollsAndEscapeCancelsWithoutChangingOrder()
    {
        using var f=new Fixture();for(int i=0;i<35;i++)f.Repository.Model.Launchpad!.Entries.Add(new($"Item{i}",$@"D:\OwnedFixture\drag{i}.txt"));
        f.Window.Refresh();Settle(f.Window);var scroll=f.Window.FindControl<ScrollViewer>("EntryScroll")!;
        var before=f.Repository.Model.Launchpad!.Entries.ToArray();var start=Center(f.Buttons()[0],f.Window);
        var edge=scroll.TranslatePoint(new Point(scroll.Bounds.Width/2,scroll.Bounds.Height-2),f.Window)!.Value;
        f.Window.MouseDown(start,MouseButton.Left);f.Window.MouseMove(new Point(start.X+12,start.Y),RawInputModifiers.LeftMouseButton);f.Window.MouseMove(edge,RawInputModifiers.LeftMouseButton);
        for(int i=0;i<100&&scroll.Offset.Y==0;i++){await Task.Delay(10);Settle(f.Window);}
        Assert.True(scroll.Offset.Y>0);Assert.NotNull(Pressed(f.Window));
        f.Window.KeyPress(Key.Escape,RawInputModifiers.None);f.Window.MouseUp(edge,MouseButton.Left);Settle(f.Window);
        Assert.Equal(before,f.Repository.Model.Launchpad.Entries);Assert.Equal(0,f.Launcher.Launches);Assert.False(f.Window.FindControl<Control>("DragGhost")!.IsVisible);
    }

    [AvaloniaTheory][InlineData(false)][InlineData(true)]
    public async Task DragScrollsAtTopAndBottomWithoutLosingPressedItem(bool overshoot)
    {
        using var f=new Fixture();for(int i=0;i<35;i++)f.Repository.Model.Launchpad!.Entries.Add(new($"Item{i}",$@"D:\OwnedFixture\edge{i}.txt"));
        f.Window.Refresh();Settle(f.Window);var scroll=f.Window.FindControl<ScrollViewer>("EntryScroll")!;var start=Center(f.Buttons()[0],f.Window);
        // The documents precede both shortcuts even though stored after them.
        Assert.Equal("Item0", ((DockItemViewModel)f.Buttons()[0].DataContext!).Label);
        Assert.Equal("Item1", ((DockItemViewModel)f.Buttons()[1].DataContext!).Label);
        var edge=scroll.TranslatePoint(new Point(scroll.Bounds.Width/2,scroll.Bounds.Height+(overshoot?8:-2)),f.Window)!.Value;
        f.Window.MouseDown(start,MouseButton.Left);f.Window.MouseMove(new Point(start.X+12,start.Y),RawInputModifiers.LeftMouseButton);f.Window.MouseMove(edge,RawInputModifiers.LeftMouseButton);
        Assert.True(f.Window.FindControl<Control>("DragNextHint")!.IsVisible);
        for(int i=0;i<100&&scroll.Offset.Y<70;i++){await Task.Delay(10);Settle(f.Window);}Assert.True(scroll.Offset.Y>0);Assert.NotNull(Pressed(f.Window));
        var top=scroll.TranslatePoint(new Point(scroll.Bounds.Width/2,overshoot?-8:2),f.Window)!.Value;f.Window.MouseMove(top,RawInputModifiers.LeftMouseButton);
        Assert.True(f.Window.FindControl<Control>("DragPreviousHint")!.IsVisible);
        for(int i=0;i<100&&scroll.Offset.Y>0;i++){await Task.Delay(10);Settle(f.Window);}Assert.Equal(0,scroll.Offset.Y);
        var end=Center(f.Buttons()[1],f.Window);f.Window.MouseMove(end,RawInputModifiers.LeftMouseButton);
        f.Window.MouseUp(end,MouseButton.Left);Settle(f.Window);
        Assert.Equal("Item1", ((DockItemViewModel)f.Buttons()[0].DataContext!).Label);
        Assert.Equal("Item0", ((DockItemViewModel)f.Buttons()[1].DataContext!).Label);
        Assert.Equal(new[]{"A","B","Item1","Item0"}, f.Repository.Model.Launchpad!.Entries.Take(4).Select(x=>x.Label));
        Assert.Equal(0,f.Launcher.Launches);
    }
    private static string GestureState(LaunchpadWindow window, Point point)
    {
        object? Field(string name) => typeof(LaunchpadWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window);
        var visual = window.InputHitTest(point) as Visual;
        var button = visual as Button ?? visual?.FindAncestorOfType<Button>();
        return $"pressed={(Field("_pressed") as DockItemViewModel)?.Label ?? "null"}, target={(Field("_target") as DockItemViewModel)?.Label ?? "null"}, dragging={Field("_dragging")}, hit={visual?.GetType().Name}, hitButton={(button?.DataContext as DockItemViewModel)?.Label ?? "null"}";
    }

    [AvaloniaFact] public void SearchFiltersScrollableGridAndKeyboardNavigationRevealsOffscreenEntry()
    {
        using var f=new Fixture();for(int i=0;i<50;i++)f.Repository.Model.Launchpad!.Entries.Add(new($"测试项目 {i}",$@"D:\OwnedFixture\{i}.txt"));
        f.Window.Refresh();Settle(f.Window);var scroll=f.Window.FindControl<ScrollViewer>("EntryScroll")!;
        f.Buttons()[0].Focus();for(int i=0;i<7;i++)f.Window.KeyPress(Key.Down,RawInputModifiers.None);Settle(f.Window);Assert.True(scroll.Offset.Y>0);
        f.Window.FindControl<TextBox>("SearchBox")!.Text="B";Settle(f.Window);Assert.Single(f.Buttons());Assert.Equal(0,scroll.Offset.Y);
    }
    [Fact]
    public void JsonReloadKeepsLaunchpadOrderAndManualEntries()
    {
        var path=Path.Combine(Path.GetTempPath(),"CedroLaunchpadTests",Guid.NewGuid().ToString("N"),"config.json");
        var repo=new CedroModernDock.Infrastructure.Windows.Persistence.JsonDockRepository(path);
        repo.SaveChecked(new DockModel{Items=new(){new DockSettingsItemModel()}});
        var service=new LaunchpadService(new DockService(repo));
        service.Add("中文网址","https://example.com");service.Add("文件",@"D:\OwnedFixture\document.txt");
        service.Move(service.Model.Entries[1],service.Model.Entries[0]);
        var stored=repo.Load();Assert.Equal(new[]{"文件","中文网址"},stored.Launchpad!.Entries.Select(i=>i.Label));
        Assert.Single(stored.Items);
    }
    private static object? Pressed(LaunchpadWindow window)
        => typeof(LaunchpadWindow).GetField("_pressed", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window);
    private static Point Center(Control button, Window window)
        => button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
    [AvaloniaFact]
    public void RightClickRenameEditsUnderIconAndEnterSavesWithoutDialogOrLaunch()
    {
        using var f=new Fixture();int changes=0;f.Window.Changed=()=>changes++;
        var editor=BeginRename(f);var button=f.Buttons()[0];
        Assert.Empty(f.Window.OwnedWindows);Assert.NotNull(editor.FindAncestorOfType<Button>());Assert.Null(button.GetValue(ToolTip.TipProperty));
        var icon=button.GetVisualDescendants().OfType<Avalonia.Controls.Image>().First();
        Assert.True(editor.TranslatePoint(default,f.Window)!.Value.Y>=icon.TranslatePoint(new Point(0,icon.Bounds.Height),f.Window)!.Value.Y);
        editor.Text="Renamed";f.Window.KeyPress(Key.Enter,RawInputModifiers.None);Settle(f.Window);
        Assert.Equal("Renamed",f.Repository.Model.Launchpad!.Entries[0].Label);Assert.Equal("Renamed",((DockItemViewModel)f.Buttons()[0].DataContext!).Label);
        Assert.DoesNotContain(f.Window.GetVisualDescendants().OfType<TextBox>(),x=>x.Name=="EntryRenameInput");Assert.Equal(1,changes);Assert.Equal(0,f.Launcher.Launches);
    }
    [AvaloniaFact]
    public void EscapeCancelsInlineRenameWithoutClosingLaunchpad()
    {
        using var f=new Fixture();var editor=BeginRename(f);editor.Text="Ignored";f.Window.KeyPress(Key.Escape,RawInputModifiers.None);Settle(f.Window);
        Assert.Equal("A",f.Repository.Model.Launchpad!.Entries[0].Label);Assert.Equal(0,f.Launcher.Launches);Assert.True(f.Window.IsVisible);Assert.Empty(f.Window.OwnedWindows);Assert.Null(f.Buttons()[0].GetValue(ToolTip.TipProperty));Assert.Equal("A",Avalonia.Automation.AutomationProperties.GetName(f.Buttons()[0]));
        Assert.DoesNotContain(f.Window.GetVisualDescendants().OfType<TextBox>(),x=>x.Name=="EntryRenameInput");
    }
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedInlineRenameRestoresOldLabelAndShowsOneDialog(bool saveFailure)
    {
        using var f=new Fixture();int changes=0;f.Window.Changed=()=>changes++;var editor=BeginRename(f);
        f.Repository.Fail=saveFailure;editor.Text=saveFailure?"Changed":" ";f.Window.KeyPress(Key.Enter,RawInputModifiers.None);Settle(f.Window);
        Assert.Equal("A",f.Repository.Model.Launchpad!.Entries[0].Label);Assert.Equal("A",((DockItemViewModel)f.Buttons()[0].DataContext!).Label);
        Assert.DoesNotContain(f.Window.GetVisualDescendants().OfType<TextBox>(),x=>x.Name=="EntryRenameInput");
        var dialog=Assert.Single(f.Window.OwnedWindows);Assert.Equal("重命名失败",dialog.Title);
        Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(),x=>x.Text?.Contains(saveFailure?"Owned fixture save failure":"有效的名称")==true);
        Assert.Equal(0,changes);Assert.Equal(0,f.Launcher.Launches);
        Assert.Single(dialog.GetVisualDescendants().OfType<Button>()).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));Settle(f.Window);
        Assert.Empty(f.Window.OwnedWindows);Assert.True(f.Window.IsVisible);f.Repository.Fail=false;
        editor=BeginRename(f);editor.Text="Retry";f.Window.KeyPress(Key.Enter,RawInputModifiers.None);Settle(f.Window);
        Assert.Equal("Retry",f.Repository.Model.Launchpad!.Entries[0].Label);Assert.Empty(f.Window.OwnedWindows);
    }
    [AvaloniaFact]
    public void FailedRenameOnClickAwayDoesNotOpenAnotherAppOrRepeatTheDialog()
    {
        using var f=new Fixture();var editor=BeginRename(f);editor.Text=" ";var point=Center(f.Buttons()[1],f.Window);
        f.Window.MouseDown(point,MouseButton.Left);f.Window.MouseUp(point,MouseButton.Left);Settle(f.Window);
        Assert.Equal("A",f.Repository.Model.Launchpad!.Entries[0].Label);Assert.Equal(0,f.Launcher.Launches);
        var dialog=Assert.Single(f.Window.OwnedWindows);dialog.Close();Settle(f.Window);Assert.Empty(f.Window.OwnedWindows);
    }
    [AvaloniaFact]
    public void ClickingAnotherIconCommitsInlineRenameWithoutLaunchingIt()
    {
        using var f=new Fixture();var editor=BeginRename(f);editor.Text="Renamed";var point=Center(f.Buttons()[1],f.Window);
        f.Window.MouseDown(point,MouseButton.Left);f.Window.MouseUp(point,MouseButton.Left);Settle(f.Window);
        Assert.Equal("Renamed",f.Repository.Model.Launchpad!.Entries[0].Label);Assert.Equal(0,f.Launcher.Launches);
    }
    private static TextBox BeginRename(Fixture f)
    {
        ContextMenu? opened=null;using var subscription=MenuBase.OpenedEvent.AddClassHandler<ContextMenu>((menu,_)=>opened=menu);
        var point=Center(f.Buttons()[0],f.Window);f.Window.MouseDown(point,MouseButton.Right);f.Window.MouseUp(point,MouseButton.Right);Settle(f.Window);
        var rename=Assert.Single(opened!.Items.OfType<MenuItem>().Where(i=>i.Header?.ToString()=="重命名…"));opened.Close();
        rename.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));Settle(f.Window);
        return Assert.Single(f.Window.GetVisualDescendants().OfType<TextBox>().Where(x=>x.Name=="EntryRenameInput"));
    }
    [AvaloniaFact]
    public void LaunchpadAddMenuOffersEveryWindowsModuleAndAddsAllWithoutChangingDock()
    {
        using var f=new Fixture();var before=f.Repository.Model.Launchpad!.Entries.ToArray();ContextMenu? menu=null;
        using var subscription=MenuBase.OpenedEvent.AddClassHandler<ContextMenu>((opened,_)=>menu=opened);
        f.Window.FindControl<Button>("AddButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));Settle(f.Window);
        AssertBrowserMenu(menu!);
        var modules=Assert.Single(menu!.Items.OfType<MenuItem>().Where(i=>i.Header?.ToString()=="Windows 模块…"));menu.Close();
        modules.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));Settle(f.Window);
        var dialog=Assert.Single(f.Window.OwnedWindows);var vm=Assert.IsType<AddWindowsModulesViewModel>(dialog.DataContext);Assert.Equal(5,vm.ModuleNames.Count);Assert.All(vm.ModuleNames,m=>Assert.NotNull(m.Icon));
        f.Window.RaiseEvent(new KeyEventArgs{RoutedEvent=InputElement.KeyDownEvent,Key=Key.Enter});Settle(f.Window);
        Assert.Contains(dialog,f.Window.OwnedWindows);Assert.Equal(0,f.Launcher.Launches);
        dialog.FindControl<Button>("AddAllModulesButton")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));Settle(f.Window);
        Assert.Equal(7,f.Repository.Model.Launchpad!.Entries.Count);Assert.Same(before[0],f.Repository.Model.Launchpad.Entries[0]);Assert.Single(f.Dock.GetItems());Assert.Equal(0,f.Launcher.Launches);
        var module=new LaunchpadService(f.Dock).Model.Entries.First(e=>WindowsModuleCatalog.FromEntryPath(e.Path)=="mypc");
        var icon=f.Services.DockService.GetDock().Launchpad!.Entries.IndexOf(module);Assert.NotNull(((DockItemViewModel)f.Buttons()[icon].DataContext!).Icon);
    }
    [AvaloniaFact]
    public void ModulePickerCanAddOnlyOneAndDoesNotDuplicateItOnSecondClick()
    {
        using var f=new Fixture();var launchpad=new LaunchpadService(f.Dock);var vm=new AddWindowsModulesViewModel(f.Services,()=>{},launchpad){SelectedIndex=2};
        vm.AddSelectedModule();vm.AddSelectedModule();Assert.Single(launchpad.Model.Entries.Where(e=>WindowsModuleCatalog.FromEntryPath(e.Path)=="trash"));Assert.Single(f.Dock.GetItems());
    }
    [AvaloniaFact]
    public void HiddenEntryCleanupPreservesSearchAndRebuildsOnShow()
    {
        using var f = new Fixture();
        var window = f.Window;
        var grid = window.FindControl<ItemsControl>("EntryGrid")!;
        var search = window.FindControl<TextBox>("SearchBox")!;
        search.Text = "A";
        window.Refresh();
        var before = f.Buttons().Length;
        Assert.True(before > 0);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var timer = (DispatcherTimer)typeof(LaunchpadWindow).GetField("_releaseEntries", flags)!.GetValue(window)!;
        var release = typeof(LaunchpadWindow).GetMethod("ReleaseHiddenEntries", flags)!;
        window.Hide();
        Assert.True(timer.IsEnabled);
        Assert.Equal(TimeSpan.FromSeconds(12),timer.Interval);
        window.Show();
        Assert.False(timer.IsEnabled);
        release.Invoke(window,null);
        Assert.NotNull(grid.ItemsSource);
        window.Hide();
        release.Invoke(window,null);
        Assert.False(timer.IsEnabled);
        Assert.Null(grid.ItemsSource);
        window.Refresh();
        Assert.Null(grid.ItemsSource);
        window.Show();
        Settle(window);
        Assert.Equal("A",search.Text);
        Assert.Equal(before,f.Buttons().Length);
    }

    [AvaloniaFact]
    public void AppBrowserMeasuredGridAndSuggestionReferences()
    {
        using var f = new Fixture();
        f.Repository.Model.Items.Add(new DockProgramItemModel("Pinned", @"D:\OwnedFixture\app0.exe"));
        for (int i=0;i<28;i++) f.Repository.Model.Launchpad!.Entries.Add(new($"Item {i}", $@"D:\OwnedFixture\app{i}.exe"));
        f.Window.Refresh(); Settle(f.Window);
        var surface = f.Window.FindControl<Border>("LaunchpadSurface")!;
        Assert.Equal(new Size(844,578),surface.Bounds.Size);
        var suggestions = f.Window.FindControl<ItemsControl>("Suggestions")!;
        Assert.Equal(7,suggestions.ItemCount);
        Assert.Equal(30,f.Buttons().Length);
        Assert.Same(f.Buttons()[2].DataContext,suggestions.Items[0]);
        Point Icon(Control tile)
        {
            var icon = tile.GetVisualDescendants().OfType<Image>().First();
            var slot = (Grid)icon.Parent!;
            Assert.Equal(new Size(61,61),slot.Bounds.Size);
            return slot.TranslatePoint(new Point(slot.Bounds.Width/2,slot.Bounds.Height/2),surface)!.Value;
        }
        Assert.InRange(Icon(suggestions).X,73,77);
        Assert.InRange(Icon(suggestions).Y,149,153);
        Assert.InRange(Icon(f.Buttons()[0]).Y,266,270);
        Assert.InRange(Icon(f.Buttons()[6]).X,746,754);
        Assert.InRange(Icon(f.Buttons()[7]).Y,368,372);
        var target = suggestions.GetVisualDescendants().OfType<Button>().First();
        DockItem? launched = null;
        f.Window.ItemLaunched = item => launched = item;
        var point = Center(target,f.Window);
        f.Window.MouseDown(point,MouseButton.Left); Settle(f.Window);
        var ring = target.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("ring"));
        Assert.Equal(new Size(69,69),ring.Bounds.Size);
        Assert.Equal(new Thickness(4),ring.BorderThickness);
        Assert.Equal(Avalonia.Media.Color.Parse("#0960CE"), Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(ring.BorderBrush).Color);
        f.Window.MouseUp(point,MouseButton.Left); Settle(f.Window);
        Assert.Same(f.Repository.Model.Launchpad!.Entries[2],launched);
        Assert.Equal(1,f.Launcher.Launches);
        Assert.False(f.Window.IsVisible);
    }

    [AvaloniaFact]
    public void AppBrowserCategorySearchListAndSortKeepModelOrder()
    {
        using var f = new Fixture();
        var model = f.Repository.Model.Launchpad!;
        model.Entries.Add(new("微信", @"D:\OwnedFixture\WeChat.exe"));
        model.Entries.Add(new("计算器", @"D:\OwnedFixture\calc.exe"));
        var original = model.Entries.ToArray();
        f.Window.Refresh(); Settle(f.Window);
        void Click(Button button)
        {
            var point = Center(button,f.Window);
            f.Window.MouseDown(point,MouseButton.Left); f.Window.MouseUp(point,MouseButton.Left); Settle(f.Window);
        }
        var categories = f.Window.FindControl<Grid>("Categories")!;
        Assert.Equal(6,categories.Children.Count);
        Click((Button)categories.Children[2]);
        Assert.Equal("微信",((DockItemViewModel)Assert.Single(f.Buttons()).DataContext!).Label);
        var input = f.Window.FindControl<TextBox>("SearchBox")!;
        input.Text="CALC";Settle(f.Window); Assert.Empty(f.Buttons());
        Click(f.Window.FindControl<Button>("ClearButton")!);
        input.Text="wechat";Settle(f.Window); Assert.Single(f.Buttons());
        Click(f.Window.FindControl<Button>("ClearButton")!);
        Click(f.Window.FindControl<Button>("MoreButton")!);
        Click(f.Window.FindControl<Button>("ViewButton")!);
        Click(f.Window.FindControl<Button>("SortButton")!);
        Assert.Equal(4,f.Buttons().Length);
        Assert.Equal(1,((Avalonia.Controls.Primitives.UniformGrid)f.Window.FindControl<ItemsControl>("EntryGrid")!.ItemsPanelRoot!).Columns);
        Assert.Equal(original,model.Entries);
        Assert.Equal(0,f.Launcher.Launches);
    }

    [AvaloniaFact]
    public void AppBrowserOtherSectionAndCompactCategoriesKeepAllItems()
    {
        using var f = new Fixture();
        for(int i=0;i<9;i++) f.Repository.Model.Launchpad!.Entries.Add(new($"工具 {i}",$@"D:\OwnedFixture\tools{i}.exe"));
        f.Window.Refresh(); Settle(f.Window);
        Assert.Equal(9,f.Buttons().Length);
        Assert.Equal(2,f.Window.FindControl<ItemsControl>("OtherGrid")!.ItemCount);
        f.Window.Width=560; Settle(f.Window);
        Assert.Equal(3,f.Window.FindControl<Grid>("Categories")!.ColumnDefinitions.Count);
        var last = f.Window.FindControl<Grid>("Categories")!.Children.Last();
        var point=Center(last,f.Window);
        f.Window.MouseDown(point,MouseButton.Left); f.Window.MouseUp(point,MouseButton.Left); Settle(f.Window);
        Assert.Equal(2,f.Buttons().Length);
        Assert.False(f.Window.FindControl<StackPanel>("OtherSection")!.IsVisible);
        Assert.Equal(11,f.Repository.Model.Launchpad!.Entries.Count);
    }

    private static GlassSurface BrowserGlass(LaunchpadWindow window) =>
        (GlassSurface)typeof(LaunchpadWindow).GetField("_glassSurface", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;

    [AvaloniaFact]
    public async Task AppBrowserDismissSuppressesGlassBeforeFirstFrameUntilReopen()
    {
        using var f = new Fixture();
        var window = f.Window;
        var glass = BrowserGlass(window);
        var finish = new TaskCompletionSource();
        bool? initialGlass = null;
        window.GenieTransition = (_, closing) =>
        {
            if (closing) initialGlass = glass.IsPresentationVisible;
            return finish.Task;
        };
        Assert.True(glass.IsPresentationVisible);
        window.Hide();
        Assert.False(initialGlass);
        Assert.True(window.IsVisible);
        window.Opacity = .45;
        window.Refresh();
        Settle(window);
        Assert.False(glass.IsPresentationVisible);
        window.Hide();
        finish.SetResult();
        await Task.Yield();
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.IsVisible);
        Assert.False(glass.IsPresentationVisible);
        Assert.Equal(1,window.Opacity);
        window.GenieTransition = null;
        window.OpenFor(window);
        Settle(window);
        Assert.True(glass.IsPresentationVisible);
        window.Hide();
        Assert.False(glass.IsPresentationVisible);
        window.Show();
        Assert.True(glass.IsPresentationVisible);
    }

    [AvaloniaFact]
    public async Task AppBrowserDismissFadesContentAndTintTogether()
    {
        using var f = new Fixture();
        var window = f.Window;
        var glass = BrowserGlass(window);
        var pane = window.FindControl<Grid>("DirectoryPane")!;
        var surface = window.FindControl<Border>("LaunchpadSurface")!;
        var animation = typeof(LaunchpadWindow).GetMethod("AnimateBrowserAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var frames = new List<(double Alpha, double Pane, bool Glass)>();
        window.PropertyChanged += (_, args) =>
        {
            if (args.Property == Visual.OpacityProperty && window.IsVisible)
                frames.Add((window.Opacity, pane.Opacity, glass.IsPresentationVisible));
        };
        window.GenieTransition = (w,closing) => (Task)animation.Invoke(w,new object[]{closing})!;
        window.Hide();
        for (int i=0; i<150 && window.IsVisible; i++) { await Task.Delay(10); Settle(window); }
        Assert.False(window.IsVisible);
        Assert.NotEmpty(frames);
        Assert.All(frames, frame =>
        {
            Assert.False(frame.Glass);
            Assert.Equal(1, frame.Pane);
        });
        Assert.True(frames.Last().Alpha < .05);
        Assert.Null(surface.RenderTransform);
        Assert.Equal(1, window.Opacity);
    }

    [AvaloniaFact]
    public async Task AppBrowserInterruptedOpenCannotFlashFullBrightness()
    {
        using var f = new Fixture();
        var window = f.Window;
        window.Hide();
        var finish = new TaskCompletionSource();
        double? closingOpacity = null;
        window.GenieTransition = (w,closing) =>
        {
            if (!closing) { w.Opacity = .32; return finish.Task; }
            closingOpacity = w.Opacity;
            return Task.CompletedTask;
        };
        window.OpenFor(window);
        window.Hide();
        Assert.False(BrowserGlass(window).IsPresentationVisible);
        finish.SetResult();
        await Task.Yield();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(.32,closingOpacity);
        Assert.False(window.IsVisible);
        Assert.Equal(1,window.Opacity);
    }

    [AvaloniaFact]
    public async Task AppBrowserSpringAndOutsideClickRestoreHiddenWindow()
    {
        using var f = new Fixture();
        var window = f.Window;
        var animation = typeof(LaunchpadWindow).GetMethod("AnimateBrowserAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var surface = window.FindControl<Border>("LaunchpadSurface")!;
        var pane = window.FindControl<Grid>("DirectoryPane")!;
        var content = window.FindControl<Grid>("LauncherContent")!;
        window.Hide();
        var transitions = new List<bool>();
        window.GenieTransition = (w, closing) =>
        {
            transitions.Add(closing);
            return (Task)animation.Invoke(w,new object[]{closing})!;
        };
        window.OpenFor(window);
        Assert.True(window.IsGenieTransitioning);
        Assert.True(Assert.IsType<Avalonia.Media.ScaleTransform>(surface.RenderTransform).ScaleX > 1);
        Assert.Equal(0, pane.Opacity);
        var outside = new Point(4,4);
        window.MouseDown(outside,MouseButton.Left);
        window.MouseUp(outside,MouseButton.Left);
        for(int i=0;i<150 && window.IsVisible;i++) { await Task.Delay(10); Settle(window); }
        Assert.Equal(new[] {false,true}, transitions);
        Assert.False(window.IsVisible);
        Assert.Null(surface.RenderTransform);
        Assert.Null(content.Effect);
        Assert.Equal(1,window.Opacity);
        Assert.Equal(1,pane.Opacity);
        Assert.Equal(0,f.Launcher.Launches);
    }

    private static void AssertBrowserMenu(ContextMenu menu)
    {
        Assert.Contains("aurora", menu.Classes);
        Assert.Equal(Avalonia.Styling.ThemeVariant.Light, menu.ActualThemeVariant);
        var background = Assert.IsAssignableFrom<Avalonia.Media.IGradientBrush>(menu.Background);
        Assert.All(background.GradientStops, stop => Assert.True(stop.Color.R > 220 && stop.Color.A < 255));
        Assert.True(Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(menu.Foreground).Color.R < 70);
        Assert.Same(menu.Background,menu.Resources["MenuFlyoutPresenterBackground"]);
    }

    [AvaloniaFact]
    public void AppBrowserSearchKeepsGlassAndOldIconSpaceWhenFocused()
    {
        using var f = new Fixture();
        var search = f.Window.FindControl<TextBox>("SearchBox")!;
        var surface = f.Window.FindControl<Border>("LaunchpadSurface")!;
        Assert.DoesNotContain(surface.GetVisualDescendants().OfType<PathIcon>(), c => c.Parent == search.Parent);
        Assert.InRange(search.TranslatePoint(default,surface)!.Value.X,55,57);
        Assert.Null(f.Window.FindControl<Button>("ScanButton"));
        void CheckGlass()
        {
            Settle(f.Window);
            Assert.Equal(new Thickness(0),search.BorderThickness);
            Assert.Null(search.FocusAdorner);
            var borders = search.GetVisualDescendants().OfType<Border>()
                .Where(b => b.Bounds.Width >= search.Bounds.Width-4 && b.Bounds.Height >= search.Bounds.Height-4).ToList();
            Assert.NotEmpty(borders);
            foreach(var b in borders)
            {
                Assert.True(b.Background is null or Avalonia.Media.ISolidColorBrush {Color.A:0}, $"Fill {b.Name} {b.Background}");
                Assert.True(b.BorderThickness == default || b.BorderBrush is null or Avalonia.Media.ISolidColorBrush {Color.A:0}, $"Edge {b.Name} {b.BorderBrush}");
            }
        }
        f.Window.FindControl<Button>("MoreButton")!.Focus(); CheckGlass();
        var point = Center(search,f.Window);
        f.Window.MouseMove(point); CheckGlass();
        f.Window.MouseDown(point,MouseButton.Left);f.Window.MouseUp(point,MouseButton.Left);
        Assert.True(search.IsFocused); CheckGlass();
        search.Text = "A"; CheckGlass();
        Assert.Single(f.Buttons());
    }

    [AvaloniaFact]
    public void AppBrowserOrdersFoldersThenDocumentsThenAppsWithoutChangingStorage()
    {
        using var f = new Fixture();
        var root = Path.Combine(Path.GetTempPath(),"cedro.browser."+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var entries = f.Repository.Model.Launchpad!.Entries;
            entries.Clear();
            entries.Add(new("app", @"D:\OwnedFixture\app.exe"));
            entries.Add(new("word", Path.Combine(root,"paper.docx")));
            entries.Add(new("module", WindowsModuleCatalog.EntryPath("trash")));
            entries.Add(new("folder",root));
            entries.Add(new("archive",Path.Combine(root,"abc.zip")));
            entries.Add(new("link", @"D:\OwnedFixture\link.lnk"));
            var stored = entries.ToArray();
            f.Window.Refresh(); Settle(f.Window);
            string[] Labels() => f.Buttons().Select(b => ((DockItemViewModel)b.DataContext!).Label).ToArray();
            Assert.Equal(new[]{"folder","word","archive","app","module","link"}, Labels());
            foreach (var control in new[]{"MoreButton","ViewButton","SortButton"})
            {
                var b=f.Window.FindControl<Button>(control)!;
                b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Settle(f.Window);
            }
            Assert.Equal(new[]{"folder","archive","word","app","link","module"}, Labels());
            Assert.Equal(stored,entries);
        }
        finally { Directory.Delete(root); }
    }

    private sealed class Fixture : IDisposable
    {
        public Repository Repository { get; } = new();
        public LaunchRecorder Launcher { get; } = new();
        public DockService Dock { get; }
        public AppServices Services { get; }
        public LaunchpadWindow Window { get; }
        public Fixture(DesktopEntryDeletionService? deletion=null)
        {
            Dock = new DockService(Repository);
            var services = new AppServices(Dock, new DockAppearanceService(Dock), new DockPositioningService(Dock),
                new DockItemActionService(Launcher, Launcher, Launcher), new WindowPreviewService(new NoWindows()),
                new NoIcons(), new LocalizationService(Dock));
            Services = services;
            Window = new LaunchpadWindow(services,deletion);
            Window.Show();
            Window.Refresh();
            Settle(Window);
        }
        public Button[] Buttons() => Window.FindControl<ItemsControl>("EntryGrid")!
            .GetVisualDescendants().OfType<Button>().Where(button => button.DataContext is DockItemViewModel).ToArray();
        public void Dispose() => Window.Close();
    }
    private sealed class Repository : IDockRepository
    {
        public DockModel Model { get; } = new()
        {
            Language = SupportedLanguage.ZH_CN,
            Items = new(){new DockSettingsItemModel()},
            Launchpad = new LaunchpadModel
            {
                Migrated = true,
                Entries = new()
                {
                    new DockFolderItemModel("A", @"D:\OwnedFixture\a.lnk") { ApplicationPath = @"D:\OwnedFixture\old.exe" },
                    new DockFolderItemModel("B", @"D:\OwnedFixture\b.lnk")
                }
            }
        };
        public DockModel Load() => Model;
        public bool Fail;
        public void Save(DockModel model) { if(Fail)throw new IOException("Owned fixture save failure"); }
    }
    private sealed class LaunchRecorder : IProgramLauncher, IFolderLauncher, IWindowsModuleLauncher
    {
        public int Launches { get; private set; }
        public bool Launch(string path, string label) { Launches++; return true; }
        void IFolderLauncher.Launch(string path, string label) => Launches++;
        void IWindowsModuleLauncher.Launch(string path, string label) => Launches++;
    }
    private sealed class NoWindows : IWindowQueryGateway
    {
        public List<WindowInfo> FindOpenWindows(string? path) => new();
        public List<RunningWindowInfo> FindTaskbarWindows() => new();
        public void Activate(WindowInfo window) { }
        public void Close(WindowInfo window) { }
    }
    private sealed class NoIcons : IIconGateway
    {
        public string? ResolveProgramIcon(string path) => null;
        public string? ResolveFolderIcon(string path) => null;
        public void CacheProgramIcon(string path) { }
        public void CacheFolderIcon(string path) { }
    }
}
