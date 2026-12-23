using System.Diagnostics;
using Avalonia.Media;
namespace CedroModernDock.Views;
public partial class LaunchpadWindow
{
    public Func<LaunchpadWindow,bool,Task>? GenieTransition { get; set; }
    public bool IsGenieTransitioning { get; private set; }
    private bool _hideAfterGenie;
    private bool _closingBrowser;

    // Damped unit step. The durations are perceptual, not a delay before rendering.
    private static double Spring(double t, double duration, double bounce)
    {
        double w = 2 * Math.PI * Math.Max(0, t) / duration;
        double z = 1 - bounce;
        double d = Math.Sqrt(1 - z * z);
        return 1 - Math.Exp(-z * w) * (Math.Cos(d * w) + z / d * Math.Sin(d * w));
    }

    internal async Task AnimateBrowserAsync(bool closing)
    {
        // An interrupted opening should fade from the current frame, never flash
        // a fully opaque panel or reveal a directory that has not appeared yet.
        var scale = LaunchpadSurface.RenderTransform as ScaleTransform ?? new ScaleTransform();
        double initialScale = scale.ScaleX;
        double initialOpacity = Opacity;
        LaunchpadSurface.RenderTransform = scale;
        var blur = new BlurEffect();
        if (closing) LauncherContent.Effect = blur;
        var clock = Stopwatch.StartNew();
        while (IsVisible && !_outsideClosed && !_hideAfterGenie)
        {
            double t = clock.Elapsed.TotalSeconds;
            if (closing)
            {
                // All content, including the glass tint, shares one fade. The
                // independent Windows acrylic window is already cloaked by Hide.
                double fade = Math.Clamp(1 - Spring(t, .28, .05), 0, 1);
                Opacity = initialOpacity * fade;
                if (t >= .28 || Opacity <= .005) break;
                scale.ScaleX = scale.ScaleY = initialScale + (1.12 - initialScale) * Spring(t, .45, .05);
                blur.Radius = 25 * Spring(t, .51, .05);
            }
            else
            {
                scale.ScaleX = scale.ScaleY = 1.12 - .12 * Spring(t, .28, .32);
                Opacity = Math.Clamp(Spring(t, .28, .41), 0, 1);
                CategoryBar.Opacity = Math.Clamp(Spring(t - .065, .25, .12), 0, 1);
                DirectoryPane.Opacity = Math.Clamp(Spring(t - .11, .29, .1), 0, 1);
                if (t >= .37) break;
                _glassSurface?.Refresh();
            }
            var frame = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            RequestAnimationFrame(_ => frame.TrySetResult());
            await Task.WhenAny(frame.Task, Task.Delay(32));
        }
    }

    private void ResetBrowserVisuals()
    {
        LaunchpadSurface.RenderTransform = null;
        LauncherContent.Effect = null;
        CategoryBar.Opacity = DirectoryPane.Opacity = Opacity = 1;
        if (IsVisible) _glassSurface?.Refresh();
    }

    public new async void Hide()
    {
        if (!IsVisible || _closingBrowser || _hideAfterGenie) return;
        // DWM acrylic has its own presentation queue. Window opacity alone
        // cannot fade the blur. Suppress it before any closing scale or fade.
        _glassSurface?.SetPresentationVisible(false);
        if (IsGenieTransitioning)
        {
            _hideAfterGenie = true;
            return;
        }

        _closingBrowser = true;
        IsGenieTransitioning = true;
        try
        {
            _pageAnimation?.Cancel();
            DirectoryGroups.Opacity = 1;
            if (GenieTransition != null) await GenieTransition(this,true);
        }
        catch (Exception error) { Debug.WriteLine(error); }
        finally
        {
            if (!_outsideClosed) base.Hide();
            Topmost = false;
            ResetBrowserVisuals();
            _closingBrowser = false;
            IsGenieTransitioning = false;
        }
    }
}
