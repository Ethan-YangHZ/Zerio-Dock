using CedroModernDock.Core.Application;
namespace CedroModernDock.Tests;

public class GenieColdRestoreTests
{
    [Fact]
    public async Task MissingPixelsArePreparedUnderACommittedCoverWithOnlyOneNativeRestore()
    {
        var events=new List<string>();bool restored=false;
        Assert.True(await WindowGenieHandoff.PrepareRestoredPresentationAsync(()=>events.Add("cover"),
            ()=>{events.Add("commit");return Task.CompletedTask;},()=>{events.Add("restore");restored=true;},()=>restored,
            _=>{events.Add("capture");return Task.FromResult(true);},()=>Task.CompletedTask,()=>true));
        Assert.Equal(new[]{"cover","commit","restore","capture"},events);
        Assert.Single(events,e=>e=="restore");
    }
    [Fact]
    public async Task ACancelledColdPreparationNeverRestoresOrCapturesTheStaleRequest()
    {
        bool current=true;int native=0,captures=0;
        Assert.False(await WindowGenieHandoff.PrepareRestoredPresentationAsync(()=>{},()=>{current=false;return Task.CompletedTask;},
            ()=>native++,()=>true,_=>{captures++;return Task.FromResult(true);},()=>Task.CompletedTask,()=>current));
        Assert.Equal(0,native);Assert.Equal(0,captures);
    }
    [Fact]
    public async Task InvalidPixelsDoNotStartASheetOrRepeatTheNativeOperation()
    {
        int native=0;
        Assert.False(await WindowGenieHandoff.PrepareRestoredPresentationAsync(()=>{},()=>Task.CompletedTask,()=>native++,
            ()=>true,_=>Task.FromResult(false),()=>Task.CompletedTask,()=>true));
        Assert.Equal(1,native);
    }
}
