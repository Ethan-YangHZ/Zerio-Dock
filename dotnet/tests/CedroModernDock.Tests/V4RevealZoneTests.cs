using System.Text.Json;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
namespace CedroModernDock.Tests;
public class V4RevealZoneTests
{
    [Theory][InlineData(1)][InlineData(1.25)][InlineData(1.5)][InlineData(2)]
    public void PassiveZoneHasFortyPhysicalPixelsAtNegativeCoordinates(double scale)
    {
        var monitor=new ScreenBounds(-1920,-100,1920,1080);
        var zones=DockAutoHideGeometry.TriggerSegments(monitor,new(-1200,900,400*scale,80*scale),DockEdge.Bottom,false,new[]{monitor},40);
        var zone=Assert.Single(zones);Assert.Equal(40,zone.Height);Assert.Equal(940,zone.MinY);
        Assert.True(DockAutoHideGeometry.Contains(zones,-1100,950));Assert.False(DockAutoHideGeometry.Contains(zones,-1100,939));
        Assert.Equal(3,Assert.Single(DockAutoHideGeometry.TriggerSegments(monitor,monitor,DockEdge.Bottom,true,new[]{monitor})).Height);
    }
    [Theory][InlineData(-1,20)][InlineData(100,80)]
    public void OutOfRangeSettingIsClamped(int input,int expected)=>Assert.Equal(expected,new DockAutoHideModel{RevealHeight=input}.RevealHeight);
    [Fact]public void RevealHeightIsPersistedWithoutLosingAnimationSettings()
    {
        var options=JsonSerializer.Deserialize<DockAutoHideModel>("{\"Enabled\":true,\"RevealHeight\":65,\"ShowDuration\":321}")!;
        var json=JsonSerializer.Serialize(options);
        Assert.Contains("\"RevealHeight\":65",json);Assert.Equal(321,options.EffectiveShowDuration);
    }
}