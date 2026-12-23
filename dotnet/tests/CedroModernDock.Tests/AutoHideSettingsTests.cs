using System.Text.Json;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Persistence;
namespace CedroModernDock.Tests;
public class AutoHideSettingsTests
{
    [Fact]public void LegacyConfigDefaultsFullscreenDelayAndCustomDelaySurvivesSerialization()
    {
        var legacy=JsonSerializer.Deserialize<DockAutoHideModel>("{\"ShowDelay\":350}")!;
        Assert.Equal(1000,legacy.FullscreenShowDelay);legacy.FullscreenShowDelay=1800;
        var restored=JsonSerializer.Deserialize<DockAutoHideModel>(JsonSerializer.Serialize(legacy))!;
        Assert.Equal(1800,restored.FullscreenShowDelay);Assert.Equal(350,restored.ShowDelay);
    }
    [Fact]public void FreshConfigEnablesHideWaveAnimationsAndWholeEdge()
    {
        var path=Path.Combine(Path.GetTempPath(),"cedro-settings-defaults-"+Guid.NewGuid().ToString("N"),"config.json");
        var repo=new JsonDockRepository(path); var dock=repo.Load();
        Assert.True(dock.AutoHide!.IsActive); Assert.True(dock.AutoHide.AnimationsEnabled); Assert.True(dock.AutoHide.WholeEdge); Assert.True(dock.EffectiveAuroraOptions.MagnificationEnabled);
        Directory.Delete(Path.GetDirectoryName(path)!,true);
    }
    [Fact]public void FreshParametersUseRecommendedIndependentTimings()
    {
        var settings=new DockAutoHideModel();Assert.Equal(120,settings.ShowDelay);Assert.Equal(250,settings.HideDelay);
        Assert.Equal(220,settings.EffectiveShowDuration);Assert.Equal(200,settings.EffectiveHideDuration);Assert.True(settings.AnimationsEnabled);
    }
    [Theory][InlineData(0,100)][InlineData(1,250)][InlineData(2,320)]
    public void ExistingTimingAndDisplayModeAreNotOverwritten(int speed,int duration)
    {
        var settings=JsonSerializer.Deserialize<DockAutoHideModel>($"{{\"Enabled\":true,\"AnimationSpeed\":{speed},\"ShowDelay\":350,\"HideDelay\":1700}}")!;
        Assert.Equal(DockDisplayMode.Intelligent,settings.EffectiveMode);Assert.Equal(350,settings.ShowDelay);Assert.Equal(1700,settings.HideDelay);
        Assert.Equal(duration,settings.EffectiveShowDuration);Assert.Equal(duration,settings.EffectiveHideDuration);
    }
    [Fact]
    public void LegacyConfigUsesFixedSettingsAndPreservesUnrelatedPreferences()
    {
        var root = Path.Combine(Path.GetTempPath(), "CedroAutoHideOptions", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string path = Path.Combine(root, "config.json");
            File.WriteAllText(path, """
                {
                  "showUnpinnedRunningApps": false,
                  "verticalDock": true,
                  "minimizeToApplicationIcon": true,
                  "genieDuration": 1200,
                  "genieAnimationEnabled": false,
                  "tintIcons": true,
                  "iconsSize": 53,
                  "autoHide": {
                    "enabled": true, "showDelay": 150, "hideDelay": 600,
                    "showDuration": 270, "hideDuration": 160, "animationsEnabled": false
                  }
                }
                """);
            var repository = new JsonDockRepository(path);
            var dock = repository.Load();
            var settings = dock.AutoHide!;
            Assert.True(settings.IsActive);
            Assert.True(settings.AnimationsEnabled);
            Assert.True(settings.WholeEdge);
            Assert.Equal(0, settings.ShowDelay);
            Assert.Equal(300, settings.HideDelay);
            Assert.Equal(300, settings.EffectiveShowDuration);
            Assert.Equal(300, settings.EffectiveHideDuration);
            Assert.Equal(400, settings.FullscreenShowDelay);
            Assert.Equal(50, settings.RevealHeight);
            Assert.False(dock.VerticalDock);
            Assert.Equal(500, dock.EffectiveAuroraOptions.GenieMilliseconds);
            Assert.Equal(53, dock.IconsSize);
            var saved = File.ReadAllText(path);
            foreach (var key in new[] { "showUnpinnedRunningApps", "verticalDock", "minimizeToApplicationIcon", "genieDuration", "tintIcons" })
                Assert.DoesNotContain($"\"{key}\"", saved);
            Assert.Equal(53, new JsonDockRepository(path).Load().IconsSize);
            Assert.Equal(saved, File.ReadAllText(path));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
