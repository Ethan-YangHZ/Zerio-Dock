using System.Collections.ObjectModel;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;

namespace CedroModernDock.ViewModels;

/// <summary>One row in the Settings dock-items list: display label + icon.</summary>
public sealed record DockItemListEntry(string Label, Bitmap? Icon);

/// <summary>ViewModel for the Settings window. Port of SettingsController.</summary>
public partial class SettingsViewModel : ViewModelBase
{
    private readonly AppServices _appServices;
    private readonly Action _dockRefreshAction;
    private bool _isInitialized;

    // Icon management
    private int _selectedItemIndex = -1;

    public ObservableCollection<DockItemListEntry> ItemEntries { get; } = new();
    public int SelectedItemIndex
    {
        get => _selectedItemIndex;
        set { SetProperty(ref _selectedItemIndex, value); UpdateButtonStates(); }
    }

    // Button enabled states
    public bool CanRemove { get; private set; }
    public bool CanMoveUp { get; private set; }
    public bool CanMoveDown { get; private set; }

    // Localized text properties
    public string WindowTitle => T("settings.window.title");
    public string PageTitle => T("settings.page.title");
    public string PageSubtitle => T("settings.page.subtitle");
    public string TabIcons => T("settings.tab.icons");
    public string TabIconsCustomization => T("settings.tab.iconsCustomization");
    public string TabDockCustomization => T("settings.tab.dockCustomization");
    public string TabGeneral => T("settings.tab.general");
    // --- continued below ---
    public string ItemsTitle => T("settings.icons.items.title");
    public string ItemsHelper => T("settings.icons.items.helper");
    public string ActionsTitle => T("settings.icons.actions.title");
    public string ActionsHelper => T("settings.icons.actions.helper");
    public string MoveUpText => T("settings.icons.moveUp");
    public string MoveDownText => T("settings.icons.moveDown");
    public string AddProgramText => T("settings.icons.addProgram");
    public string AddFolderText => T("settings.icons.addFolder");
    public string AddModuleText => T("settings.icons.addWindowsModule");
    public string RemoveText => T("settings.icons.removeSelected");
    public string OpenSourceText => T("settings.general.openSource");
    public string AcknowledgementsText => T("settings.general.acknowledgements");
    public string StartWithWindowsText => T("settings.general.startWithWindows");

    private bool _isAutoStartEnabled;
    public bool IsAutoStartEnabled
    {
        get => _isAutoStartEnabled;
        set => SetProperty(ref _isAutoStartEnabled, value);
    }

    public SettingsViewModel(AppServices appServices, Action dockRefreshAction)
    {
        _appServices = appServices;
        _dockRefreshAction = dockRefreshAction;
    }

    public void Initialize()
    {
        _isInitialized = false;

        RefreshItemLabels();
        IsAutoStartEnabled = Infrastructure.Windows.Adapters.AutoStartHelper.IsAutoStartEnabled();
        InitializeAutoHideSettings();
        DesktopSyncEnabled = _appServices.DockService.GetDock().DesktopSyncEnabled;
        InitializeStartMenuSettings();
        InitializeShortcutSettings();
        PublishSettingsSnapshot();
        _isInitialized = true;
    }

