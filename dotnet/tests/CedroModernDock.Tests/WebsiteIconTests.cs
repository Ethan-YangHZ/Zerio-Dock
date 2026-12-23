using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Headless;
using Avalonia;
using Avalonia.Interactivity;
using CedroModernDock.Core.Application;
using CedroModernDock.Infrastructure.Windows.Persistence;
using CedroModernDock.Views;
namespace CedroModernDock.Tests;
public class WebsiteIconTests
{
    [AvaloniaFact] public void AddDialogRendersPreviewAndKeepsSaveButtonWithinTheWindow()
    {
        using var f=new Fixture();var window=f.Open();window.Show();window.SelectIconFile(f.Source);window.UpdateLayout();
        var add=window.FindControl<Button>("AddWebsiteButton")!;
        var point=add.TranslatePoint(default,window);Assert.NotNull(point);Assert.True(point.Value.Y+add.Bounds.Height<=window.ClientSize.Height);
        using var frame=window.CaptureRenderedFrame();Assert.NotNull(frame);
        if(Environment.GetEnvironmentVariable("ZERIO_WEBSITE_REVIEW") is {} output)frame.Save(output);
        window.Close();
    }
    [AvaloniaTheory]
    [InlineData("jpg")]
    [InlineData("ico")]
    public void SupportsJpegAndPngBackedWindowsIcons(string extension)
    {
        using var f=new Fixture();string path=Path.Combine(f.Root,"image."+extension);
        if(extension=="jpg")
        {using var image=new SkiaSharp.SKBitmap(16,16);using var data=image.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg,90);File.WriteAllBytes(path,data.ToArray());}
        else
        {var png=File.ReadAllBytes(f.Source);using var stream=File.Create(path);using var writer=new BinaryWriter(stream);writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)1);writer.Write(new byte[]{16,16,0,0});writer.Write((ushort)1);writer.Write((ushort)32);writer.Write(png.Length);writer.Write(22);writer.Write(png);}
        Assert.True(f.Open().SelectIconFile(path));
    }
    [AvaloniaFact]
    public void FailedConfigSaveRemovesOnlyTheNewIconCopy()
    {
        using var f=new Fixture();var repository=new FailingRepository();var service=new LaunchpadService(new DockService(repository));
        var window=new AddWebsiteWindow(service,f.IconDirectory);window.SelectIconFile(f.Source);
        window.FindControl<TextBox>("WebsiteAddress")!.Text="https://example.com";
        window.FindControl<Button>("AddWebsiteButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Empty(service.Model.Entries);Assert.Empty(Directory.GetFiles(f.IconDirectory));Assert.True(File.Exists(f.Source));window.Close();
    }
    private sealed class FailingRepository:CedroModernDock.Core.Domain.IDockRepository
    {
        private readonly CedroModernDock.Core.Models.DockModel _model=new();
        public CedroModernDock.Core.Models.DockModel Load()=>_model;
        public void Save(CedroModernDock.Core.Models.DockModel model)=>throw new IOException("test save failure");
    }
    [AvaloniaFact] public void SelectedIconIsStoredAndSurvivesSourceDeletionAndPinning()
    {
        using var f=new Fixture();var window=f.Open();window.FindControl<TextBox>("WebsiteName")!.Text="Example";window.FindControl<TextBox>("WebsiteAddress")!.Text="https://example.com/path";
        Assert.True(window.SelectIconFile(f.Source));Assert.NotNull(window.FindControl<Image>("WebsiteIconPreview")!.Source);
        window.FindControl<Button>("AddWebsiteButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var item=Assert.Single(f.Repository.Load().Launchpad!.Entries);Assert.Equal("https://example.com/path",item.Path);Assert.NotEqual(f.Source,item.CustomIconPath);Assert.True(File.Exists(item.CustomIconPath));
        File.Delete(f.Source);Assert.True(File.Exists(item.CustomIconPath));
        var dock=new DockService(f.Repository);new DockPinningService(dock).PinLaunchpadEntry(dock.GetDock().Launchpad!.Entries.Single(),0);
        Assert.Equal(item.CustomIconPath,Assert.IsType<CedroModernDock.Core.Models.DockFolderItemModel>(Assert.Single(f.Repository.Load().Items)).CustomIconPath);
    }
    [AvaloniaFact] public void InvalidSelectionAndUrlDoNotPersistAnything()
    {
        using var f=new Fixture();var window=f.Open();Assert.True(window.SelectIconFile(f.Source));var preview=window.FindControl<Image>("WebsiteIconPreview")!.Source;
        string bad=Path.Combine(f.Root,"bad.png");File.WriteAllText(bad,"not an image");Assert.False(window.SelectIconFile(bad));Assert.Same(preview,window.FindControl<Image>("WebsiteIconPreview")!.Source);
        window.FindControl<TextBox>("WebsiteAddress")!.Text="file:///C:/test";window.FindControl<Button>("AddWebsiteButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Empty(f.Service.Model.Entries);Assert.False(Directory.Exists(f.IconDirectory));window.Close();
    }
    [AvaloniaFact] public void ClearingSelectionKeepsTheDefaultIcon()
    {
        using var f=new Fixture();var window=f.Open();window.SelectIconFile(f.Source);window.FindControl<Button>("ClearWebsiteIconButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.FindControl<TextBox>("WebsiteAddress")!.Text="https://example.org";window.FindControl<Button>("AddWebsiteButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var item=Assert.Single(f.Repository.Load().Launchpad!.Entries);Assert.Null(item.CustomIconPath);Assert.Equal("example.org",item.Label);Assert.False(Directory.Exists(f.IconDirectory));
    }
    private sealed class Fixture:IDisposable
    {
        public string Root=Path.Combine(Path.GetTempPath(),"ZerioWebsite",Guid.NewGuid().ToString("N"));public string Source=>Path.Combine(Root,"source.png");public string IconDirectory=>Path.Combine(Root,"icons");
        public JsonDockRepository Repository;public LaunchpadService Service;
        public Fixture(){Directory.CreateDirectory(Root);using(var image=new SkiaSharp.SKBitmap(16,16)){image.Erase(SkiaSharp.SKColors.CornflowerBlue);using var data=image.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);File.WriteAllBytes(Source,data.ToArray());}Repository=new(Path.Combine(Root,"config.json"));Repository.SaveChecked(new());Service=new(new DockService(Repository));}
        private AddWebsiteWindow? _window;
        public AddWebsiteWindow Open()=>_window=new AddWebsiteWindow(Service,IconDirectory);
        public void Dispose(){_window?.Close();Directory.Delete(Root,true);}
    }
}
