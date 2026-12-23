namespace CedroModernDock.ViewModels;
public partial class SettingsViewModel
{
    public bool MinimizeIntoAppIcon
    {
        get => _appServices.DockService.GetDock().MinimizeIntoAppIcon;
        set
        {
            if (_publishingSnapshot || !_isInitialized || value == MinimizeIntoAppIcon) return;
            var model = _appServices.DockService.GetDock();
            var previous = model.MinimizeIntoAppIcon;
            model.MinimizeIntoAppIcon = value;
            try
            {
                _appServices.DockService.SaveChangesChecked();
                DockMaterialSaveError = "";
            }
            catch (Exception error)
            {
                model.MinimizeIntoAppIcon = previous;
                DockMaterialSaveError = $"保存窗口最小化设置失败：{error.Message}";
            }
            OnPropertyChanged();
            OnPropertyChanged(nameof(DockMaterialSaveError));
            if (model.MinimizeIntoAppIcon != previous) _dockRefreshAction();
        }
    }
}
