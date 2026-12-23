namespace CedroModernDock.Core.Application;

/// <summary>Validated Win32 key chord, independent of the UI key enumeration.</summary>
public sealed record DockHotkey(uint Modifiers,uint VirtualKey,string KeyName)
{
    public override string ToString()=>string.Join("+",new[]{(Modifiers&2)!=0?"Ctrl":null,(Modifiers&1)!=0?"Alt":null,(Modifiers&4)!=0?"Shift":null,(Modifiers&8)!=0?"Win":null,KeyName}.Where(s=>s!=null));
    public static bool TryParse(string? text,out DockHotkey? hotkey)
    {
        hotkey=null;if(string.IsNullOrWhiteSpace(text))return false;
        uint modifiers=0,key=0;string? name=null;
        foreach(var raw in text.Split('+'))
        {
            string part=raw.Trim().ToUpperInvariant();
            uint modifier=part switch{"CTRL" or "CONTROL"=>2,"ALT"=>1,"SHIFT"=>4,"WIN"=>8,_=>0};
            if(modifier!=0){if((modifiers&modifier)!=0)return false;modifiers|=modifier;continue;}
            if(key!=0)return false;
            if(part.Length==1&&char.IsAsciiLetterOrDigit(part[0])){key=part[0];name=part;}
            else if(part.StartsWith('F')&&int.TryParse(part[1..],out int f)&&f>=1&&f<=24){key=(uint)(111+f);name="F"+f;}
            else { (key,name)=part switch{
                "SPACE"=>(32u,"Space"),"HOME"=>(36u,"Home"),"END"=>(35u,"End"),"PAGEUP"=>(33u,"PageUp"),"PAGEDOWN"=>(34u,"PageDown"),
                "INSERT"=>(45u,"Insert"),"DELETE"=>(46u,"Delete"),"LEFT"=>(37u,"Left"),"UP"=>(38u,"Up"),"RIGHT"=>(39u,"Right"),"DOWN"=>(40u,"Down"),_ =>(0u,null)}; }
            if(key==0)return false;
        }
        if(key==0||(modifiers&11)==0||key==123||modifiers==1&&key==115||modifiers==3&&key==46||(modifiers&8)!=0)return false;
        hotkey=new(modifiers,key,name!);return true;
    }
}
public interface IDockHotkeyGateway { IDisposable? Register(DockHotkey hotkey,Action callback); }
