using System.Diagnostics;
using CedroModernDock.Core.Application;
namespace CedroModernDock.Infrastructure.Windows.Adapters;
public sealed record ApplicationProcessCandidate(int Id,long StartedUtcTicks,string Executable);
public static class ApplicationProcessControl
{
    private static readonly HashSet<string> SharedHosts=new(StringComparer.OrdinalIgnoreCase){"explorer.exe","RuntimeBroker.exe","ApplicationFrameHost.exe","dllhost.exe","conhost.exe","msedgewebview2.exe","svchost.exe"};
    public static bool CanTarget(string requested,string actual,int pid,int ownPid)
    {
        if(pid<=0||pid==ownPid||!Path.IsPathFullyQualified(requested)||!Path.IsPathFullyQualified(actual)||!Path.GetExtension(actual).Equals(".exe",StringComparison.OrdinalIgnoreCase))return false;
        var path=CedroModernDock.Core.Application.ApplicationIdentity.Normalize(actual);
        var windows=Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.Windows))+Path.DirectorySeparatorChar;
        return !path.StartsWith(windows,StringComparison.OrdinalIgnoreCase)&&!SharedHosts.Contains(Path.GetFileName(path))&&CedroModernDock.Core.Application.ApplicationIdentity.Matches(requested,path);
    }
    public static Task<IReadOnlyList<ApplicationProcessCandidate>> FindAsync(string? requested)=>Task.Run<IReadOnlyList<ApplicationProcessCandidate>>(()=>
    {
        var matches=new List<ApplicationProcessCandidate>();
        if(string.IsNullOrWhiteSpace(requested)||!Path.IsPathFullyQualified(requested))return matches;
        foreach(var process in Process.GetProcesses())using(process)
        {
            try{var path=process.MainModule?.FileName;if(path!=null&&CanTarget(requested,path,process.Id,Environment.ProcessId))matches.Add(new(process.Id,process.StartTime.ToUniversalTime().Ticks,path));}
            catch(Exception error) when(error is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException){ }
        }
        return matches;
    });
    public static Task<(int Ended,int Unavailable)> EndAsync(string requested,IReadOnlyList<ApplicationProcessCandidate> candidates)=>Task.Run(()=>
    {
        int ended=0,unavailable=0;
        foreach(var candidate in candidates)
        {
            try
            {
                using var process=Process.GetProcessById(candidate.Id);var path=process.MainModule?.FileName;
                if(path==null||process.StartTime.ToUniversalTime().Ticks!=candidate.StartedUtcTicks||!CanTarget(requested,path,process.Id,Environment.ProcessId)){unavailable++;continue;}
                process.Kill(entireProcessTree:false);ended++;
            }
            catch(Exception error) when(error is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or NotSupportedException){unavailable++;}
        }
        return(ended,unavailable);
    });
}
