using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
namespace CedroModernDock.Views;
public partial class SettingsWindow
{
    private void OnRecordShortcut(object? sender,RoutedEventArgs e)
    { Vm.BeginShortcutRecording();(sender as Button)?.Focus(); }
    private void OnClearShortcut(object? sender,RoutedEventArgs e)=>Vm.ClearRevealShortcut();
    private void OnRecordLaunchpadShortcut(object? sender,RoutedEventArgs e)
    {Vm.BeginLaunchpadShortcutRecording();(sender as Button)?.Focus();}
    private void OnClearLaunchpadShortcut(object? sender,RoutedEventArgs e)=>Vm.ClearLaunchpadShortcut();
    private void OnAllowReveal(object? sender,RoutedEventArgs e)=>Vm.AllowDockReveal();
    private void OnShortcutKeyDown(object? sender,KeyEventArgs e)
    {
        if(Vm?.IsRecordingShortcut!=true)return;
        e.Handled=true;
        if(e.Key==Key.Escape){Vm.CancelShortcutRecording();return;}
        if(e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)return;
        string key=e.Key.ToString();
        if(key.Length==2&&key[0]=='D'&&char.IsAsciiDigit(key[1]))key=key[1..];
        key=key switch{"Prior"=>"PageUp","Next"=>"PageDown",_=>key};
        var parts=new List<string>();
        if(e.KeyModifiers.HasFlag(KeyModifiers.Control))parts.Add("Ctrl");
        if(e.KeyModifiers.HasFlag(KeyModifiers.Alt))parts.Add("Alt");
        if(e.KeyModifiers.HasFlag(KeyModifiers.Shift))parts.Add("Shift");
        if(e.KeyModifiers.HasFlag(KeyModifiers.Meta))parts.Add("Win");
        parts.Add(key);Vm.RecordShortcut(string.Join("+",parts));
    }
}
