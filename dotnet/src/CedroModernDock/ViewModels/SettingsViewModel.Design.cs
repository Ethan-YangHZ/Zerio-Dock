namespace CedroModernDock.ViewModels;

// Presentation-only labels. Configuration and service bindings remain in the original partial.
public partial class SettingsViewModel
{
    private int _settingsSection;
    public void SetSettingsSection(int index){_settingsSection=index;OnPropertyChanged(nameof(SettingsSectionTitle));OnPropertyChanged(nameof(SettingsSectionSubtitle));}
    public string SettingsSectionTitle=>_settingsSection switch{1=>NavAppearance,2=>NavShortcuts,3=>NavAbout,_=>TabGeneral};
    public string SettingsSectionSubtitle=>_settingsSection switch
    {
        1=>"调整 Dock 的样式与动效",
        2=>"自定义 Dock 的全局快捷键",
        3=>string.Empty,
        _=>"让 Dock 按你的习惯工作"
    };
    public static Uri RepositoryUri { get; } = new("https://github.com/Ethan-YangHZ/Zerio-Dock");
    public string RepositoryDisplay => $"{RepositoryUri.Host}{RepositoryUri.AbsolutePath} ↗";
    public string ProjectVersion => $"v{typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3)}";
    public string RepositoryLabel => T("settings.design.repository");
    public string NavAppearance => T("settings.design.appearance");
    public string NavAdvanced => T("settings.design.advanced");
    public string NavAbout => T("settings.design.about");
    public string BehaviorTitle => T("settings.design.behavior");
    public string StartupHelper => T("settings.design.startupHelper");
    public string RunningAppsHelper => T("settings.design.runningHelper");
    public string VerticalHelper => T("settings.design.verticalHelper");
    public string AboutTitle => T("settings.design.aboutTitle");
    public string LicenseLabel => T("settings.design.license");
    public string SaveHint => T("settings.design.saveHint");
    public string CapabilitiesTitle => T("settings.design.capabilities");
    public string PreviewTitle => T("settings.design.previewTitle");
    public string PreviewHelper => T("settings.design.previewHelper");
    public string AutoHideTitle => T("settings.design.autoHideTitle");
    public string AutoHideHelper => T("settings.design.autoHideHelper");
    public string EnabledLabel => T("settings.design.enabled");
    public string UnsupportedLabel => T("settings.design.unsupported");
    public string AdvancedHelper => T("settings.design.advancedHelper");
    public string MinimizeText => T("settings.design.minimize");
    public string MaximizeText => T("settings.design.maximize");
    public string CloseText => T("settings.design.close");
}
