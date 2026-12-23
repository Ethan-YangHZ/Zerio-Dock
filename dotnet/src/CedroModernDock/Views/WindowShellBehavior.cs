using Avalonia.Controls;
using CedroModernDock.Infrastructure.Windows.Native;

namespace CedroModernDock.Views;

internal static class WindowShellBehavior
{
    public static void ExcludeFromTaskSwitcher(this Window window)
    {
        window.ShowInTaskbar = false;
        if (window.TryGetPlatformHandle() is not { HandleDescriptor: "HWND" } handle) return;
        var behavior = new TaskSwitcherWindowBehavior(handle.Handle);
        window.Closed += (_, _) => behavior.Dispose();
    }
}
