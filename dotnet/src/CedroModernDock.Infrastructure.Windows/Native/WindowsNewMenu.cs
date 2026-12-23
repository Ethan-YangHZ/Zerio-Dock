using System.Runtime.InteropServices;
using System.Text;

namespace CedroModernDock.Infrastructure.Windows.Native;

/// <summary>Hosts Windows' own New handler, including installed ShellNew templates and command handlers.</summary>
public static class WindowsNewMenu
{
    public sealed record Entry(string Label,uint Command,bool Enabled,bool Separator,IReadOnlyList<Entry> Children);
    public static Session Open(IntPtr owner,string directory)=>new(owner,directory);
    public sealed class Session:IDisposable
    {
        private IntPtr _pidl,_menu;
        private object? _handler;
        private readonly IntPtr _owner;
        private readonly HashSet<uint> _commands=new();
        public IReadOnlyList<Entry> Entries {get;private set;}=Array.Empty<Entry>();
        internal Session(IntPtr owner,string directory)
        {
            _owner=owner;
            if(!Directory.Exists(directory))throw new DirectoryNotFoundException(directory);
            try
            {
                Marshal.ThrowExceptionForHR(SHParseDisplayName(directory,IntPtr.Zero,out _pidl,0,out _));
                _handler=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("D969A300-E7FF-11D0-A93B-00A0C90F2719"),true)!)!;
                ((IShellExtInit)_handler).Initialize(_pidl,IntPtr.Zero,IntPtr.Zero);
                var context=(IContextMenu3)_handler;
                _menu=CreatePopupMenu();if(_menu==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
                Marshal.ThrowExceptionForHR(context.QueryContextMenu(_menu,0,1,0x7FFF,0));
                var submenu=GetSubMenu(_menu,0);
                Entries=Read(context,submenu!=IntPtr.Zero?submenu:_menu,0);
            }
            catch{Dispose();throw;}
        }
        private IReadOnlyList<Entry> Read(IContextMenu3 context,IntPtr menu,int depth)
        {
            if(depth>8)throw new InvalidOperationException("系统新建菜单嵌套过深。");
            context.HandleMenuMsg2(0x117,menu,IntPtr.Zero,out _);
            var result=new List<Entry>();
            for(int i=0;i<GetMenuItemCount(menu);i++)
            {
                uint state=GetMenuState(menu,(uint)i,0x400),id=GetMenuItemID(menu,i);
                bool enabled=(state&3)==0;
                var text=new StringBuilder(1024);GetMenuString(menu,(uint)i,text,text.Capacity,0x400);
                var child=GetSubMenu(menu,i);
                bool separator=child==IntPtr.Zero&&(state&0x800)!=0;
                var children=child==IntPtr.Zero?Array.Empty<Entry>():Read(context,child,depth+1);
                if(child==IntPtr.Zero&&!separator&&enabled&&id>=1&&id<=0x7FFF)_commands.Add(id);
                result.Add(new(text.ToString().Split('\t')[0].Replace("&&","\0").Replace("&","").Replace("\0","&"),id,enabled,separator,children));
            }
            return result;
        }
        public void Execute(uint selected)
        {
            ObjectDisposedException.ThrowIf(_handler==null,this);
            if(!_commands.Contains(selected))throw new ArgumentOutOfRangeException(nameof(selected));
            var command=new InvokeInfo{Size=Marshal.SizeOf<InvokeInfo>(),Owner=_owner,Verb=(IntPtr)(selected-1),Show=1};
            ((IContextMenu3)_handler).InvokeCommand(ref command);
        }
        public void Dispose()
        {
            if(_menu!=IntPtr.Zero){DestroyMenu(_menu);_menu=IntPtr.Zero;}
            if(_handler!=null){Marshal.FinalReleaseComObject(_handler);_handler=null;}
            if(_pidl!=IntPtr.Zero){Marshal.FreeCoTaskMem(_pidl);_pidl=IntPtr.Zero;}
            _commands.Clear();
        }
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct InvokeInfo
    {
        public int Size;public uint Mask;public IntPtr Owner,Verb,Parameters,Directory;public int Show;public uint HotKey;public IntPtr Icon;
    }
    [ComImport,Guid("000214E8-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellExtInit{void Initialize(IntPtr folder,IntPtr data,IntPtr key);}
    [ComImport,Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu3
    {
        [PreserveSig]int QueryContextMenu(IntPtr menu,uint index,uint first,uint last,uint flags);
        void InvokeCommand(ref InvokeInfo command);
        void GetCommandString(UIntPtr id,uint flags,IntPtr reserved,IntPtr text,uint length);
        [PreserveSig]int HandleMenuMsg(uint message,IntPtr wParam,IntPtr lParam);
        [PreserveSig]int HandleMenuMsg2(uint message,IntPtr wParam,IntPtr lParam,out IntPtr result);
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]private static extern int SHParseDisplayName(string name,IntPtr binding,out IntPtr pidl,uint flags,out uint attributes);
    [DllImport("user32.dll",SetLastError=true)]private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll")]private static extern IntPtr GetSubMenu(IntPtr menu,int position);
    [DllImport("user32.dll")]private static extern int GetMenuItemCount(IntPtr menu);
    [DllImport("user32.dll")]private static extern uint GetMenuItemID(IntPtr menu,int position);
    [DllImport("user32.dll")]private static extern uint GetMenuState(IntPtr menu,uint item,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern int GetMenuString(IntPtr menu,uint item,StringBuilder text,int length,uint flags);
    [DllImport("user32.dll")][return:MarshalAs(UnmanagedType.Bool)]private static extern bool DestroyMenu(IntPtr menu);
}
