using CedroModernDock.Core.Application;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Persistence;
namespace CedroModernDock.Tests;
public class FolderCustomizationTests
{
    [Fact]
    public void CustomIconPersistsAlongsideOriginalFolderPathAndLabel()
    {
        string root = Path.Combine(Path.GetTempPath(), "CedroV2Tests", Guid.NewGuid().ToString("N"));
        var repository = new JsonDockRepository(Path.Combine(root, "config.json"));
        var folder = new DockFolderItemModel("学习", @"D:\Study") { CustomIconPath = @"D:\Private\custom.png" };
        repository.SaveChecked(new DockModel { Items = new() { folder } });
        var restored = Assert.IsType<DockFolderItemModel>(Assert.Single(repository.Load().Items));
        Assert.Equal(folder.Path, restored.Path);
        Assert.Equal(folder.Label, restored.Label);
        Assert.Equal(folder.CustomIconPath, restored.CustomIconPath);
    }
}