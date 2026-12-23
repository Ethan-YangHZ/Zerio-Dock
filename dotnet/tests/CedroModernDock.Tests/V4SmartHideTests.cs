using System.Text.Json;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
namespace CedroModernDock.Tests;
public class V4SmartHideTests
{
    [Theory][InlineData(1)][InlineData(2)]
    public void LegacyActiveModesUseOneSmartPolicyWithoutChangingAnimation(int mode)
    {
        var options=JsonSerializer.Deserialize<DockAutoHideModel>($"{{\"Enabled\":true,\"DisplayMode\":{mode},\"AnimationSpeed\":0,\"ShowDuration\":345,\"HideDuration\":456}}")!;
        Assert.Equal(DockDisplayMode.Intelligent,options.EffectiveMode);
        Assert.Equal(345,options.EffectiveShowDuration);Assert.Equal(456,options.EffectiveHideDuration);
    }
    [Theory][InlineData(0)][InlineData(1)][InlineData(2)][InlineData(3)][InlineData(4)][InlineData(5)]
    public void ShellMinimizedCloakedOwnAndToolsDoNotOccupyDesktop(int exclusion)
    {
        var window=new DesktopWindowFacts(exclusion!=0,exclusion==1,exclusion==2,exclusion==3,exclusion==4,exclusion==5,true,new(-1000,0,600,600));
        Assert.False(DesktopWindowPolicy.OccupiesMonitor(window,new(-1200,0,1200,800)));
    }
    [Fact]public void OtherMonitorDoesNotHideDock()
    {
        var window=new DesktopWindowFacts(true,false,false,false,false,false,true,new(0,0,1200,800));
        Assert.False(DesktopWindowPolicy.OccupiesMonitor(window,new(-1200,0,1200,800)));
        Assert.True(DesktopWindowPolicy.OccupiesMonitor(window,new(0,0,1200,800)));
    }
    [Fact]public void ReturningToDesktopCancelsOldDeadline()
    {
        var controller=new AutoHideController();controller.Configure(new(DockDisplayMode.Intelligent,120,250,220,200,true),0);
        controller.Update(new(false,false,false,true),0);controller.Update(new(false,false,false,false),250);controller.Advance(2000);
        Assert.Equal(1,controller.Progress);Assert.Null(controller.NextDeadline);
    }    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void FullScreenOnAnotherMonitorDoesNotSuppressDockEdge()
    {
        var window=new CedroModernDock.Views.MainWindow();window.Show();var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        typeof(CedroModernDock.Views.MainWindow).GetField("_monitorBounds",flags)!.SetValue(window,new ScreenBounds(0,0,1920,1080));
        // Foreground context records the physical screen occupied by fullscreen.
        var type=typeof(CedroModernDock.Infrastructure.Windows.Native.ForegroundContext);
        var property=type.GetProperty("FullScreenMonitor");Assert.NotNull(property);
        var context=new CedroModernDock.Infrastructure.Windows.Native.ForegroundContext(true,false,true);
        property.SetValue(context,new ScreenBounds(1920,0,1920,1080));
        typeof(CedroModernDock.Views.MainWindow).GetMethod("OnForegroundContext",flags)!.Invoke(window,new object[]{context});
        Assert.False((bool)typeof(CedroModernDock.Views.MainWindow).GetField("_fullscreenForeground",flags)!.GetValue(window)!);window.Close();
    }}