namespace CedroModernDock.Views;
public partial class MainWindow
{
    private bool _lastRevealBlocked;
    private void OnRevealControlChanged()
    {
        if(_dockClosed||_lastRevealBlocked==RevealBlocked)return;
        _lastRevealBlocked=RevealBlocked;
        _autoController.SetRevealBlocked(RevealBlocked,AutoNow);
        if(RevealBlocked){FinishSort(false);_activeMenu?.Close();HidePreview();ResetWave();_edgeTrigger?.Hide();}
        ApplyDockPosition(force:true);
        RefreshAutoHide();
    }
}
