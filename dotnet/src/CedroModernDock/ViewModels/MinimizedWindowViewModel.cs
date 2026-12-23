namespace CedroModernDock.ViewModels;
public sealed class MinimizedWindowViewModel(IntPtr handle,string executable,string title):RunningAppViewModel(executable,title)
{
    public IntPtr Handle { get; }=handle;
    public double ThumbnailHeight=>IconSize*.88;
    public double BadgeSize=>IconSize*.50;
    public double BadgeGlyphSize=>IconSize*.42;
}
