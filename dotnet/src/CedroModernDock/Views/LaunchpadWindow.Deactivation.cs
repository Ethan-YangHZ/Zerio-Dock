using System.Runtime.InteropServices;
using Avalonia.Threading;
namespace CedroModernDock.Views;
public partial class LaunchpadWindow
{
    private bool _outsideClosed;
    private readonly DispatcherTimer _outsideDismiss=new(){Interval=TimeSpan.FromMilliseconds(150)};
    private void InitializeOutsideDismiss()
    {
        _outsideDismiss.Tick+=(_,_)=>{
            if(_closingBrowser||IsActive||!IsVisible||_externalDrop||_adding||_pressed!=null){_outsideDismiss.Stop();return;}
            if(!IsPrimaryButtonDown()){_outsideDismiss.Stop();DismissOutside();}
        };
        Activated+=(_,_)=>_outsideDismiss.Stop();
        Closed+=(_,_)=>{_outsideClosed=true;_outsideDismiss.Stop();};
        Deactivated+=(_,_)=>{
            if(_closingBrowser||!IsVisible||_outsideClosed||_pressed!=null||_adding||_externalDrop)return;
            // A Shell drag starts with deactivation before this window gets DragOver.
            // Only while that external press is held, defer the usual outside dismissal.
            if(IsPrimaryButtonDown())_outsideDismiss.Start();
            else DismissOutside();
        };
    }
    private void ResumeOutsideDismiss(){if(!IsActive&&IsVisible&&!_outsideClosed)_outsideDismiss.Start();}
    private static bool IsPrimaryButtonDown()=>(GetAsyncKeyState(GetSystemMetrics(23)!=0?2:1)&0x8000)!=0;
    [DllImport("user32.dll")]private static extern int GetSystemMetrics(int index);
    private void DismissOutside(){_deactivatedAt=System.Diagnostics.Stopwatch.GetTimestamp();Hide();}
    [DllImport("user32.dll")]private static extern short GetAsyncKeyState(int key);
}