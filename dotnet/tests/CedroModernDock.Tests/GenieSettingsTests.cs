using System.Text.Json;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Persistence;
namespace CedroModernDock.Tests;
public class GenieSettingsTests
{
    [Fact] public void LegacyConfigurationKeepsTheCurrentGenieEffectEnabled()
    {
        Assert.Equal(500,JsonSerializer.Deserialize<DockModel>("{}")!.EffectiveAuroraOptions.GenieMilliseconds);
    }
    [Fact] public void LegacyAnimationAndPresentationOverridesCannotDisableGenie()
    {
        var root=Path.Combine(Path.GetTempPath(),"NexusGenieSettings",Guid.NewGuid().ToString("N"));
        try
        {
            var repository=new JsonDockRepository(Path.Combine(root,"config.json"));
            Directory.CreateDirectory(root);
            var path = Path.Combine(root,"config.json");
            File.WriteAllText(path, """
                {"genieAnimationEnabled":false,"useSystemMinimizeAnimation":true,"positioningMode":1,
                 "bottomFlush":false,"language":0,"minimizeIntoAppIcon":true,
                 "auroraOptions":{"hoverLabelsEnabled":false,"runningIndicatorsEnabled":false,
                     "iconSize":35,"gap":10,"bounceMilliseconds":222,"bounceHeight":5,
                     "genieMilliseconds":850,"bend":50,"labelSize":16,"menuSize":19,
                     "lens":10,"transparency":20,"reflow":500,"radius":15,"hoverDelayMilliseconds":0}}
                """);
            var model = repository.Load();
            Assert.True(model.BottomFlush);
            Assert.Equal(DockPositioningMode.STATIC,model.PositioningMode);
            Assert.True(model.MinimizeIntoAppIcon);
            var a = model.EffectiveAuroraOptions;
            Assert.Equal((35,10),(a.IconSize,a.Gap));
            Assert.True(a.RunningIndicatorsEnabled && a.HoverLabelsEnabled);
            Assert.Equal((80,100,20,220),(a.Transparency,a.Lens,a.Radius,a.Reflow));
            Assert.Equal((90,13,14),(a.HoverDelayMilliseconds,a.LabelSize,a.MenuSize));
            Assert.Equal((700,75,500,100),(a.BounceMilliseconds,a.BounceHeight,a.GenieMilliseconds,a.Bend));
            repository.SaveChecked(model);
            var saved = File.ReadAllText(path);
            Assert.DoesNotContain("genieAnimationEnabled",saved);
            Assert.DoesNotContain("useSystemMinimizeAnimation",saved);
            Assert.Equal(a,repository.Load().EffectiveAuroraOptions);
        }
        finally{if(Directory.Exists(root))Directory.Delete(root,true);}
    }
}