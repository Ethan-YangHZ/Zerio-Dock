using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using CedroModernDock.Infrastructure.Windows.Adapters;
namespace CedroModernDock.Views;
public partial class MainWindow
{
    private async Task ConfirmEndApplicationAsync(string executable,string label,IReadOnlyList<ApplicationProcessCandidate> candidates)
    {
        if(_dockClosed||candidates.Count==0)return;
        var confirm=new Button{Content="结束进程",Background=new SolidColorBrush(Color.Parse("#A53342")),Foreground=Brushes.White};
        var cancel=new Button{Content="取消"};
        var dialog=new Window{Title="关闭后台进程",Width=470,SizeToContent=SizeToContent.Height,CanResize=false,RequestedThemeVariant=ThemeVariant.Dark,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        dialog.Content=new StackPanel{Margin=new Thickness(24),Spacing=16,Children={new TextBlock{Text=$"结束 {label} 的 {candidates.Count} 个进程？",FontSize=18},new TextBlock{Text="未保存的内容可能丢失。只结束该应用已确认的进程，不结束其他应用。",TextWrapping=TextWrapping.Wrap},new TextBlock{Text=executable,TextWrapping=TextWrapping.Wrap,FontSize=12},new StackPanel{Orientation=Avalonia.Layout.Orientation.Horizontal,Spacing=12,HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Right,Children={cancel,confirm}}}};
        cancel.Click+=(_,_)=>dialog.Close(false);confirm.Click+=(_,_)=>dialog.Close(true);
        dialog.KeyDown+=(_,e)=>{if(e.Key==Avalonia.Input.Key.Escape)dialog.Close(false);};
        if(await dialog.ShowDialog<bool>(this)!=true)return;
        var result=await ApplicationProcessControl.EndAsync(executable,candidates);
        UpdateStatus($"已结束 {result.Ended} 个进程；已退出或无法操作 {result.Unavailable} 个。");
        if(DataContext is ViewModels.MainWindowViewModel vm)vm.RequestRunningApplicationsRefresh();
    }
}
