using System.Runtime.CompilerServices;
using CedroModernDock.Core.Models;

namespace CedroModernDock.ViewModels;

public partial class SettingsViewModel
{
    public string DockMaterialSaveError { get; private set; } = "";

    private AuroraDockOptions AuroraOptions => _appServices.DockService.GetDock().EffectiveAuroraOptions;
    public bool AuroraMagnificationEnabled { get => AuroraOptions.MagnificationEnabled; set => UpdateAuroraOptions(AuroraOptions with { MagnificationEnabled = value }); }
    public int AuroraMagnification { get => AuroraOptions.MagnificationPercent; set => UpdateAuroraOptions(AuroraOptions with { MagnificationPercent = value }); }
    public bool AuroraLaunchBounceEnabled { get => AuroraOptions.LaunchBounceEnabled; set => UpdateAuroraOptions(AuroraOptions with { LaunchBounceEnabled = value }); }

    public int AuroraIconSize { get => AuroraOptions.IconSize; set => UpdateAuroraOptions(AuroraOptions with { IconSize = value }); }
    public int AuroraGap { get => AuroraOptions.Gap; set => UpdateAuroraOptions(AuroraOptions with { Gap = value }); }

    private void UpdateAuroraOptions(AuroraDockOptions updated, [CallerMemberName] string? propertyName = null)
    {
        if (!_isInitialized || _publishingSnapshot || updated == AuroraOptions) return;
        var dock = _appServices.DockService.GetDock();
        var previous = dock.AuroraOptions;
        dock.AuroraOptions = updated;
        try
        {
            _appServices.DockService.SaveChangesChecked();
            DockMaterialSaveError = "";
        }
        catch (Exception error)
        {
            dock.AuroraOptions = previous;
            DockMaterialSaveError = $"保存极光玻璃设置失败：{error.Message}";
        }
        OnPropertyChanged(propertyName);
        OnPropertyChanged(nameof(DockMaterialSaveError));
        if (ReferenceEquals(dock.AuroraOptions, updated))
            _dockRefreshAction();
    }
}
