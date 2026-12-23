using System.Reflection;
using ApplicationIdentity = CedroModernDock.Core.Application.ApplicationIdentity;

namespace CedroModernDock.Tests;

public class ShellApplicationIdentityMapTests
{
    [Fact]
    public void ShortcutAppIdMapsToStableIdentityWithoutDisplayNames()
    {
        var map = Create();
        Register(map, @"D:\shortcuts\renamed.lnk", @"D:\launcher\entry.exe", "Vendor.App.One");
        Update(map, (@"D:\runtime\program.exe", "Vendor.App.One"));
        Assert.Equal("shell-app-id:Vendor.App.One", Resolve(map, @"D:\shortcuts\renamed.lnk"));
    }

    [Fact]
    public void DifferentAppIdsAreNotMergedEvenWhenTheyShareAPublisher()
    {
        var map = Create();
        Register(map, @"D:\shortcuts\first.lnk", @"D:\vendor\launch-one.exe", "Vendor.One");
        Register(map, @"D:\shortcuts\second.lnk", @"D:\vendor\launch-two.exe", "Vendor.Two");
        Update(map, (@"D:\vendor\one.exe", "Vendor.One"), (@"D:\vendor\two.exe", "Vendor.Two"));
        Assert.Equal("shell-app-id:Vendor.One", Resolve(map, @"D:\shortcuts\first.lnk"));
        Assert.Equal("shell-app-id:Vendor.Two", Resolve(map, @"D:\shortcuts\second.lnk"));
    }

    [Fact]
    public void ExplorerBrokerTargetMapsOnlyTheShortcutAndDoesNotHijackExplorer()
    {
        var map = Create();
        Register(map, @"D:\shortcuts\store-app.lnk", @"C:\Windows\explorer.exe", "Package.App");
        Update(map, (@"D:\packages\actual-app.exe", "Package.App"));
        Assert.Equal("shell-app-id:Package.App", Resolve(map, @"D:\shortcuts\store-app.lnk"));
        Assert.Null(Resolve(map, @"C:\Windows\explorer.exe"));
    }

    [Fact]
    public void ReregisteringShortcutReplacesItsPreviousAppIdAssociation()
    {
        var map = Create();
        const string source = @"D:\shortcuts\mutable.lnk";
        Register(map, source, @"D:\first\launcher.exe", "Vendor.First");
        Update(map, (@"D:\first\runtime.exe", "Vendor.First"), (@"D:\second\runtime.exe", "Vendor.Second"));
        Assert.Equal("shell-app-id:Vendor.First", Resolve(map, source));
        Register(map, source, @"D:\second\launcher.exe", "Vendor.Second");
        Assert.Equal("shell-app-id:Vendor.Second", Resolve(map, source));
        Register(map, source, @"D:\plain\launcher.exe", null);
        Assert.Null(Resolve(map, source));
    }

    [Fact]
    public void MultipleRuntimePathsForOneIdKeepTheSameExplicitIdentity()
    {
        var map = Create();
        const string first = @"D:\runtime\one.exe";
        const string second = @"D:\runtime\two.exe";
        Register(map, @"D:\shortcuts\app.lnk", @"D:\launcher\app.exe", "Vendor.Multi");
        Update(map, (first, "Vendor.Multi"), (second, "Vendor.Multi"));
        var selected = Resolve(map, @"D:\shortcuts\app.lnk");
        Assert.Equal("shell-app-id:Vendor.Multi", selected);
        Update(map, (second, "Vendor.Multi"), (first, "Vendor.Multi"));
        Assert.Equal(selected, Resolve(map, @"D:\shortcuts\app.lnk"));
    }

    [Fact]
    public void MissingAppIdDoesNotPreventAnIndependentSignedLauncherFallback()
    {
        var map = Create();
        Register(map, @"D:\shortcuts\plain.lnk", @"D:\launcher\plain.exe", null);
        Update(map, (@"D:\launcher\app\plain.exe", null));
        Assert.Null(Resolve(map, @"D:\shortcuts\plain.lnk"));
        Assert.Null(Resolve(map, @"D:\launcher\plain.exe"));
    }

