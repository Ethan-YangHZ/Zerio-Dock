namespace CedroModernDock.Core.Models;
/// <summary>Windows file identity retained independently from the last resolved pathname.</summary>
public sealed record DockFileReference(string Volume,string File);