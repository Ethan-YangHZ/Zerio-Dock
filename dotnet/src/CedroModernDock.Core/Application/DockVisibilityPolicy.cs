using CedroModernDock.Core.Models;
namespace CedroModernDock.Core.Application;
public static class DockVisibilityPolicy
{
    public static bool ShouldHide(DockAutoHideModel options,bool ordinaryApplication,bool interactionBusy)
        =>!interactionBusy && options.EffectiveMode switch {
            DockDisplayMode.AutoHide=>true,
            DockDisplayMode.Intelligent=>ordinaryApplication,
            _=>false
        };
}