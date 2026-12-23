using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
namespace CedroModernDock.Tests;
public class RevealShortcutTests
{
    [Fact] public void ExistingConfigurationGetsDefaultLaunchpadShortcut()
    {
        var old=System.Text.Json.JsonSerializer.Deserialize<DockModel>("{}");
        var json=System.Text.Json.JsonSerializer.SerializeToElement(old);
        Assert.True(json.TryGetProperty("launchpadShortcut",out var key));
        Assert.Equal("Alt+C",key.GetString());
    }
    [Theory]
    [InlineData("alt+ctrl+d", "Ctrl+Alt+D", 3, 68)]
    [InlineData("Ctrl+Shift+F8", "Ctrl+Shift+F8", 6, 119)]
    [InlineData("Alt+Space", "Alt+Space", 1, 32)]
    public void ParsesAndNormalizes(string value,string expected,uint modifiers,uint key)
    { Assert.True(DockHotkey.TryParse(value,out var parsed));Assert.Equal(expected,parsed!.ToString());Assert.Equal(modifiers,parsed.Modifiers);Assert.Equal(key,parsed.VirtualKey); }
    [Theory]
    [InlineData("D")][InlineData("Shift+D")][InlineData("Ctrl+Alt")][InlineData("Ctrl+D+E")]
    [InlineData("Ctrl+Ctrl+D")][InlineData("Ctrl+F12")][InlineData("Alt+F4")][InlineData("Ctrl+Alt+Delete")][InlineData("Win+L")]
    public void RejectsUnsafeOrIncompleteCombinations(string value)=>Assert.False(DockHotkey.TryParse(value,out _));
    [Fact] public void LaunchpadShortcutOpensWithoutBlockingAndSupportsRecordingAndReplacement()
    {
        var repo=new Repo();var gateway=new Gateway();using var service=new DockRevealShortcut(new DockService(repo),true);
        int opened=0,recorded=0;service.Pressed+=()=>opened++;service.RecordingPressed+=()=>recorded++;service.Activate(gateway);
        Assert.Equal("Alt+C",service.Shortcut);gateway.Active.Single().Callback();Assert.Equal(1,opened);Assert.False(service.IsRevealBlocked);
        service.IsRecording=true;gateway.Active.Single().Callback();Assert.Equal(1,opened);Assert.Equal(1,recorded);service.IsRecording=false;
        Assert.True(service.TrySetShortcut("ctrl+alt+l"));Assert.Equal("Ctrl+Alt+L",repo.Model.LaunchpadShortcut);Assert.Equal("Ctrl+Alt+D",repo.Model.RevealShortcut);
        gateway.Active.Single().Callback();Assert.Equal(2,opened);
        repo.Fail=true;Assert.False(service.TrySetShortcut("Alt+Q"));Assert.Equal("Ctrl+Alt+L",service.Shortcut);Assert.Single(gateway.Active);
        repo.Fail=false;Assert.True(service.TrySetShortcut(""));Assert.Empty(gateway.Active);
    }
    [Fact] public void LaunchpadConflictPreservesPreviousShortcut()
    {
        var repo=new Repo();var gateway=new Gateway();using var service=new DockRevealShortcut(new DockService(repo),true);service.Activate(gateway);
        gateway.Fail=true;Assert.False(service.TrySetShortcut("Alt+D"));Assert.Equal("Alt+C",service.Shortcut);Assert.Single(gateway.Active);Assert.Equal(0,repo.Saves);
    }
    [Fact] public void ConflictKeepsOldRegistrationAndSavedShortcut()
    {
        var repo=new Repo();var service=new DockRevealShortcut(new DockService(repo));var gateway=new Gateway();service.Activate(gateway);
        gateway.Fail=true;Assert.False(service.TrySetShortcut("Ctrl+Alt+F8"));
        Assert.Equal("Ctrl+Alt+D",repo.Model.RevealShortcut);Assert.Single(gateway.Active);Assert.Equal(0,repo.Saves);
        gateway.Active.Single().Callback();Assert.True(service.IsRevealBlocked);
        service.Dispose();Assert.Empty(gateway.Active);
    }
    [Fact] public void SaveFailureRollsBackOnlyNewRegistration()
    {
        var repo=new Repo();var service=new DockRevealShortcut(new DockService(repo));var gateway=new Gateway();service.Activate(gateway);
        repo.Fail=true;Assert.False(service.TrySetShortcut("Ctrl+Alt+F8"));
        Assert.Equal("Ctrl+Alt+D",repo.Model.RevealShortcut);Assert.Single(gateway.Active);Assert.Equal(ShortcutError.SaveFailed,service.Error);
    }
    [Fact] public void ReplacementIsImmediateAndClearingReleasesLock()
    {
        var repo=new Repo();var service=new DockRevealShortcut(new DockService(repo));var gateway=new Gateway();service.Activate(gateway);
        gateway.Active.Single().Callback();Assert.True(service.IsRevealBlocked);
        Assert.True(service.TrySetShortcut("shift+ctrl+F8"));Assert.Single(gateway.Active);Assert.Equal("Ctrl+Shift+F8",repo.Model.RevealShortcut);
        gateway.Active.Single().Callback();Assert.False(service.IsRevealBlocked);
        gateway.Active.Single().Callback();Assert.True(service.IsRevealBlocked);
        Assert.True(service.TrySetShortcut(""));Assert.False(service.IsRevealBlocked);Assert.Empty(gateway.Active);
        service.Dispose();
    }
    [Fact] public void SameShortcutDoesNotReregisterOrToggleAndRestartIsUnlocked()
    {
        var repo=new Repo();var service=new DockRevealShortcut(new DockService(repo));var gateway=new Gateway();service.Activate(gateway);
        var lease=gateway.Active.Single();Assert.True(service.TrySetShortcut("alt+ctrl+d"));Assert.Same(lease,gateway.Active.Single());
        lease.Callback();Assert.True(service.IsRevealBlocked);service.Dispose();
        var reopened=new DockRevealShortcut(new DockService(repo));Assert.False(reopened.IsRevealBlocked);
    }
    [Theory][InlineData(DockDisplayMode.AlwaysVisible)][InlineData(DockDisplayMode.Intelligent)][InlineData(DockDisplayMode.AutoHide)]
    public void LockOverridesAllRevealPathsAndRestoresOriginalRules(DockDisplayMode mode)
    {
        var c=new AutoHideController();c.Configure(new(mode,120,250,220,200,true),0);
        c.SetRevealBlocked(true,0);c.Update(new(true,true,true,false),100);c.Reveal(100);c.Advance(400);
        Assert.Equal(0,c.Progress);Assert.Equal(DockAutoHideState.Hidden,c.State);Assert.Null(c.NextDeadline);
        c.Reset();c.Configure(new(mode,120,250,220,200,false),500);c.Reveal(501);Assert.Equal(0,c.Progress);
        c.SetRevealBlocked(false,502);c.Update(new(true,false,false,false),503);Assert.Equal(1,c.Progress);
    }
    private sealed class Repo:IDockRepository
    {
        public DockModel Model=new();public int Saves;public bool Fail;
        public DockModel Load()=>Model;
        public void Save(DockModel model){if(Fail)throw new IOException("test");Saves++;}
    }
    private sealed class Gateway:IDockHotkeyGateway
    {
        public bool Fail;public List<Lease> Active=new();
        public IDisposable? Register(DockHotkey hotkey,Action callback)
        {if(Fail)return null;var lease=new Lease(Active,callback);Active.Add(lease);return lease;}
        public sealed class Lease(List<Lease> active,Action callback):IDisposable
        {public Action Callback=>callback;public void Dispose()=>active.Remove(this);}
    }
}
