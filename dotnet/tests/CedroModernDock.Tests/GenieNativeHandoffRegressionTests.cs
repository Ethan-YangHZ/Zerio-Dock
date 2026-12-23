using CedroModernDock.Core.Application;

namespace CedroModernDock.Tests;

public class GenieNativeHandoffRegressionTests
{
    [Fact]
    public async Task RestorePreparationWaitsForValidPixelsWithoutRepeatingNativeRestore()
    {
        int restores=0,captures=0,frames=0;
        var capture=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ready=WindowGenieHandoff.PrepareRestoredPresentationAsync(
            () => {}, () => { frames++;return Task.CompletedTask; }, () => restores++, () => true,
            _ => ++captures==1?capture.Task:Task.FromResult(true),
            () => Task.CompletedTask, () => true);

        Assert.Equal(1,restores);
        Assert.False(ready.IsCompleted);
        capture.SetResult(false);
        Assert.True(await ready);
        Assert.Equal(1,restores);
        Assert.Equal(2,captures);
        Assert.Equal(2,frames);
    }

    [Fact]
    public async Task CancelledRestorePreparationDoesNotRetryAfterAnInvalidFrame()
    {
        bool current=true;
        int captures=0;
        var ready=await WindowGenieHandoff.PrepareRestoredPresentationAsync(
            () => {}, () => Task.CompletedTask, () => {}, () => true,
            _ => { captures++;current=false;return Task.FromResult(false); },
            () => throw new InvalidOperationException("The cancelled window must not wait for a frame."),
            () => current);
        Assert.False(ready);
        Assert.Equal(1,captures);
    }

    [Fact]
    public async Task MinimizeWaitsForTheCoverToBeCommittedBeforeChangingTheNativeWindow()
    {
        var committed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var events = new List<string>();
        bool minimized = false;
        var transition = WindowGenieHandoff.CoverThenApplyAsync(
            () => events.Add("cover"), () => { events.Add("commit-request"); return committed.Task; },
            () => { events.Add("minimize"); minimized = true; }, () => minimized,
            () => Task.CompletedTask, () => true);

        Assert.False(transition.IsCompleted);
        Assert.False(minimized);
        Assert.Equal(new[] { "cover", "commit-request" }, events);
        committed.SetResult();
        Assert.True(await transition);
        Assert.Equal(new[] { "cover", "commit-request", "minimize" }, events);
    }

    [Fact]
    public async Task ReversalWhileTheCoverIsCommittingCannotMinimizeTheWindowForTheOldRequest()
    {
        var committed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool current = true, minimized = false;
        var transition = WindowGenieHandoff.CoverThenApplyAsync(
            () => { }, () => committed.Task, () => minimized = true,
            () => minimized, () => Task.CompletedTask, () => current);
        current = false;
        committed.SetResult();

        Assert.False(await transition);
        Assert.False(minimized);
    }

    [Fact]
    public async Task ADisappearedWindowDoesNotAcquireACoverOrApplyAnOperation()
    {
        int touches = 0;
        Assert.False(await WindowGenieHandoff.CoverThenApplyAsync(
            () => touches++, () => { touches++; return Task.CompletedTask; }, () => touches++,
            () => { touches++; return true; }, () => { touches++; return Task.CompletedTask; }, () => false));
        Assert.Equal(0, touches);
    }







    [Fact]
    public async Task AnObsoleteRestoreCannotRevealTheNativeWindow()
    {
        int touches = 0;
        Assert.False(await WindowGenieHandoff.RevealAsync(
            () => touches++, () => { touches++; return Task.CompletedTask; }, () => false));
        Assert.Equal(0, touches);
    }
    [Fact]
    public async Task RevealStaysPendingUntilTheNativeVisibilityChangeHasBeenCommitted()
    {
        var committed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var events = new List<string>();
        var transition = WindowGenieHandoff.RevealAsync(
            () => events.Add("reveal"), () => { events.Add("commit"); return committed.Task; }, () => true);
        Assert.Equal(new[] { "reveal", "commit" }, events);
        Assert.False(transition.IsCompleted);
        committed.SetResult();
        Assert.True(await transition);
    }

    [Fact]
    public async Task ReversalDuringTheRevealCommitDoesNotReportTheOldRestoreAsCompleted()
    {
        var committed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool current = true;
        int reveals = 0;
        var transition = WindowGenieHandoff.RevealAsync(() => reveals++, () => committed.Task, () => current);
        Assert.Equal(1, reveals);
        current = false;
        committed.SetResult();
        Assert.False(await transition);
        Assert.Equal(1, reveals);
    }

}


