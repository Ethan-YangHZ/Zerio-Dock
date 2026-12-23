using System.Text.Json;

namespace CedroModernDock.Infrastructure.Windows.Diagnostics;

/// <summary>Failure-only evidence, bounded in memory and on disk; no window contents or titles.</summary>
public sealed class GenieFailureLog(string path,int maximumEntries=64,int maximumBytes=65536)
{
    private readonly object _gate=new();
    private int _entries;
    public void Record(IntPtr window,bool minimize,string reason,double progress)
    {
        try
        {
            lock(_gate)
            {
                if(_entries++>=maximumEntries)return;
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                if(File.Exists(path)&&new FileInfo(path).Length>=maximumBytes)
                    File.Move(path,path+".previous",true);
                File.AppendAllText(path,JsonSerializer.Serialize(new{time=DateTime.UtcNow,process=Environment.ProcessId,
                    handle=window.ToInt64(),minimize,reason,progress})+Environment.NewLine);
            }
        }
        catch { /* Evidence must never interrupt a window operation. */ }
    }
}
