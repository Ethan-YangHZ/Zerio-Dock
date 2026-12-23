using System.Text.Json;
using CedroModernDock.Core.Models;
namespace CedroModernDock.Tests;
public sealed class LaunchpadPresentationSettingsTests
{
 [Fact] public void OldThemeFlagsCannotSelectAnotherTheme()
 {
  var model=JsonSerializer.Deserialize<DockModel>("{\"launchpadLensTheme\":true,\"launchpadFrostedBackground\":false,\"frostedGlassTheme\":false,\"launchpadSpringAnimation\":false}")!;
  var saved=JsonSerializer.Serialize(model);
  Assert.DoesNotContain("launchpadLensTheme",saved);Assert.DoesNotContain("frostedGlassTheme",saved);Assert.DoesNotContain("launchpadSpringAnimation",saved,StringComparison.OrdinalIgnoreCase);
 }
}
