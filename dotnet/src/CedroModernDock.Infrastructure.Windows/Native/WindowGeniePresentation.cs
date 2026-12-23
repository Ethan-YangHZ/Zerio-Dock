namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>Suppresses only duplicate native transitions while a covered Genie operation runs.
/// Never changes source visibility, cloaking, styles, placement or alpha.</summary>
public sealed class WindowGeniePresentation:IDisposable
{
    private readonly IntPtr _source;
    private readonly uint _process;
    private bool _disabled,_disposed;
    public WindowGeniePresentation(IntPtr source)
    {
        _source=source;User32.GetWindowThreadProcessId(source,out _process);
        // DWMWA_TRANSITIONS_FORCEDISABLED is set-only. DwmGetWindowAttribute
        // returns E_INVALIDARG even when setting it is supported.
        _disabled=Alive&&DwmThumbnailInterop.SetWindowAttribute(source,3,1);
        CedroModernDock.Core.Application.DockInteractionDiagnostics.Write("genie.native.transition",()=>new{handle=source.ToInt64(),supported=_disabled});
    }
    public bool Alive=>!_disposed&&User32.IsWindow(_source)&&User32.GetWindowThreadProcessId(_source,out uint pid)!=0&&pid==_process;
    public bool SupportsTransitions=>_disabled;
    // The handoff validates fresh pixels separately. An idle window queue
    // alone cannot certify that a renderer has finished its first frame.
    public bool IsRestoredAndVisible=>Alive&&User32.IsWindowVisible(_source)&&!Win32WindowQuery.IsMinimized(_source);
    public void Dispose()
    {
        if(_disposed)return;
        if(_disabled&&Alive&&!DwmThumbnailInterop.SetWindowAttribute(_source,3,0))
            System.Diagnostics.Trace.WriteLine("Could not restore native transition preference.");
        _disposed=true;
    }
}

