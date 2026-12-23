namespace CedroModernDock.Tests;

using System.Text.Json;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Persistence;

/// <summary>Persistent identity is independent of label, path, order, and cached pixels.</summary>
public sealed class ReaIconPersistenceTests : IDisposable
{
    private readonly string _testRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "ZerioIconTests"));
    private readonly string _directory;
    private string ConfigPath => Path.Combine(_directory, "config.json");

    public ReaIconPersistenceTests()
    {
        _directory = Path.Combine(_testRoot, "repository-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
    }

    [Fact]
    public void SaveAssignsDistinctPersistentIdsToEveryItemAndPreservesMixedOrder()
    {
        var repository = new JsonDockRepository(ConfigPath);
        var model = new DockModel
        {
            Items = new()
            {
                new DockProgramItemModel("Editor", @"C:\NotInstalled\editor.exe"),
                new DockFolderItemModel("Projects", @"C:\NotMounted\Projects"),
                new DockWindowsModuleItemModel("Computer", "mypc"),
                new DockSettingsItemModel()
            }
        };

        repository.SaveChecked(model);
        var firstIds = ReadIds();
        Assert.Equal(4, firstIds.Distinct().Count());
        Assert.Equal(new[] { "Editor", "Projects", "Computer", "Settings" }, ReadLabels());

        repository.SaveChecked(new JsonDockRepository(ConfigPath).Load());
        Assert.Equal(firstIds, ReadIds());
        Assert.Equal(new[] { "Editor", "Projects", "Computer", "Settings" }, ReadLabels());
    }

    [Fact]
    public void LoadingLegacyItemsPersistsMigrationBeforeAnyLaterUserMutation()
    {
        File.WriteAllText(ConfigPath, """
        {
          "items": [
            { "@type": "programItem", "label": "Editor", "path": "C:\\Missing\\editor.exe" },
            { "@type": "folderItem", "label": "Archive", "path": "Z:\\Offline\\Archive" }
          ],
          "iconsSize": 48
        }
        """);

        var loaded = new JsonDockRepository(ConfigPath).Load();
        var migratedIds = ReadIds();
        Assert.Equal(2, migratedIds.Length);
        Assert.Equal(new[] { "Editor", "Archive" }, loaded.Items.Select(item => item.Label));
        Assert.Equal(@"Z:\Offline\Archive", loaded.Items[1].Path);
        Assert.Equal(48, loaded.IconsSize);

        // A restart before any edit must not assign new identities.
        new JsonDockRepository(ConfigPath).Load();
        Assert.Equal(migratedIds, ReadIds());

        loaded.Items[0].Label = "Renamed editor";
        loaded.Items[0].Path = @"D:\Moved\editor.exe";
        new JsonDockRepository(ConfigPath).SaveChecked(loaded);
        Assert.Equal(migratedIds, ReadIds());
        Assert.Equal("Renamed editor", new JsonDockRepository(ConfigPath).Load().Items[0].Label);
    }

    [Fact]
    public void MigrationRepairsDuplicateAndEmptyIdsWithoutChangingTheFirstValidIdentity()
    {
        const string retained = "319f670a-2d34-4a2b-ac5d-df1c898d2f7a";
        File.WriteAllText(ConfigPath, """
        {
          "items": [
            { "@type": "programItem", "id": "319f670a-2d34-4a2b-ac5d-df1c898d2f7a", "label": "First", "path": "C:\\A.exe" },
            { "@type": "folderItem", "id": "319f670a-2d34-4a2b-ac5d-df1c898d2f7a", "label": "Second", "path": "C:\\Folder" },
            { "@type": "settingsItem", "id": "00000000-0000-0000-0000-000000000000", "label": "Third" }
          ]
        }
        """);

        var loaded = new JsonDockRepository(ConfigPath).Load();
        var ids = ReadIds();
        Assert.Equal(Guid.Parse(retained), ids[0]);
        Assert.Equal(3, ids.Distinct().Count());
        Assert.Equal(new[] { "First", "Second", "Third" }, loaded.Items.Select(item => item.Label));

        new JsonDockRepository(ConfigPath).Load();
        Assert.Equal(ids, ReadIds());
    }

    [Fact]
    public void CorruptPrimaryRecoversPriorValidPinsAndPreservesTheDamagedBytes()
    {
        var repository = new JsonDockRepository(ConfigPath);
        var prior = new DockModel
        {
            Items = new() { new DockProgramItemModel("Saved pin", @"C:\Apps\saved.exe") },
            IconsSize = 52
        };
        repository.SaveChecked(prior);
        // The second save establishes a previous valid snapshot independently
        // of whichever filename the repository uses for its recovery material.
        repository.SaveChecked(new DockModel
        {
            Items = new() { new DockFolderItemModel("Later pin", @"C:\Later") },
            IconsSize = 60
        });
        const string damaged = "{\"items\":[{\"@type\":\"programItem\",\"label\":\"interrupted write";
        File.WriteAllText(ConfigPath, damaged);

        var recovering = new JsonDockRepository(ConfigPath);
        var recovered = recovering.Load();

        Assert.False(recovering.WasDefaultCreated);
        var item = Assert.Single(recovered.Items);
        Assert.Equal("Saved pin", item.Label);
        Assert.Equal(@"C:\Apps\saved.exe", item.Path);
        Assert.Equal(52, recovered.IconsSize);
        Assert.Contains(Directory.EnumerateFiles(_directory, "*", SearchOption.AllDirectories),
            file => !string.Equals(file, ConfigPath, StringComparison.OrdinalIgnoreCase)
                && File.ReadAllText(file) == damaged);
    }

    [Fact]
    public void FileReferenceTracksARenamedPinWithoutChangingItsPersistentIdentity()
    {
        string original=Path.Combine(_directory,"source.exe"),moved=Path.Combine(_directory,"renamed.exe");File.WriteAllText(original,"fixture");
        var repository=new JsonDockRepository(ConfigPath);repository.SaveChecked(new DockModel{Items=new(){new DockProgramItemModel("Fixture",original)}});
        var ids=ReadIds();File.Move(original,moved);
        var loaded=new JsonDockRepository(ConfigPath).Load();
        Assert.Equal(moved,loaded.Items[0].Path);Assert.Equal(ids,ReadIds());
        File.Delete(moved);var missing=new JsonDockRepository(ConfigPath).Load();Assert.Single(missing.Items);Assert.Equal(moved,missing.Items[0].Path);
    }

    private Guid[] ReadIds()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(ConfigPath));
        return document.RootElement.GetProperty("items").EnumerateArray().Select(item =>
        {
            Assert.True(item.TryGetProperty("id", out var id), "Every persisted item needs a stable id.");
            Assert.True(Guid.TryParse(id.GetString(), out var value), "Persisted id must be a GUID.");
            Assert.NotEqual(Guid.Empty, value);
            return value;
        }).ToArray();
    }

    private string?[] ReadLabels()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(ConfigPath));
        return document.RootElement.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("label").GetString()).ToArray();
    }

    public void Dispose()
    {
        // The only recursive cleanup is this test's unique, canonical directory.
        string target = Path.GetFullPath(_directory);
        if (!target.StartsWith(_testRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Test cleanup escaped its dedicated root.");
        if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
    }
}