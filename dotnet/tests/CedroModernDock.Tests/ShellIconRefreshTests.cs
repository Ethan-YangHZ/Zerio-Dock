using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CedroModernDock.Core.Application;
using CedroModernDock.Core.Domain;
using CedroModernDock.Core.Models;
using CedroModernDock.Infrastructure.Windows.Persistence;
using CedroModernDock.ViewModels;
using DrawingBitmap = System.Drawing.Bitmap;
using DrawingColor = System.Drawing.Color;
using DrawingGraphics = System.Drawing.Graphics;
using ImageFormat = System.Drawing.Imaging.ImageFormat;

namespace CedroModernDock.Tests;

public class ShellIconRefreshTests
{
    [AvaloniaFact]
    public void ShortcutKeepsShellSourceIconInsteadOfExecutableIcon()
    {
        using var fixture=new Fixture(".lnk",application:Fixture.FirstApplication);
        var vm=fixture.Vm.Items[1];
        Assert.Equal(new PixelSize(23,29),vm.OriginalIcon!.PixelSize);
        Assert.Equal(Fixture.FirstApplication,vm.ExecutablePath);
    }
    [AvaloniaFact]
    public async Task ManualRefreshChangesOnlyImagesAndKeepsAllPinnedRecordsAndViewModels()
    {
        using var fixture=new Fixture(".lnk",application:Fixture.FirstApplication);
        var models=fixture.Dock.GetItems().ToArray();var views=fixture.Vm.Items.ToArray();
        fixture.Vm.RefreshShellIcons();await AssertIconSizeAsync(views[1],new PixelSize(23,29));
        Assert.Equal(models,fixture.Dock.GetItems());Assert.Equal(views,fixture.Vm.Items);
        Assert.Equal(Fixture.FirstApplication,views[1].ExecutablePath);
    }
    [AvaloniaTheory]
    [InlineData(".txt")]
    [InlineData(".lnk")]
    public async Task LegacyCustomIconIsIgnoredAndShellIconKeepsViewModelAndOrder(string extension)
    {
        using var f = new Fixture(extension, custom: true);
        var originalOrder = f.Vm.Items.ToArray();
        var vm = f.Vm.Items[1];
        Assert.Equal(new PixelSize(23, 29), vm.Icon!.PixelSize);
        var customBitmap = vm.Icon;

        f.Shell.CustomIconPath = null;
        f.Dock.SaveChangesChecked();
        f.Vm.UpdateDockUI();
        await AssertIconSizeAsync(vm, new PixelSize(23, 29));

        Assert.Same(customBitmap, vm.Icon);
        Assert.Equal(originalOrder, f.Vm.Items);
        Assert.Same(vm, f.Vm.Items[1]);
        Assert.Null(((DockFolderItemModel)f.Repository.Load().Items[1]).CustomIconPath);
        Assert.Equal("Private test source", File.ReadAllText(f.Shell.Path));
    }

    [AvaloniaFact]
    public async Task ChangedShortcutTargetRefreshesTheCachedApplicationIconAndPreservesViewModelAndOrder()
    {
        using var f = new Fixture(".lnk", application: Fixture.FirstApplication);
        var originalOrder = f.Vm.Items.ToArray();
        var vm = f.Vm.Items[1];
        Assert.Equal(new PixelSize(23, 29), vm.Icon!.PixelSize);
        var firstBitmap = vm.Icon;

        f.Shell.ApplicationPath = Fixture.SecondApplication;
        f.Dock.SaveChangesChecked();
        f.Vm.UpdateDockUI();
        await AssertIconSizeAsync(vm, new PixelSize(23, 29));

        Assert.NotSame(firstBitmap, vm.Icon); // identity refresh reloads the same correct source icon
        Assert.Equal(originalOrder, f.Vm.Items);
        Assert.Same(vm, f.Vm.Items[1]);
        Assert.Equal(Fixture.SecondApplication, vm.ExecutablePath);
        Assert.True(vm.ShowIndicator);
        Assert.Equal(Fixture.SecondApplication, ((DockFolderItemModel)f.Repository.Load().Items[1]).ApplicationPath);
        Assert.Equal("Private test source", File.ReadAllText(f.Shell.Path));
    }

    private static async Task AssertIconSizeAsync(DockItemViewModel vm, PixelSize expected)
    {
        // A cache miss may legitimately finish on the existing background icon loader.
        // Repeatedly drain posted results without starting a Dock window or its watcher.
        for (int i = 0; i < 50 && vm.Icon?.PixelSize != expected; i++)
        {
            await Task.Delay(20);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.NotNull(vm.Icon);
        Assert.Equal(expected, vm.Icon.PixelSize);
        Assert.Equal(expected, vm.OriginalIcon!.PixelSize);
    }

    private static string CreatePrivateDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), "shell-icon-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void WritePng(string path, int width, int height, DrawingColor color)
    {
        using var bitmap = new DrawingBitmap(width, height);
        using (var graphics = DrawingGraphics.FromImage(bitmap)) graphics.Clear(color);
        bitmap.Save(path, ImageFormat.Png);
    }

