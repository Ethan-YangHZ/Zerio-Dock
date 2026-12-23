using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
namespace CedroModernDock.ViewModels;
public partial class MainWindowViewModel
{
    private readonly Dictionary<object,(IntPtr Window,string Identity)> _taskbarWindows=new();
    private readonly Dictionary<object,string> _taskbarImages=new();
    private readonly HashSet<object> _taskbarLoading=new();
    private void RefreshPinnedTaskbarIcon(DockItemViewModel vm,RunningWindowInfo? window)
    {
        if(window==null || vm.Item is DockFolderItemModel {CustomIconPath:not null})
        { _taskbarWindows.Remove(vm);_taskbarImages.Remove(vm);vm.SetTaskbarIcon(null);return; }
        RefreshTaskbarIcon(vm,window.Handle,vm.WindowIdentity!,window.ExecutablePath,vm.Item.Path,vm.SetTaskbarIcon);
    }
    private void RefreshTaskbarIcon(object vm,IntPtr window,string identity,string executable,string fallback,Action<Bitmap?> apply)
    {
        if(_appServices==null||_shutdown)return;
        var target=(window,identity);_taskbarWindows[vm]=target;
        if(!_taskbarLoading.Add(vm))return;
        _taskbarImages.TryGetValue(vm,out var previousPath);
        _=Load();
        async Task Load()
        {
            Bitmap? image=null;string? path=null;
            try
            {
                path=await _appServices.IconGateway.ResolveTaskbarIconAsync(executable,window,identity).ConfigureAwait(false);
                if(path==null)
                {
                    await _appServices.IconGateway.CacheShellIconAsync(fallback).ConfigureAwait(false);
                    path=_appServices.IconGateway.ResolveShellIcon(fallback);
                }
                // Bitmap decoding is off-thread; unchanged paths do not replace the displayed bitmap.
                if(path!=previousPath)image=IconLoader.LoadFromFile(path);
            }
            catch(Exception error){System.Diagnostics.Debug.WriteLine(error);}
            Dispatcher.UIThread.Post(()=>
            {
                _taskbarLoading.Remove(vm);
                if(_shutdown||!_taskbarWindows.TryGetValue(vm,out var current)||current!=target){image?.Dispose();return;}
                if(image!=null && (!_taskbarImages.TryGetValue(vm,out var old)||old!=path))
                { _taskbarImages[vm]=path!;apply(image); }
                else image?.Dispose();
            });
        }
    }
    private void PruneTaskbarIcons()
    {
        var live=Items.Cast<object>().Concat(RunningApps).Concat(MinimizedWindows).ToHashSet();
        foreach(var key in _taskbarWindows.Keys.Where(key=>!live.Contains(key)).ToArray())
        {_taskbarWindows.Remove(key);_taskbarImages.Remove(key);}
    }
}