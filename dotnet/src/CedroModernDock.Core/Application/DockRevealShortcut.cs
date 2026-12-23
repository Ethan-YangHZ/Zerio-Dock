namespace CedroModernDock.Core.Application;

public enum ShortcutError { None, Invalid, Unavailable, SaveFailed }

/// <summary>Owns the live shortcut and a session-only reveal lock. Failed changes keep the previous shortcut usable.</summary>
public sealed class DockRevealShortcut(DockService dock,bool opensLaunchpad=false):IDisposable
{
    private IDockHotkeyGateway? _gateway;
    private IDisposable? _registration;
    private DockHotkey? _active;
    public event Action? Changed;
    public event Action? RecordingPressed;
    public event Action? Pressed;
    public bool IsRevealBlocked {get;private set;}
    public bool IsRecording {get;set;}
    public ShortcutError Error {get;private set;}
    public string Shortcut=>(opensLaunchpad?dock.GetDock().LaunchpadShortcut:dock.GetDock().RevealShortcut)??"";
    private void StoreShortcut(string text){if(opensLaunchpad)dock.GetDock().LaunchpadShortcut=text;else dock.GetDock().RevealShortcut=text;}
    public bool IsRegistered=>_registration!=null;
    public void Activate(IDockHotkeyGateway gateway)
    {
        _registration?.Dispose();_registration=null;_active=null;_gateway=gateway;
        Error=ShortcutError.None;
        if(Shortcut.Length>0)
        {
            if(!DockHotkey.TryParse(Shortcut,out var key))Error=ShortcutError.Invalid;
            else {_registration=gateway.Register(key!,OnPressed);if(_registration==null)Error=ShortcutError.Unavailable;else _active=key;}
        }
        Changed?.Invoke();
    }
    private void OnPressed(){if(IsRecording){RecordingPressed?.Invoke();return;}if(opensLaunchpad)Pressed?.Invoke();else SetBlocked(!IsRevealBlocked);}
    public void SetBlocked(bool blocked){if(IsRevealBlocked==blocked)return;IsRevealBlocked=blocked;Changed?.Invoke();}
    public bool TrySetShortcut(string text)
    {
        DockHotkey? next=null;text=text.Trim();
        if(text.Length>0&&!DockHotkey.TryParse(text,out next)){Error=ShortcutError.Invalid;Changed?.Invoke();return false;}
        text=next?.ToString()??"";
        if(next==_active&&text==Shortcut){Error=ShortcutError.None;Changed?.Invoke();return true;}
        IDisposable? candidate=null;
        if(next!=null&&_gateway!=null)
        {
            candidate=_gateway.Register(next,OnPressed);
            if(candidate==null){Error=ShortcutError.Unavailable;Changed?.Invoke();return false;}
        }
        string previous=Shortcut;StoreShortcut(text);
        try{dock.SaveChangesChecked();}
        catch {StoreShortcut(previous);candidate?.Dispose();Error=ShortcutError.SaveFailed;Changed?.Invoke();return false;}
        _registration?.Dispose();_registration=candidate;_active=next;Error=ShortcutError.None;
        if(next==null)IsRevealBlocked=false;
        Changed?.Invoke();return true;
    }
    public void Dispose(){_registration?.Dispose();_registration=null;_active=null;_gateway=null;IsRecording=false;IsRevealBlocked=false;}
}
