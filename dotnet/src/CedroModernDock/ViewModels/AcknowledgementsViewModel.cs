using CedroModernDock.Core.Application;

namespace CedroModernDock.ViewModels;

/// <summary>Localized texts for the Acknowledgements window.</summary>
public sealed class AcknowledgementsViewModel
{
    public AcknowledgementsViewModel(LocalizationService loc) => Title = loc.Text("acknowledgements.title");

    public string Title { get; }
}
