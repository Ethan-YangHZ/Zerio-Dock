namespace CedroModernDock.Core.Domain;

/// <summary>
/// Persistence port — loads and saves the dock configuration.
/// Direct port of the Java DockRepository interface.
/// </summary>
public interface IDockRepository
{
    Models.DockModel Load();
    void Save(Models.DockModel model);

    /// <summary>Saves or throws when persistence fails; used by committed drag orders.</summary>
    void SaveChecked(Models.DockModel model) => Save(model);
}