    private static void WritePngIcon(string path)
    {
        // Windows supports PNG-compressed ICO image entries. Generate a real ICO
        // directory and payload without using GUI controls or borrowed user files.
        using var bitmap = new DrawingBitmap(32, 32);
        using (var graphics = DrawingGraphics.FromImage(bitmap)) graphics.Clear(DrawingColor.CornflowerBlue);
        using var png = new MemoryStream();
        bitmap.Save(png, ImageFormat.Png);
        using var output = File.Create(path);
        using var writer = new BinaryWriter(output);
        writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)1);
        writer.Write((byte)32); writer.Write((byte)32); writer.Write((byte)0); writer.Write((byte)0);
        writer.Write((ushort)1); writer.Write((ushort)32);
        writer.Write((uint)png.Length); writer.Write((uint)22);
        writer.Write(png.ToArray());
    }

    private sealed class Fixture : IDisposable
    {
        public const string FirstApplication = @"D:\private-icon-fixture\first.exe";
        public const string SecondApplication = @"D:\private-icon-fixture\second.exe";
        public JsonDockRepository Repository { get; }
        public DockService Dock { get; }
        public MainWindowViewModel Vm { get; }
        public DockFolderItemModel Shell { get; }
        public Fixture(string extension, string? application = null, bool custom = false)
        {
            string directory = CreatePrivateDirectory();
            string fileIcon = Path.Combine(directory, "file-cache.png");
            string firstIcon = Path.Combine(directory, "first-app-cache.png");
            string secondIcon = Path.Combine(directory, "second-app-cache.png");
            string customIcon = Path.Combine(directory, "custom.png");
            WritePng(fileIcon, 23, 29, DrawingColor.ForestGreen);
            WritePng(firstIcon, 31, 37, DrawingColor.DarkOrange);
            WritePng(secondIcon, 41, 43, DrawingColor.RoyalBlue);
            WritePng(customIcon, 11, 13, DrawingColor.Crimson);
            string source = Path.Combine(directory, "private-source" + extension);
            File.WriteAllText(source, "Private test source");
            Repository = new JsonDockRepository(Path.Combine(directory, "private-config.json"));
            Repository.SaveChecked(new DockModel
            {
                DesktopSyncEnabled = false,


                Items = new()
                {
                    new DockSettingsItemModel(),
                    new DockFolderItemModel("Private source", source)
                    { ApplicationPath = application, CustomIconPath = custom ? customIcon : null },
                    new DockProgramItemModel("Tail", FirstApplication)
                }
            });
            Dock = new DockService(Repository);
            Shell = (DockFolderItemModel)Dock.GetItems()[1];
            var services = new AppServices(Dock, new DockAppearanceService(Dock),
                new DockPositioningService(Dock, new ScreenProvider()),
                new DockItemActionService(new NoLaunch(), new NoLaunch(), new NoLaunch()),
                new WindowPreviewService(new NoWindows()),
                new CachedIcons(fileIcon, firstIcon, secondIcon), new LocalizationService(Dock));
            Vm = new MainWindowViewModel(services);
            Vm.UpdateDockUI();
            Dispatcher.UIThread.RunJobs();
        }
        public void Dispose() => Vm.Shutdown(); // Keep private evidence; do not delete files.
    }
    private sealed class CachedIcons(string fileIcon, string firstIcon, string secondIcon) : IIconGateway
    {
        public string? ResolveProgramIcon(string path) => string.Equals(path, Fixture.SecondApplication, StringComparison.OrdinalIgnoreCase) ? secondIcon : firstIcon;
        public string? ResolveFolderIcon(string path) => fileIcon;
        public void CacheProgramIcon(string path) { }
        public void CacheFolderIcon(string path) { }
    }
    private sealed class ScreenProvider : IScreenBoundsProvider
    {
        public ScreenBounds GetPrimaryScreenBounds() => new(0, 0, 1920, 1080);
    }
    private sealed class NoWindows : IWindowQueryGateway
    {
        public List<WindowInfo> FindOpenWindows(string? path) => new();
        public List<RunningWindowInfo> FindTaskbarWindows() => new();
        public void Activate(WindowInfo window) { }
        public void Close(WindowInfo window) { }
    }
    private sealed class NoLaunch : IProgramLauncher, IFolderLauncher, IWindowsModuleLauncher
    {
        public bool Launch(string path, string label) => throw new InvalidOperationException("An icon refresh must not launch an application.");
        void IFolderLauncher.Launch(string path, string label) => throw new InvalidOperationException();
        void IWindowsModuleLauncher.Launch(string path, string label) => throw new InvalidOperationException();
    }
}