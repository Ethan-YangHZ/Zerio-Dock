using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Adapters;
namespace CedroModernDock.Views;

public partial class LaunchpadWindow
{
    private TextBox? _renameEditor;
    private TextBlock? _renameCaption;
    private Grid? _renameHost;
    private Button? _renameButton;
    private object? _renameToolTip;
    private DockFolderItemModel? _renameItem;
    private string? _renameSourcePath;
    private void BeginRenameEntry(DockFolderItemModel item,Button button)
    {
        if(_adding||!FinishRename(true))return;
        var host=button.GetVisualDescendants().OfType<Grid>().FirstOrDefault(g=>g.Name=="EntryCaption");
        var caption=host?.Children.OfType<TextBlock>().FirstOrDefault();if(host==null||caption==null)return;
        var renamer=new DesktopEntryRenameService(_launchpad!);string? path=renamer.ResolvePath(item);
        string extension=path!=null&&File.Exists(path)?Path.GetExtension(path):"";
        bool file=extension.Length>0&&!extension.Equals(".lnk",StringComparison.OrdinalIgnoreCase)&&!extension.Equals(".url",StringComparison.OrdinalIgnoreCase);
        string text=file?Path.GetFileName(path!):renamer.EditableName(item);
        _renameItem=item;_renameSourcePath=item.Path;_renameHost=host;_renameCaption=caption;
        _renameEditor=new TextBox{Name="EntryRenameInput",Text=text,MaxLength=255,MinHeight=0,Padding=new(3,2),FontSize=14,
            TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Top,Background=Brushes.White,Foreground=Brushes.Black,
            BorderBrush=new SolidColorBrush(Color.Parse("#4198EB")),BorderThickness=new(1),CornerRadius=new(2)};
        var editor=_renameEditor;editor.Classes.Add("entryRename");caption.Opacity=0;host.Children.Add(editor);
        _renameButton=button;_renameToolTip=button.GetValue(ToolTip.TipProperty);ToolTip.SetIsOpen(button,false);button.SetCurrentValue(ToolTip.TipProperty,null);
        editor.KeyDown+=(_,e)=>{
            if(e.Key==Key.Enter){e.Handled=true;FinishRename(true);}
            else if(e.Key==Key.Escape){e.Handled=true;FinishRename(false);}
        };
        editor.LostFocus+=(_,_)=>{if(ReferenceEquals(_renameEditor,editor)&&IsVisible)FinishRename(true);};
        Dispatcher.UIThread.Post(()=>{if(!ReferenceEquals(_renameEditor,editor))return;editor.Focus();editor.SelectionStart=0;editor.SelectionEnd=file?text.Length-extension.Length:text.Length;});
    }
    private bool FinishRename(bool save,bool refresh=true)
    {
        var editor=_renameEditor;var item=_renameItem;if(editor==null||item==null)return true;
        bool changed=false;Exception? failure=null;
        if(save)
        {
            try{changed=new DesktopEntryRenameService(_launchpad!).Rename(item,editor.Text??"");}
            catch(Exception error){failure=error;}
        }
        _renameEditor=null;_renameItem=null;_renameSourcePath=null;ToolTip.SetIsOpen(editor,false);
        _renameButton?.SetCurrentValue(ToolTip.TipProperty,_renameToolTip);_renameButton=null;_renameToolTip=null;
        _renameHost?.Children.Remove(editor);if(_renameCaption!=null)_renameCaption.Opacity=1;_renameHost=null;_renameCaption=null;
        if(refresh)Refresh();if(changed)Changed?.Invoke();
        if(failure!=null){_ = ShowRenameFailureAsync(failure.Message);return false;}
        return true;
    }
    private async Task ShowRenameFailureAsync(string message)
    {
        if(_outsideClosed||!IsVisible)return;
        _adding=true;
        var dialog=new Window{Title="重命名失败",Width=440,SizeToContent=SizeToContent.Height,CanResize=false,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,RequestedThemeVariant=Avalonia.Styling.ThemeVariant.Dark,
            Background=new SolidColorBrush(Color.Parse("#1F2D43")),Icon=Icon,Topmost=Topmost};
        var confirm=new Button{Content="确定",IsDefault=true,IsCancel=true,HorizontalAlignment=HorizontalAlignment.Right};
        confirm.Click+=(_,_)=>dialog.Close();
        dialog.KeyDown+=(_,e)=>{if(e.Key==Key.Escape){e.Handled=true;dialog.Close();}};
        dialog.Content=new StackPanel{Margin=new(24),Spacing=16,Children={
            new TextBlock{Text="无法重命名，已保留原名称。",FontSize=18,Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=message,Foreground=Brushes.LightSteelBlue,TextWrapping=TextWrapping.Wrap},confirm}};
        try{await dialog.ShowDialog(this);}
        catch(Exception error){System.Diagnostics.Debug.WriteLine(error);ActionStatus.Text="重命名失败："+message;}
        finally{_adding=false;}
    }
    private static bool IsRenameInput(Visual? visual)=>visual is TextBox||visual?.FindAncestorOfType<TextBox>()!=null;
}
