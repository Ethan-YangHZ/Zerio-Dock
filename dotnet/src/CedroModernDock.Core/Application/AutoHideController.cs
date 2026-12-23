using CedroModernDock.Core.Models;
namespace CedroModernDock.Core.Application;

public enum DockAutoHideState { Visible, WaitingToHide, Hiding, Hidden, WaitingToShow, Showing, Suspended }
public readonly record struct AutoHideInput(bool DockPointer,bool EdgePointer,bool InteractionBusy,bool OrdinaryForeground,bool Fullscreen=false);
public sealed record AutoHideOptions(DockDisplayMode Mode,int ShowDelay,int HideDelay,int ShowDuration,int HideDuration,bool AnimationsEnabled,int FullscreenShowDelay=1000)
{
    public AutoHideOptions Validated()=>this with{
        Mode=Enum.IsDefined(Mode)?Mode:DockDisplayMode.AlwaysVisible,
        ShowDelay=Math.Clamp(ShowDelay,0,3000),HideDelay=Math.Clamp(HideDelay,0,5000),
        FullscreenShowDelay=Math.Clamp(FullscreenShowDelay,0,10000),
        ShowDuration=Math.Clamp(ShowDuration,0,2000),HideDuration=Math.Clamp(HideDuration,0,2000)};
}

/// <summary>One monotonic timeline owns waits and reversible slide progress. No timers or platform effects.</summary>
public sealed class AutoHideController
{
    private AutoHideOptions _options=new(DockDisplayMode.AlwaysVisible,120,250,220,200,true);
    private AutoHideInput _input;
    private bool _revealBlocked;
    private double? _showDue,_hideDue;
    private double _started,_duration,_from,_to=1;
    public double Progress {get;private set;}=1;
    public DockAutoHideState State {get;private set;}=DockAutoHideState.Visible;
    public bool IsAnimating {get;private set;}
    public double? NextDeadline=>_showDue??_hideDue;

    public void Configure(AutoHideOptions options,double now)
    {
        options=options.Validated();if(_options==options)return;
        Sample(now);_options=options;_showDue=_hideDue=null;
        if(IsAnimating){IsAnimating=false;Begin(_to==1,now);}
        Evaluate(now);RunDue(now);
    }
    public void Update(AutoHideInput input,double now)
    {
        // Accept new input before processing an expired wait: an edge exit must
        // cancel its reveal even when input delivery and the deadline coincide.
        Sample(now);if(_input.Fullscreen!=input.Fullscreen)_showDue=null;_input=input;Evaluate(now);RunDue(now);
    }
    public void Advance(double now){Sample(now);Evaluate(now);RunDue(now);}
    public void SetRevealBlocked(bool blocked,double now)
    {
        if(_revealBlocked==blocked)return;Sample(now);_revealBlocked=blocked;_showDue=_hideDue=null;Evaluate(now);RunDue(now);
    }
    public void Reveal(double now){if(_revealBlocked)return;Sample(now);_showDue=_hideDue=null;Begin(true,now);}
    public void Hide(double now){Sample(now);_showDue=_hideDue=null;if(!NeedsVisible)Begin(false,now);}
    public void Rebase(double progress,double now)
    {
        Sample(now);Progress=Math.Clamp(progress,0,1);
        if(IsAnimating){_duration=Math.Max(0,_duration-(now-_started));_started=now;_from=Progress;if(_duration==0)Complete();}
    }
    public void Reset(){_showDue=_hideDue=null;IsAnimating=false;Progress=_revealBlocked?0:1;State=_revealBlocked?DockAutoHideState.Hidden:DockAutoHideState.Visible;}

    private bool NeedsVisible=>_options.Mode==DockDisplayMode.AlwaysVisible || _input.DockPointer || _input.InteractionBusy
        || _options.Mode==DockDisplayMode.Intelligent&&!_input.OrdinaryForeground&&!_input.Fullscreen;
    private void Evaluate(double now)
    {
        if(_revealBlocked){_showDue=_hideDue=null;Begin(false,now);return;}
        if(NeedsVisible){_showDue=_hideDue=null;Begin(true,now);return;}
        if(_input.EdgePointer)
        {
            _hideDue=null;
            if(Progress>0 || IsAnimating){_showDue=null;Begin(true,now);}
            else{_showDue??=now+(_input.Fullscreen?_options.FullscreenShowDelay:_options.ShowDelay);State=DockAutoHideState.WaitingToShow;}
            return;
        }
        _showDue=null;
        if(!IsAnimating && Progress==0){_hideDue=null;State=DockAutoHideState.Hidden;return;}
        if(IsAnimating && _to==0)return;
        // Keep a showing animation alive while the single hide deadline waits.
        // Repeated input/frame updates cannot restart that deadline.
        _hideDue??=now+_options.HideDelay;
        if(!IsAnimating)State=DockAutoHideState.WaitingToHide;
    }
    private void RunDue(double now)
    {
        if(_showDue is double show && now>=show){_showDue=null;if(_input.EdgePointer)Begin(true,now);}
        if(_hideDue is double hide && now>=hide){_hideDue=null;if(!NeedsVisible&&!_input.EdgePointer)Begin(false,now);}
    }
    private void Begin(bool show,double now)
    {
        double target=show?1:0;
        if(IsAnimating&&_to==target)return;
        if(Progress==target){IsAnimating=false;State=show?(_input.InteractionBusy?DockAutoHideState.Suspended:DockAutoHideState.Visible):DockAutoHideState.Hidden;return;}
        _from=Progress;_to=target;_started=now;
        _duration=(_options.AnimationsEnabled?(show?_options.ShowDuration:_options.HideDuration):0)*Math.Abs(target-_from);
        IsAnimating=_duration>0;State=show?DockAutoHideState.Showing:DockAutoHideState.Hiding;
        if(!IsAnimating)Complete();
    }
    private void Sample(double now)
    {
        if(!IsAnimating)return;
        double t=Math.Clamp((now-_started)/_duration,0,1);
        double eased=_to==1?1-Math.Pow(1-t,3):Math.Pow(t,3);
        Progress=_from+(_to-_from)*eased;
        if(t>=1)Complete();
    }
    private void Complete()
    {
        Progress=_to;IsAnimating=false;
        State=_to==1?(_input.InteractionBusy?DockAutoHideState.Suspended:DockAutoHideState.Visible):DockAutoHideState.Hidden;
    }
}
