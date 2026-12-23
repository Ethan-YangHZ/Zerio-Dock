namespace CedroModernDock.Core.Application;

/// <summary>Opt-in, bounded-session diagnostic sink; disabled paths do not build payloads.</summary>
public static class DockInteractionDiagnostics
{
    public static Action<string,object>? Sink {get;set;}
    private static readonly AsyncLocal<long> ClickId=new();
    private static long _nextClick;
    public static IDisposable BeginClick(string source,string identity)
    {
        if(Sink==null)return Empty.Instance;
        long previous=ClickId.Value;ClickId.Value=Interlocked.Increment(ref _nextClick);
        Write("click.begin",()=>new{source,identity});return new ClickScope(previous);
    }
    public static void Write(string name,Func<object> values)
    {
        var sink=Sink;if(sink==null)return;
        try{sink(name,new{clickId=ClickId.Value,data=values()});}catch{ /* diagnostics must never change UI behavior */ }
    }
    private sealed class ClickScope(long previous):IDisposable
    {
        public void Dispose(){Write("click.end",()=>new{});ClickId.Value=previous;}
    }
    private sealed class Empty:IDisposable{public static readonly Empty Instance=new();public void Dispose(){} }
}