    /// <summary>Routes property changes to the appropriate service method (after Initialize).</summary>
    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_isInitialized) return;
        if (ApplyAutoHideProperty(e.PropertyName)) return;

        switch (e.PropertyName)
        {
            case nameof(StartMenuEnabled): ApplyStartMenuSetting(); break;
            case nameof(DesktopSyncEnabled): _appServices.DockService.GetDock().DesktopSyncEnabled = DesktopSyncEnabled; _appServices.DockService.SaveChanges(); _dockRefreshAction(); break;
            case nameof(IsAutoStartEnabled): OnAutoStartChanged(); break;
        }
    }

    private string T(string key) => _appServices.LocalizationService.Text(key);

    public void OnAutoStartChanged()
    {
        if (IsAutoStartEnabled)
            Infrastructure.Windows.Adapters.AutoStartHelper.EnableAutoStart();
        else
            Infrastructure.Windows.Adapters.AutoStartHelper.DisableAutoStart();
    }

    public async Task AddProgramAsync(Window window)
    {
        var files = await window.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = T("dialog.fileChooser.executableTitle"),
            FileTypeFilter = new[] { new Avalonia.Platform.Storage.FilePickerFileType(T("dialog.fileChooser.executableFilter")) { Patterns = new[] { "*.exe" } } }
        });
        if (files.Count == 0) return;
        var path = files[0].Path.LocalPath;
        var sel = ProgramSelectionResolver.Resolve(path);
        await _appServices.IconGateway.CacheShellIconAsync(sel.ExecutablePath);
        var identities=await _appServices.WindowPreviewService.PreparePinningIdentitiesAsync(_appServices.DockService,new[]{sel.ExecutablePath});
        string? Identity(string? executable)=>executable!=null&&identities.TryGetValue(executable,out var identity)?identity:executable;
        if(!new DockPinningService(_appServices.DockService,Identity).PinProgram(sel.ExecutablePath,sel.Label))
        {
            System.Windows.Forms.MessageBox.Show(T("dialog.alreadyPinned.message"),T("dockItem.settings"),
                System.Windows.Forms.MessageBoxButtons.OK,System.Windows.Forms.MessageBoxIcon.Information);
            return;
        }
        RefreshItemLabels();
        _dockRefreshAction();
    }

    public async Task AddFolderAsync(Window window)
    {
        var folders = await window.StorageProvider.OpenFolderPickerAsync(new Avalonia.Platform.Storage.FolderPickerOpenOptions
        {
            Title = T("dialog.directoryChooser.title")
        });
        if (folders.Count == 0) return;
        var path = folders[0].Path.LocalPath;
        // GetFileName returns "" for paths ending in a separator (e.g. root
        // drives); fall back to the raw path so the list never shows a blank row.
        var label = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(path));
        if (string.IsNullOrWhiteSpace(label))
            label = path;
        await _appServices.IconGateway.CacheShellIconAsync(path);
        _appServices.DockService.AddItem(new DockFolderItemModel(label, path));
        RefreshItemLabels();
        _dockRefreshAction();
    }

    public void RemoveSelected()
    {
        if (SelectedItemIndex < 0) return;
        _appServices.DockService.RemoveItem(SelectedItemIndex);
        SelectedItemIndex = -1;
        RefreshItemLabels();
        _dockRefreshAction();
    }

    public void MoveItemUp()
    {
        if (SelectedItemIndex <= 0) return;
        _appServices.DockService.SwapItems(SelectedItemIndex, SelectedItemIndex - 1);
        int newIndex = SelectedItemIndex - 1;
        RefreshItemLabels();
        // Apply the selection after the rebuild: setting it before
        // RefreshItemLabels would be wiped by the collection Clear.
        SelectedItemIndex = newIndex;
        _dockRefreshAction();
    }

    public void MoveItemDown()
    {
        if (SelectedItemIndex < 0 || SelectedItemIndex >= ItemEntries.Count - 1) return;
        _appServices.DockService.SwapItems(SelectedItemIndex, SelectedItemIndex + 1);
        int newIndex = SelectedItemIndex + 1;
        RefreshItemLabels();
        SelectedItemIndex = newIndex;
        _dockRefreshAction();
    }

    /// <summary>
    /// Moves the item at <paramref name="fromIndex"/> into the gap at
    /// <paramref name="toIndex"/> (drag-reorder). The target is clamped to the
    /// list bounds and the selection follows the moved item.
    /// </summary>
    public void MoveItem(int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= ItemEntries.Count) return;
        toIndex = Math.Clamp(toIndex, 0, ItemEntries.Count);
        if (fromIndex == toIndex) return;
        _appServices.DockService.MoveItem(fromIndex, toIndex);
        // DockModel.MoveItem leaves the item at index toIndex - 1 when moving
        // down (the gap shifts), so mirror that here for the selection.
        int newIndex = toIndex > fromIndex ? toIndex - 1 : toIndex;
        RefreshItemLabels();
        SelectedItemIndex = newIndex;
        _dockRefreshAction();
    }

    public void RefreshItemLabels()
    {
        ItemEntries.Clear();
        foreach (var item in _appServices.DockService.GetItems())
        {
            string label = _appServices.LocalizationService.DockItemLabel(item);
            ItemEntries.Add(new DockItemListEntry(label, ResolveItemIcon(item)));
        }
        UpdateButtonStates();
    }

    private Bitmap? ResolveItemIcon(DockItem item)
    {
        if (item is DockSettingsItemModel)
        {
            var icon = IconLoader.LoadFromAsset(IconLoader.MapResourcePath(item.Path));
            return icon ?? IconLoader.LoadFromAsset("Assets/icons/folder.png");
        }

        if (item is DockWindowsModuleItemModel moduleItem)
        {
            return IconLoader.LoadWindowsModuleIcon(moduleItem.Module)
                ?? IconLoader.LoadFromAsset("Assets/icons/folder.png");
        }

        if (item is DockProgramItemModel programItem)
        {
            return IconLoader.LoadFromFile(_appServices.IconGateway.ResolveProgramIcon(programItem.ExecutablePath));
        }

        if (item is DockFolderItemModel folderItem)
        {
            return IconLoader.LoadFromFile(_appServices.IconGateway.ResolveFolderIcon(folderItem.FolderPath))
                ?? IconLoader.LoadFromAsset("Assets/icons/folder.png");
        }

        return null;
    }

    private void UpdateButtonStates()
    {
        var items = _appServices.DockService.GetItems();
        CanRemove = SelectedItemIndex >= 0 && SelectedItemIndex < items.Count
            && items[SelectedItemIndex] is not DockSettingsItemModel;
        CanMoveUp = SelectedItemIndex > 0;
        CanMoveDown = SelectedItemIndex >= 0 && SelectedItemIndex < ItemEntries.Count - 1;
        OnPropertyChanged(nameof(CanRemove));
        OnPropertyChanged(nameof(CanMoveUp));
        OnPropertyChanged(nameof(CanMoveDown));
    }

    private bool _publishingSnapshot;
    protected new bool SetProperty<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
        => !_publishingSnapshot && base.SetProperty(ref field, value, propertyName);
    private void PublishSettingsSnapshot()
    {
        bool initialized = _isInitialized;
        _isInitialized = false; _publishingSnapshot = true;
        try
        {
            // Publish range limits before values, preventing two-way numeric
            // bindings from clamping a loaded legacy value during initialization.
            foreach (var property in GetType().GetProperties().Where(p => p.GetMethod != null && p.GetIndexParameters().Length == 0))
                base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(property.Name));
        }
        finally { _publishingSnapshot = false; _isInitialized = initialized; }
    }

    public void Shutdown()
    {
        ShutdownShortcutSettings();
    }
}
