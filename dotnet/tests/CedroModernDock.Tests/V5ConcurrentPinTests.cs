using System.Reflection;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
namespace CedroModernDock.Tests;
public class V5ConcurrentPinTests
{
    [Fact]
    public async Task ANewPayloadPinDuringIdentityPreparationPreventsASecondLauncherPin()
    {
        const string root=@"D:\fixture\app.exe",payload=@"D:\fixture\latest\app.exe";
        var repository=new MemoryRepository(new DockModel{Items=new()});
        var dock=new DockService(repository);var gateway=new DelayedGateway();var service=new WindowPreviewService(gateway);
        var method=typeof(WindowPreviewService).GetMethod("PreparePinningIdentitiesAsync");
        var pending=method!=null
            ? (Task<IReadOnlyDictionary<string,string?>>)method.Invoke(service,new object[]{dock,new[]{root}})!
            : service.PrepareExecutableIdentitiesAsync(new[]{root});
        dock.AddItem(new DockProgramItemModel("Existing payload",payload));
        gateway.Release();
        var identities=await pending;
        Assert.True(identities.ContainsKey(payload),"The map must include a pin added while preparation was pending.");
        string? Identity(string? path)=>path!=null&&identities.TryGetValue(path,out var identity)?identity:path;
        Assert.False(new DockPinningService(dock,Identity).PinProgram(root,"Launcher"));
        Assert.Equal(payload,Assert.Single(repository.Model.Items.OfType<DockProgramItemModel>()).ExecutablePath);
    }
    private sealed class DelayedGateway:IWindowQueryGateway
    {
        private readonly TaskCompletionSource<IReadOnlyDictionary<string,string?>> _first=new(TaskCreationOptions.RunContinuationsAsynchronously);
        private string[] _firstPaths=Array.Empty<string>();private int _calls;
        public Task<IReadOnlyDictionary<string,string?>> PrepareExecutableIdentitiesAsync(IEnumerable<string> paths)
        {
            var snapshot=paths.ToArray();
            if(Interlocked.Increment(ref _calls)==1){_firstPaths=snapshot;return _first.Task;}
            return Task.FromResult<IReadOnlyDictionary<string,string?>>(Map(snapshot));
        }
        public void Release()=>_first.SetResult(Map(_firstPaths));
        private Dictionary<string,string?> Map(IEnumerable<string> paths)=>paths.ToDictionary(path=>path,path=>ResolveExecutableIdentity(path),StringComparer.OrdinalIgnoreCase);
        public string? ResolveExecutableIdentity(string? path)=>path==@"D:\fixture\latest\app.exe"?@"D:\fixture\app.exe":path;
        public List<WindowInfo> FindOpenWindows(string? path)=>new();
        public List<RunningWindowInfo> FindTaskbarWindows()=>new();
        public void Activate(WindowInfo window)=>throw new InvalidOperationException();
        public void Close(WindowInfo window)=>throw new InvalidOperationException();
    }
    private sealed class MemoryRepository(DockModel model):IDockRepository
    {
        public DockModel Model=>model;public DockModel Load()=>model;public void Save(DockModel value){}
    }
}