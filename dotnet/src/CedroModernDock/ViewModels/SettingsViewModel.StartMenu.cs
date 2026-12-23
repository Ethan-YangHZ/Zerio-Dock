using CedroModernDock.Core.Models;
namespace CedroModernDock.ViewModels;
public partial class SettingsViewModel
{
    public string StartMenuSaveError { get; private set; } = "";
    private bool _startMenuEnabled;
    public bool StartMenuEnabled { get => _startMenuEnabled; set => SetProperty(ref _startMenuEnabled, value); }
    private void InitializeStartMenuSettings() => _startMenuEnabled = _appServices.DockService.GetItems().OfType<DockWindowsModuleItemModel>().Any(i => i.Module == "start");
    private void ApplyStartMenuSetting()
    {
        var items = _appServices.DockService.GetItems();
        var before = items.ToArray();
        if (StartMenuEnabled)
        {
            if (!items.OfType<DockWindowsModuleItemModel>().Any(i => i.Module == "start"))
                items.Add(new DockWindowsModuleItemModel("Start Menu", "start"));
        }
        else items.RemoveAll(i => i is DockWindowsModuleItemModel { Module: "start" });
        try { _appServices.DockService.SaveChangesChecked(); StartMenuSaveError = ""; RefreshItemLabels(); _dockRefreshAction(); }
        catch (Exception error)
        {
            items.Clear(); items.AddRange(before); InitializeStartMenuSettings(); PublishSettingsSnapshot();
            StartMenuSaveError = "保存失败：" + error.Message;
        }
        OnPropertyChanged(nameof(StartMenuSaveError));
    }
}
