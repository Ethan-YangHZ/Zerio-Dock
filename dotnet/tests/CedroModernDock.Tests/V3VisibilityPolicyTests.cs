using System.Text.Json;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Persistence;
namespace CedroModernDock.Tests;
public class V3VisibilityPolicyTests
{
    [Theory]
    [InlineData(DockDisplayMode.AlwaysVisible,false,false,false)]
    [InlineData(DockDisplayMode.AlwaysVisible,true,false,false)]
    [InlineData(DockDisplayMode.AutoHide,false,false,false)]
    [InlineData(DockDisplayMode.AutoHide,true,false,true)]
    [InlineData(DockDisplayMode.AutoHide,true,true,false)]
    [InlineData(DockDisplayMode.Intelligent,false,false,false)]
    [InlineData(DockDisplayMode.Intelligent,true,false,true)]
    [InlineData(DockDisplayMode.Intelligent,true,true,false)]
    public void DesktopForegroundAndInteractionLockDecideVisibility(DockDisplayMode mode,bool app,bool busy,bool hide)
        =>Assert.Equal(hide,DockVisibilityPolicy.ShouldHide(new(){DisplayMode=mode},app,busy));
    [Fact]public void LegacyEnabledConfigurationKeepsAutoHideAndNewSettingsPersist()
    {
        Assert.Equal(DockDisplayMode.Intelligent,JsonSerializer.Deserialize<DockAutoHideModel>("{\"Enabled\":true}")!.EffectiveMode);
        Assert.Equal(DockDisplayMode.AlwaysVisible,new DockAutoHideModel().EffectiveMode);
        var root=Path.Combine(Path.GetTempPath(),"v3-display-"+Guid.NewGuid().ToString("N"));
        var repository=new JsonDockRepository(Path.Combine(root,"config.json"));
        repository.SaveChecked(new(){BottomFlush=true,AutoHide=new(){Enabled=true,DisplayMode=DockDisplayMode.Intelligent,HideDelay=650},Items=new(){new DockSettingsItemModel()}});
        var stored=repository.Load();Assert.True(stored.BottomFlush);Assert.Equal(DockDisplayMode.Intelligent,stored.AutoHide!.EffectiveMode);Assert.Equal(300,stored.AutoHide.HideDelay);Assert.Single(stored.Items);
    }
}