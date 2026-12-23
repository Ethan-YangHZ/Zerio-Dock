namespace CedroModernDock.Core.Application;

using CedroModernDock.Core.Models;

/// <summary>Direct port of DockAppearanceService.</summary>
public class DockAppearanceService
{
    private readonly DockService _dockService;

    public DockAppearanceService(DockService dockService)
    {
        _dockService = dockService;
    }

    public DockModel GetDock() => _dockService.GetDock();

    public int GetIconsSize() => GetDock().EffectiveAuroraOptions.IconSize;

    public void SetIconsSize(int iconsSize)
    {
        var dock = GetDock();
        dock.AuroraOptions = dock.EffectiveAuroraOptions with { IconSize = iconsSize };
        _dockService.SaveChanges();
    }

    public int GetSpacingBetweenIcons() => GetDock().EffectiveAuroraOptions.Gap;

    public void SetSpacingBetweenIcons(int spacingValue)
    {
        var dock = GetDock();
        dock.AuroraOptions = dock.EffectiveAuroraOptions with { Gap = spacingValue };
        _dockService.SaveChanges();
    }

    public int GetDockTransparencyPercentage() => (int)(GetDock().DockTransparency * 100);

    public void SetDockTransparencyPercentage(int value)
    {
        GetDock().DockTransparency = (double)value / 100;
        _dockService.SaveChanges();
    }

    public int GetDockBorderRounding() => GetDock().DockBorderRounding;

    public void SetDockBorderRounding(int value)
    {
        GetDock().DockBorderRounding = value;
        _dockService.SaveChanges();
    }

    public string GetDockColorRGB() => GetDock().DockColorRGB;

    public void SetDockColorRGB(string value)
    {
        GetDock().DockColorRGB = value;
        _dockService.SaveChanges();
    }

    public DockTheme GetDockTheme()
    {
        DockModel dock = GetDock();
        return new DockTheme(dock.DockColorRGB, dock.DockTransparency, dock.DockBorderRounding);
    }

    public bool GetVerticalDock() => GetDock().VerticalDock;
}