    [Fact]
    public void SharedShortcutTargetWithDistinctAppIdsDoesNotCreateAGlobalExecutableAlias()
    {
        var map = Create();
        const string broker = @"D:\vendor\shared-host.exe";
        Register(map, @"D:\shortcuts\one.lnk", broker, "Vendor.One");
        Register(map, @"D:\shortcuts\two.lnk", broker, "Vendor.Two");
        Update(map, (@"D:\runtime\one.exe", "Vendor.One"), (@"D:\runtime\two.exe", "Vendor.Two"));
        Assert.Equal("shell-app-id:Vendor.One", Resolve(map, @"D:\shortcuts\one.lnk"));
        Assert.Equal("shell-app-id:Vendor.Two", Resolve(map, @"D:\shortcuts\two.lnk"));
        Assert.Null(Resolve(map, broker));
    }

    [Fact]
    public void ExplicitRuntimeAppIdCanResolveAnOtherwiseAmbiguousBrokerPath()
    {
        var map = Create();
        const string broker = @"D:\vendor\shared-host.exe";
        Register(map, @"D:\shortcuts\one.lnk", broker, "Vendor.One");
        Register(map, @"D:\shortcuts\two.lnk", broker, "Vendor.Two");
        Update(map, (broker, "Vendor.One"), (@"D:\runtime\two.exe", "Vendor.Two"));
        Assert.Equal("shell-app-id:Vendor.One", Resolve(map, broker));
        Assert.Equal("shell-app-id:Vendor.One", Resolve(map, @"D:\shortcuts\one.lnk"));
        Assert.Equal("shell-app-id:Vendor.Two", Resolve(map, @"D:\shortcuts\two.lnk"));
    }

    [Fact]
    public void AnAbsentExplicitShortcutIdCannotMatchAnotherRunningApplicationAtItsTarget()
    {
        var map=Create();
        Register(map,@"D:\shortcuts\one.lnk",@"D:\vendor\host.exe","Vendor.One");
        Update(map,(@"D:\vendor\host.exe","Vendor.Two"));
        Assert.NotEqual(@"D:\vendor\host.exe",Resolve(map,@"D:\shortcuts\one.lnk"));
    }
    [Fact]
    public void DistinctExplicitAppIdsSharingOneRunningHostKeepDistinctShortcutIdentities()
    {
        var map = Create();
        const string host = @"D:\vendor\host.exe";
        const string firstSource = @"D:\shortcuts\one.lnk";
        const string secondSource = @"D:\shortcuts\two.lnk";
        Register(map, firstSource, host, "Vendor.One");
        Register(map, secondSource, host, "Vendor.Two");
        Update(map, (host, "Vendor.One"), (host, "Vendor.Two"));
        var first = Resolve(map, firstSource);
        var second = Resolve(map, secondSource);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void DistinctExplicitAppIdsSharingOneIdleHostKeepDistinctShortcutIdentities()
    {
        var map = Create();
        const string host = @"D:\vendor\host.exe";
        const string firstSource = @"D:\shortcuts\one.lnk";
        const string secondSource = @"D:\shortcuts\two.lnk";
        Register(map, firstSource, host, "Vendor.One");
        Register(map, secondSource, host, "Vendor.Two");
        Update(map);
        var first = Resolve(map, firstSource);
        var second = Resolve(map, secondSource);
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first, second);
    }
    private static object Create()
    {
        var type = typeof(ApplicationIdentity).Assembly.GetType("CedroModernDock.Core.Application.ShellApplicationIdentityMap");
        Assert.NotNull(type);
        return Activator.CreateInstance(type)!;
    }
    private static void Register(object map, string source, string? target, string? appId)
    {
        var method = map.GetType().GetMethod("RegisterShortcut", BindingFlags.Instance | BindingFlags.Public);
        Assert.NotNull(method);
        method.Invoke(map, new object?[] { source, target, appId });
    }
    private static void Update(object map, params (string Executable, string? AppId)[] windows)
    {
        var method = map.GetType().GetMethod("UpdateWindows", BindingFlags.Instance | BindingFlags.Public);
        Assert.NotNull(method);
        method.Invoke(map, new object[] { windows });
    }
    private static string? Resolve(object map, string path)
    {
        var method = map.GetType().GetMethod("TryResolve", BindingFlags.Instance | BindingFlags.Public);
        Assert.NotNull(method);
        object?[] parameters = { path, null };
        bool found = (bool)method.Invoke(map, parameters)!;
        if (!found) return null;
        Assert.IsType<string>(parameters[1]);
        return (string)parameters[1]!;
    }
}