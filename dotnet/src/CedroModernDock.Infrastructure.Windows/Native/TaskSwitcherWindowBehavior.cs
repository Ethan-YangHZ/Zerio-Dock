using System.Runtime.InteropServices;

namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>Excludes an auxiliary window without changing focus, ownership or z-order.</summary>
public sealed class TaskSwitcherWindowBehavior : IDisposable
{
    private readonly IntPtr _window;
    private readonly SubclassProc _procedure;
    private static readonly UIntPtr SubclassId = new(0x54535749);
    private bool _disposed;

    public TaskSwitcherWindowBehavior(IntPtr window)
    {
        _window = window;
        _procedure = HandleMessage;
        if (!Comctl32.SetWindowSubclass(window, _procedure, SubclassId, IntPtr.Zero))
            throw new InvalidOperationException("Task switcher window subclass could not be installed.");
        var style = (uint)User32.GetWindowLongPtr(window, Win32Constants.GWL_EXSTYLE).ToInt64();
        User32.SetWindowLongPtr(window, Win32Constants.GWL_EXSTYLE, new IntPtr(Exclude(style)));
    }

    private static uint Exclude(uint style) => (style | (uint)Win32Constants.WS_EX_TOOLWINDOW)
        & ~(uint)Win32Constants.WS_EX_APPWINDOW;

    private IntPtr HandleMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam, UIntPtr id, IntPtr data)
    {
        if (message == 0x007C && wParam.ToInt32() == Win32Constants.GWL_EXSTYLE && lParam != IntPtr.Zero)
        {
            var styles = Marshal.PtrToStructure<StyleChange>(lParam);
            styles.NewStyle = Exclude(styles.NewStyle);
            Marshal.StructureToPtr(styles, lParam, false);
        }
        return Comctl32.DefSubclassProc(window, message, wParam, lParam);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StyleChange { public uint OldStyle, NewStyle; }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Comctl32.RemoveWindowSubclass(_window, _procedure, SubclassId);
    }
}
