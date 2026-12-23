using CedroModernDock.Core.Application;
namespace CedroModernDock.ViewModels;
public partial class SettingsViewModel
{
    private bool _shortcutListening;
    private bool _recordingLaunchpad;
    public string LaunchpadShortcutTitle=>ShortcutChinese?"打开 / 收起启动台":"Open / close Launchpad";
    public string LaunchpadShortcutDisplay=>_recordingLaunchpad&&IsRecordingShortcut?(ShortcutChinese?"请按组合键…":"Press a shortcut…"):
        string.IsNullOrEmpty(_appServices.LaunchpadControl.Shortcut)?(ShortcutChinese?"未设置":"Not set"):_appServices.LaunchpadControl.Shortcut;
    public string LaunchpadShortcutStatus=>_appServices.LaunchpadControl.Error switch
    {
        ShortcutError.Invalid=>ShortcutChinese?"组合键无效，请使用 Ctrl / Alt 加一个按键。":"Invalid shortcut. Use Ctrl / Alt and one key.",
        ShortcutError.Unavailable=>ShortcutChinese?"该组合键已被占用或无法注册，原快捷键未更改。":"Shortcut unavailable. The previous shortcut is unchanged.",
        ShortcutError.SaveFailed=>ShortcutChinese?"保存失败，已保留原快捷键。":"Could not save. The previous shortcut is unchanged.",
        _=>ShortcutChinese?"默认 Alt+C；按一次打开，再按一次收起。":"Default: Alt+C. Press to open or close Launchpad."
    };
    private bool ShortcutChinese=>_appServices.LocalizationService.GetCurrentLanguage()==SupportedLanguage.ZH_CN;
    public string NavShortcuts=>ShortcutChinese?"快捷键":"Shortcuts";
    public string RevealShortcutTitle=>ShortcutChinese?"禁止 / 恢复唤出 Dock":"Block / allow Dock reveal";
    public string RevealShortcutHelper=>ShortcutChinese?"按一次隐藏 Dock 并禁止边缘唤出，再按一次恢复原来的显示规则。":"Press once to hide the Dock and block edge reveal; press again to restore your display rules.";
    public string ShortcutDisplay=>!_recordingLaunchpad&&IsRecordingShortcut?(ShortcutChinese?"请按组合键…":"Press a shortcut…"):
        string.IsNullOrEmpty(_appServices.RevealControl.Shortcut)?(ShortcutChinese?"未设置":"Not set"):_appServices.RevealControl.Shortcut;
    public string ShortcutEditLabel=>ShortcutChinese?"修改快捷键":"Change shortcut";
    public string ShortcutClearLabel=>ShortcutChinese?"清除":"Clear";
    public string ShortcutRestoreLabel=>ShortcutChinese?"恢复唤出":"Allow reveal";
    public bool IsRecordingShortcut=>_appServices.RevealControl.IsRecording;
    public bool IsRevealBlocked=>_appServices.RevealControl.IsRevealBlocked;
    public string ShortcutHint=>ShortcutChinese?"点击组合键后录入，支持 Ctrl / Alt 搭配字母、数字或功能键；Esc 取消。重启后默认允许唤出。":"Click the shortcut to record. Use Ctrl / Alt with a letter, number or function key. Esc cancels. Restarting allows reveal.";
    public string ShortcutStatus=>_appServices.RevealControl.Error switch
    {
        ShortcutError.Invalid=>ShortcutChinese?"组合键无效，请使用 Ctrl / Alt 加一个按键，避开系统保留键。":"Invalid shortcut. Use Ctrl / Alt and one key; avoid reserved keys.",
        ShortcutError.Unavailable=>ShortcutChinese?"该组合键已被占用或无法注册，请换一组。原快捷键未更改。":"Shortcut unavailable or already in use. The previous shortcut is unchanged.",
        ShortcutError.SaveFailed=>ShortcutChinese?"保存失败，已保留原快捷键。":"Could not save. The previous shortcut is unchanged.",
        _=>IsRecordingShortcut?(ShortcutChinese?"正在录入；Esc 取消。":"Recording; Esc cancels."):
            IsRevealBlocked?(ShortcutChinese?"当前状态：禁止唤出 Dock":"Current state: Dock reveal blocked"):
            (ShortcutChinese?"当前状态：允许唤出 Dock":"Current state: Dock reveal allowed")
    };
    private void InitializeShortcutSettings()
    {
        if(_shortcutListening)return;
        _appServices.RevealControl.Changed+=RefreshShortcutState;
        _appServices.RevealControl.RecordingPressed+=AcceptCurrentShortcut;
        _appServices.LaunchpadControl.Changed+=RefreshShortcutState;
        _appServices.LaunchpadControl.RecordingPressed+=AcceptLaunchpadShortcut;
        _shortcutListening=true;
    }
    private void RefreshShortcutState()
    {
        OnPropertyChanged(nameof(ShortcutDisplay));OnPropertyChanged(nameof(ShortcutStatus));
        OnPropertyChanged(nameof(IsRecordingShortcut));OnPropertyChanged(nameof(IsRevealBlocked));
        OnPropertyChanged(nameof(LaunchpadShortcutDisplay));OnPropertyChanged(nameof(LaunchpadShortcutStatus));
    }
    public void BeginShortcutRecording(){_recordingLaunchpad=false;StartShortcutRecording();}
    public void BeginLaunchpadShortcutRecording(){_recordingLaunchpad=true;StartShortcutRecording();}
    private void StartShortcutRecording(){_appServices.RevealControl.IsRecording=true;_appServices.LaunchpadControl.IsRecording=true;RefreshShortcutState();}
    public void CancelShortcutRecording(){_appServices.RevealControl.IsRecording=false;_appServices.LaunchpadControl.IsRecording=false;_recordingLaunchpad=false;RefreshShortcutState();}
    private void AcceptCurrentShortcut()=>RecordShortcut(_appServices.RevealControl.Shortcut);
    private void AcceptLaunchpadShortcut()=>RecordShortcut(_appServices.LaunchpadControl.Shortcut);
    public void RecordShortcut(string text)
    {
        if(!_recordingLaunchpad){RecordRevealShortcut(text);return;}
        if(_appServices.LaunchpadControl.TrySetShortcut(text))CancelShortcutRecording();else RefreshShortcutState();
    }
    public void ClearLaunchpadShortcut(){CancelShortcutRecording();_appServices.LaunchpadControl.TrySetShortcut("");}
    public void RecordRevealShortcut(string text)
    {
        if(_appServices.RevealControl.TrySetShortcut(text))CancelShortcutRecording();
        else RefreshShortcutState();
    }
    public void ClearRevealShortcut(){CancelShortcutRecording();_appServices.RevealControl.TrySetShortcut("");}
    public void AllowDockReveal()=>_appServices.RevealControl.SetBlocked(false);
    private void ShutdownShortcutSettings()
    {
        CancelShortcutRecording();
        _appServices.RevealControl.Changed-=RefreshShortcutState;
        _appServices.RevealControl.RecordingPressed-=AcceptCurrentShortcut;
        _appServices.LaunchpadControl.Changed-=RefreshShortcutState;
        _appServices.LaunchpadControl.RecordingPressed-=AcceptLaunchpadShortcut;
        _shortcutListening=false;
    }
}
