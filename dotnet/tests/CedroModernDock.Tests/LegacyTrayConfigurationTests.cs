using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Persistence;
namespace CedroModernDock.Tests;
public class LegacyTrayConfigurationTests
{
    [Fact]
    public void RemovedTrayConfigurationRoundTripsWithoutEnablingDesktopSync()
    {
        var repository=new JsonDockRepository(Path.Combine(Path.GetTempPath(),"CedroV2Tests",Guid.NewGuid().ToString("N"),"config.json"));
        var dock=new DockModel { Items=new() {new DockSettingsItemModel()} }; repository.SaveChecked(dock);
        var loaded=repository.Load(); Assert.Null(loaded.TrayDock); Assert.False(loaded.DesktopSyncEnabled);
        dock.TrayDock=new TrayDockModel { Enabled=true,PositionMode=TrayPositionMode.Free,PositionX=213,PositionY=450,Corner=TrayCorner.TopLeft,AutoHide=true,IconSize=28,Opacity=0.7 };
        repository.SaveChecked(dock); var tray=repository.Load().TrayDock!;
        Assert.True(tray.Enabled); Assert.True(tray.AutoHide); Assert.Equal(213,tray.PositionX); Assert.Equal(450,tray.PositionY); Assert.Equal(28,tray.IconSize); Assert.Equal(.7,tray.Opacity);
    }
}