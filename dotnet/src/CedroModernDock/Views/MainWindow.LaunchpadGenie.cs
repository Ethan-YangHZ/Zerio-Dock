using Avalonia.Controls;
using Avalonia.VisualTree;
using CedroModernDock.Core.Models;
using CedroModernDock.ViewModels;
using Identity = CedroModernDock.Core.Application.ApplicationIdentity;

namespace CedroModernDock.Views;

public partial class MainWindow
{
    private Task AnimateBrowserAsync(LaunchpadWindow window, bool closing) =>
        _systemReduceMotion || _dockClosed || window.TryGetPlatformHandle()?.HandleDescriptor != "HWND"
            ? Task.CompletedTask : window.AnimateBrowserAsync(closing);

    private async void BounceBrowserItem(DockItem item)
    {
        string? exe = Identity.Executable(item);
        // A new running-app tile can arrive after the process was started.
        for (int attempt = 0; attempt < 12 && !_dockClosed && !_systemReduceMotion; attempt++)
        {
            var button = this.GetVisualDescendants().OfType<Button>().FirstOrDefault(b =>
                b.IsEffectivelyVisible && b.DataContext switch
                {
                    DockItemViewModel vm => Identity.Matches(item.Path, vm.Item.Path) ||
                        Identity.Matches(exe, Identity.Executable(vm.Item)),
                    RunningAppViewModel running => Identity.Matches(exe, running.ExecutablePath),
                    _ => false
                });
            if (button != null && ClickBounceAllowed)
            {
                BeginClickBounce(button);
                return;
            }
            if (exe == null) break;
            await Task.Delay(100);
        }
    }
}
