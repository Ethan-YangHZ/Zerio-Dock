using CedroModernDock.Core.Models;

namespace CedroModernDock.ViewModels;

public partial class SettingsViewModel
{
    private string _autoHideSaveError = "";
    public bool HasAutoHideError => !string.IsNullOrEmpty(_autoHideSaveError);
    public string AutoHideSaveError
    {
        get => _autoHideSaveError;
        private set
        {
            if (SetProperty(ref _autoHideSaveError, value))
                OnPropertyChanged(nameof(HasAutoHideError));
        }
    }

    private bool _dockAutoHide;
    public bool DockAutoHide
    {
        get => _dockAutoHide;
        set
        {
            if (!_publishingSnapshot)
                SetProperty(ref _dockAutoHide, value);
        }
    }

    private void InitializeAutoHideSettings() =>
        _dockAutoHide = _appServices.DockService.GetDock().AutoHide?.IsActive == true;

    private bool ApplyAutoHideProperty(string? property)
    {
        if (property != nameof(DockAutoHide)) return false;

        var dock = _appServices.DockService.GetDock();
        var previous = dock.AutoHide;
        dock.AutoHide = DockAutoHideModel.CreateFixedProfile(DockAutoHide);
        try
        {
            _appServices.DockService.SaveChangesChecked();
            AutoHideSaveError = "";
            _dockRefreshAction();
        }
        catch (Exception error)
        {
            dock.AutoHide = previous;
            InitializeAutoHideSettings();
            _isInitialized = false;
            try { PublishSettingsSnapshot(); }
            finally { _isInitialized = true; }
            AutoHideSaveError = "保存失败：" + error.Message;
        }
        return true;
    }
}
