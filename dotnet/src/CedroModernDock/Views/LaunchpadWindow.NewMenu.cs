using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using CedroModernDock.Infrastructure.Windows.Native;

namespace CedroModernDock.Views;
public partial class LaunchpadWindow
{
    private ContextMenu? _newMenu;
    private int MenuFontSize => _services?.DockService.GetDock().EffectiveAuroraOptions.MenuSize ?? 14;

    private ContextMenu BrowserMenu(params Control[] entries) => CreateBrowserMenu(MenuFontSize, entries);

    private static ContextMenu CreateBrowserMenu(int fontSize, Control[] entries)
    {
        var menu = MainWindow.CreateDockMenu(entries);
        MainWindow.ApplyAuroraMenuStyle(menu, fontSize, launchpad: true);
        return menu;
    }

    private void ShowThemedNewMenu(IntPtr owner,string directory,int x,int y)
    {
        var session=WindowsNewMenu.Open(owner,directory);
        var menu=CreateSystemNewMenu(session.Entries,id=>
        {
            try{session.Execute(id);_icons?.RefreshDesktopEntries();Refresh();Changed?.Invoke();}
            catch(Exception error){ActionStatus.Text="无法新建："+error.Message;ActionStatus.IsVisible=true;}
        }, MenuFontSize);
        _newMenu=menu;
        menu.Placement=PlacementMode.Bottom;
        menu.Closed+=(_,_)=>Dispatcher.UIThread.Post(()=>
        {
            session.Dispose();
            if(ReferenceEquals(_newMenu,menu)){_newMenu=null;_adding=false;ResumeOutsideDismiss();}
        });
        try{menu.Open(NewButton);}
        catch{_newMenu=null;session.Dispose();throw;}
    }
    public static ContextMenu CreateSystemNewMenu(IReadOnlyList<WindowsNewMenu.Entry> entries,Action<uint> execute, int fontSize = 14)
    {
        Control Build(WindowsNewMenu.Entry entry)
        {
            if(entry.Separator)return new Separator();
            var item=new MenuItem{Header=entry.Label,IsEnabled=entry.Enabled};
            if(entry.Children.Count>0)item.ItemsSource=entry.Children.Select(Build).ToArray();
            else item.Click+=(_,_)=>execute(entry.Command);
            return item;
        }
        return CreateBrowserMenu(fontSize, entries.Select(Build).ToArray());
    }
}
