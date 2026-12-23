using System.Runtime.InteropServices;
using System.Text;
using CedroModernDock.Core.Application;
namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>One bounded process snapshot per existing window refresh, never a new polling loop.</summary>
public static class RuntimeProcessSnapshot
{
    public static IReadOnlySet<string> FindMatchingExecutables(IEnumerable<string> candidates)
    {
        var paths=candidates.Where(Path.IsPathFullyQualified).Select(ShellApplicationIds.NormalizeExecutablePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names=paths.Select(p => Path.GetFileName(p)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var found=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if(names.Count==0)return found;
        var snapshot=CreateToolhelp32Snapshot(2,0);if(snapshot==new IntPtr(-1))return found;
        try
        {
            var entry=new ProcessEntry{Size=(uint)Marshal.SizeOf<ProcessEntry>()};
            if(Process32First(snapshot,ref entry))do
            {
                // Inspect full paths only for known app names, never every process module.
                if(entry.Matches(names)&&Read(entry.Id,entry.ParentId) is {} process&&paths.Contains(process.Path))found.Add(process.Path);
            }while(Process32Next(snapshot,ref entry));
        }
        finally{Kernel32.CloseHandle(snapshot);}
        return found;
    }
    public static IReadOnlyDictionary<uint,RuntimeProcessInfo> Capture(IEnumerable<uint> processIds)
    {
        var parents=new Dictionary<uint,uint>();
        IntPtr snapshot=CreateToolhelp32Snapshot(2,0);
        if(snapshot==new IntPtr(-1)) return new Dictionary<uint,RuntimeProcessInfo>();
        try
        {
            var entry=new ProcessEntry{Size=(uint)Marshal.SizeOf<ProcessEntry>()};
            if(Process32First(snapshot,ref entry)) do{parents[entry.Id]=entry.ParentId;}while(Process32Next(snapshot,ref entry));
        }
        finally{Kernel32.CloseHandle(snapshot);}
        var result=new Dictionary<uint,RuntimeProcessInfo>();
        foreach(uint id in processIds.Distinct())
        {
            uint current=id;
            for(int depth=0;depth<=6 && current!=0 && !result.ContainsKey(current);depth++)
            {
                if(!parents.TryGetValue(current,out uint parent))break;
                var value=Read(current,parent);if(value==null)break;
                result[current]=value;current=parent;
            }
        }
        return result;
    }
    private static RuntimeProcessInfo? Read(uint id,uint parent)
    {
        IntPtr process=Kernel32.OpenProcess(0x1000,false,id);if(process==IntPtr.Zero)return null;
        try
        {
            if(Kernel32.ReadProcessPath(process) is not { } path ||!GetProcessTimes(process,out long created,out _,out _,out _))return null;
            return new(id,parent,ShellApplicationIds.NormalizeExecutablePath(path),created);
        }
        finally{Kernel32.CloseHandle(process);}
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    private unsafe struct ProcessEntry
    {
        public uint Size,Usage,Id;public UIntPtr DefaultHeap;public uint ModuleId,Threads,ParentId;public int Priority;public uint Flags;
        // Inline PROCESSENTRY32W.szExeFile. Don't marshal every process name
        // into a string when walking parent IDs or comparing a small pin list.
        private fixed char _name[260];
        public bool Matches(HashSet<string> candidates)
        {
            fixed (char* ptr = _name)
            {
                var name = new ReadOnlySpan<char>(ptr, 260);
                int end = name.IndexOf('\0');
                return candidates.GetAlternateLookup<ReadOnlySpan<char>>()
                    .Contains(end < 0 ? name : name[..end]);
            }
        }
    }
    [DllImport("kernel32.dll",SetLastError=true)]private static extern IntPtr CreateToolhelp32Snapshot(uint flags,uint processId);
    [DllImport("kernel32.dll",EntryPoint="Process32FirstW",CharSet=CharSet.Unicode)]private static extern bool Process32First(IntPtr snapshot,ref ProcessEntry entry);
    [DllImport("kernel32.dll",EntryPoint="Process32NextW",CharSet=CharSet.Unicode)]private static extern bool Process32Next(IntPtr snapshot,ref ProcessEntry entry);
    [DllImport("kernel32.dll")]private static extern bool GetProcessTimes(IntPtr process,out long creation,out long exit,out long kernel,out long user);
}
