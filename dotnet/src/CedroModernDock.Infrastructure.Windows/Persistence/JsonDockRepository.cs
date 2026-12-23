namespace CedroModernDock.Infrastructure.Windows.Persistence;

using System.Text.Json;
using System.Text.Json.Serialization;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;

/// <summary>Ordered persistent items, independent identities and recoverable atomic JSON snapshots.</summary>
public sealed class JsonDockRepository : IDockRepository
{
    private readonly string _configFilePath;
    private readonly object _gate = new();
    private readonly JsonSerializerOptions _serializerOptions = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    public bool WasDefaultCreated { get; private set; }
    public JsonDockRepository() : this(GetDefaultConfigPath()) { }
    public JsonDockRepository(string configFilePath) => _configFilePath = configFilePath;
    public void Save(DockModel model)
    {
        try { SaveChecked(model); }
        catch (Exception e) { System.Diagnostics.Debug.WriteLine($"Error saving the DockModel: {e.Message}"); }
    }
    public void SaveChecked(DockModel model)
    {
        lock (_gate)
        {
            NormalizeIdentity(model);
            string? directory = Path.GetDirectoryName(_configFilePath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            string temporary = _configFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, model, _serializerOptions);
                    stream.Flush(flushToDisk: true);
                }
                // Keep a valid previous generation. A damaged primary must never replace it.
                if (TryRead(_configFilePath, out _))
                    File.Copy(_configFilePath, _configFilePath + ".previous", overwrite: true);
                File.Move(temporary, _configFilePath, overwrite: true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
    public DockModel Load()
    {
        lock (_gate)
        {
            WasDefaultCreated = false;
            if (TryRead(_configFilePath, out var current))
            {
                bool changed = NormalizeIdentity(current!);
                if (ApplyFixedAutoHideProfile(current!) || changed) SaveChecked(current!);
                return current!;
            }
            if (File.Exists(_configFilePath))
                File.Copy(_configFilePath, _configFilePath + ".corrupt-" + Guid.NewGuid().ToString("N"), overwrite: false);
            if (TryRead(_configFilePath + ".previous", out var previous))
            {
                ApplyFixedAutoHideProfile(previous!);
                SaveChecked(previous!);
                return previous!;
            }
            WasDefaultCreated = true;
            var model = new DockModel
            {
                AutoHide = DockAutoHideModel.CreateFixedProfile(enabled: true),
            };
            ApplyFixedPresentation(model);
            model.LoadDefaultItems();
            SaveChecked(model);
            return model;
        }
    }
    private bool TryRead(string path, out DockModel? model)
    {
        model = null;
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length == 0) return false;
            model = JsonSerializer.Deserialize<DockModel>(File.ReadAllText(path), _serializerOptions);
            if (model?.Items == null || model.Items.Any(item => item == null)) return false;
            ApplyFixedPresentation(model);
            return true;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        { return false; }
    }
    // Normalize both primary and recovery profiles before the first layout.
    private static void ApplyFixedPresentation(DockModel model)
    {
        model.Language = SupportedLanguage.ZH_CN;
        model.BottomFlush = true;
        model.PositioningMode = DockPositioningMode.STATIC;
        model.VerticalAnchor = DockVerticalAnchor.DOWN;
        model.HorizontalAnchor = DockHorizontalAnchor.MIDDLE;
        model.TopSpacing = model.LeftSpacing = model.RightSpacing = model.BottomSpacing = 0;
    }

    private static bool NormalizeIdentity(DockModel model)
    {
        bool changed = model.StorageVersion < 2;
        model.StorageVersion = Math.Max(2, model.StorageVersion);
        var used = new HashSet<Guid>();
        foreach (var item in model.Items)
        {
            changed |= Native.WindowsDockFileReference.Reconcile(item);
            if (item.Id != Guid.Empty && used.Add(item.Id)) continue;
            do { item.Id = Guid.NewGuid(); } while (!used.Add(item.Id));
            changed = true;
        }
        return changed;
    }
    private static bool ApplyFixedAutoHideProfile(DockModel model)
    {
        var current = model.AutoHide;
        var fixedProfile = DockAutoHideModel.CreateFixedProfile(current?.IsActive == true);
        bool hideChanged = current == null ||
            current.Enabled != fixedProfile.Enabled || current.DisplayMode != fixedProfile.DisplayMode ||
            current.ShowDelay != fixedProfile.ShowDelay || current.HideDelay != fixedProfile.HideDelay ||
            current.ShowDuration != fixedProfile.ShowDuration || current.HideDuration != fixedProfile.HideDuration ||
            current.AnimationSpeed != fixedProfile.AnimationSpeed || current.AnimationsEnabled != fixedProfile.AnimationsEnabled ||
            current.WholeEdge != fixedProfile.WholeEdge || current.RevealHeight != fixedProfile.RevealHeight ||
            current.FullscreenShowDelay != fixedProfile.FullscreenShowDelay;
        if (hideChanged) model.AutoHide = fixedProfile;
        return hideChanged;
    }
    private static string GetDefaultConfigPath()
    {
        string? appData = Environment.GetEnvironmentVariable("APPDATA");
        if (string.IsNullOrEmpty(appData)) appData = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(appData, "CedroModernDock", "config.json");
    }
}