namespace CedroModernDock.ViewModels;
public partial class SettingsViewModel
{
    public string AddFileText => T("settings.v2.addFile");
    public async Task AddFile(Avalonia.Controls.Window owner)
    {
        try
        {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions { Title = AddFileText, AllowMultiple = false });
        var file = files.FirstOrDefault();
        string? path = file == null ? null : Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(file);
        if (path == null) return;
        if (_appServices.DockService.GetItems().Any(i => CedroModernDock.Core.Application.ApplicationIdentity.Matches(i.Path,path))) return;
        _appServices.DockService.AddItem(new CedroModernDock.Core.Models.DockFolderItemModel(System.IO.Path.GetFileName(path),path)
        { ApplicationPath = CedroModernDock.Infrastructure.Windows.Adapters.DesktopDirectoryWatcher.ResolveShortcutExecutable(path) });
        RefreshItemLabels(); _dockRefreshAction();
        }
        catch(Exception error) { System.Diagnostics.Debug.WriteLine(error); }
    }
    private bool _desktopSyncEnabled;
    public bool DesktopSyncEnabled { get => _desktopSyncEnabled; set => SetProperty(ref _desktopSyncEnabled,value); }
    public string DesktopSyncTitle => T("settings.v2.desktopSync");
    public string DesktopSyncHelper => T("settings.v2.desktopSyncHelper");
    public string TaskbarDeferredTitle => T("settings.v2.taskbarDeferred");
    public string TaskbarDeferredHelper => T("settings.v2.taskbarDeferredHelper");
    public void RefreshExternalItems()
    {
        int selected = SelectedItemIndex;
        Initialize();
        SelectedItemIndex = Math.Min(selected, ItemEntries.Count - 1);
    }
}