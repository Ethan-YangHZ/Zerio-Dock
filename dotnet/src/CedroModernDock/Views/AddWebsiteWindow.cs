using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CedroModernDock.Core.Application;
using CedroModernDock.ViewModels;
namespace CedroModernDock.Views;

public sealed class AddWebsiteWindow:Window
{
    private readonly LaunchpadService _launchpad;
    private readonly string? _iconDirectory;
    private readonly TextBox _name=new(){Name="WebsiteName",Watermark="名称（可选）"};
    private readonly TextBox _address=new(){Name="WebsiteAddress",Watermark="https://example.com"};
    private readonly TextBlock _hint=new(){Text="仅支持 http / https 网址",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightSteelBlue};
    private readonly Image _image=new(){Name="WebsiteIconPreview",Width=56,Height=56,Stretch=Stretch.Uniform};
    private readonly TextBlock _default=new(){Text="🌐",FontSize=36,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    private Bitmap? _preview;
    public AddWebsiteWindow(LaunchpadService launchpad,string? iconDirectory=null)
    {
        _launchpad=launchpad;_iconDirectory=iconDirectory;
        Title="添加网址";Width=460;Height=390;CanResize=false;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        RequestedThemeVariant=Avalonia.Styling.ThemeVariant.Dark;Background=new SolidColorBrush(Color.Parse("#1F2D43"));
        var choose=new Button{Name="ChooseWebsiteIconButton",Content="选择图标…"};choose.Click+=async(_,_)=>await ChooseIcon();
        var clear=new Button{Name="ClearWebsiteIconButton",Content="使用默认图标"};clear.Click+=(_,_)=>{_image.Source=null;_preview?.Dispose();_preview=null;_default.IsVisible=true;_hint.Text="仅支持 http / https 网址";};
        var iconGrid=new Grid{ColumnDefinitions=new("76,*"),ColumnSpacing=14};
        iconGrid.Children.Add(new Border{Width=72,Height=72,CornerRadius=new(12),Background=new SolidColorBrush(Color.Parse("#304564")),Child=new Grid{Children={_default,_image}}});
        var actions=new StackPanel{Spacing=8,Children={choose,clear}};Grid.SetColumn(actions,1);iconGrid.Children.Add(actions);
        var add=new Button{Name="AddWebsiteButton",Content="添加",HorizontalAlignment=HorizontalAlignment.Right};add.Click+=(_,_)=>AddWebsite();
        Content=new StackPanel{Margin=new(24),Spacing=14,Children={_name,_address,iconGrid,_hint,add}};
        var names=new NameScope();NameScope.SetNameScope(this,names);
        foreach(var control in new Control[]{_name,_address,_image,choose,clear,add})names.Register(control.Name!,control);
    }
    public bool SelectIconFile(string path)
    {
        try{var next=WebsiteIconStore.LoadPreview(path);_image.Source=next;_preview?.Dispose();_preview=next;_default.IsVisible=false;_hint.Text="图标将保存副本，原图片移动后仍可使用。";return true;}
        catch(Exception){_hint.Text="无法读取图标，请选择有效的 PNG、JPG 或 ICO 图片（不超过 16 MB）。";return false;}
    }
    private async Task ChooseIcon()
    {
        try
        {
            var selected=await StorageProvider.OpenFilePickerAsync(new(){Title="选择网址图标",AllowMultiple=false,FileTypeFilter=new[]{new FilePickerFileType("图标图片"){Patterns=new[]{"*.png","*.jpg","*.jpeg","*.ico"}}}});
            if(selected.FirstOrDefault()?.TryGetLocalPath() is {} path)SelectIconFile(path);
        }
        catch(Exception){_hint.Text="无法打开图标选择窗口，请重试。";}
    }
    private void AddWebsite()
    {
        if(!Uri.TryCreate(_address.Text,UriKind.Absolute,out var uri)||uri.Scheme is not ("http" or "https")){_hint.Text="请输入有效的 http / https 网址";return;}
        string? saved=null;
        try
        {
            if(_preview!=null)saved=WebsiteIconStore.Save(_preview,_iconDirectory);
            if(!_launchpad.Add(string.IsNullOrWhiteSpace(_name.Text)?uri.Host:_name.Text,uri.AbsoluteUri,customIconPath:saved))
            {if(saved!=null)File.Delete(saved);_hint.Text="该网址已在启动台中。";return;}
            Close();
        }
        catch(Exception){if(saved!=null&&File.Exists(saved))File.Delete(saved);_hint.Text="添加失败，请检查配置目录是否可写后重试。";}
    }
    protected override void OnClosed(EventArgs e){_image.Source=null;_preview?.Dispose();_preview=null;base.OnClosed(e);}
}
