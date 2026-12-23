using System.Runtime.InteropServices;
using CedroModernDock.Core.Application;
namespace CedroModernDock.Infrastructure.Windows.Native;

public sealed partial class DockWindowBehavior:IDockHotkeyGateway
{
    private readonly Dictionary<int,Action> _hotkeys=new();
    private int _nextHotkey=0x5100;
    [DllImport("user32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    public IDisposable? Register(DockHotkey hotkey,Action callback)
    {
        if(!_subclassed||_hwnd==IntPtr.Zero||_nextHotkey>0xBFFF)return null;
        int id=_nextHotkey++;
        // One notification per press; holding the keys must not repeatedly toggle the lock.
        if(!RegisterHotKey(_hwnd,id,hotkey.Modifiers|0x4000,hotkey.VirtualKey))return null;
        _hotkeys.Add(id,callback);return new HotkeyLease(this,id);
    }
    private bool DispatchHotkey(int id)
    {
        if(!_hotkeys.TryGetValue(id,out var callback))return false;
        callback();return true;
    }
    private void ReleaseHotkey(int id){if(_hotkeys.Remove(id)&&_hwnd!=IntPtr.Zero)UnregisterHotKey(_hwnd,id);}
    private void DisposeHotkeys(){foreach(int id in _hotkeys.Keys.ToArray())ReleaseHotkey(id);}
    private sealed class HotkeyLease(DockWindowBehavior owner,int id):IDisposable
    { public void Dispose()=>owner.ReleaseHotkey(id); }
}
