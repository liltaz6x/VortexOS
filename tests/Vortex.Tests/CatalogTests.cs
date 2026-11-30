using System.Runtime.InteropServices;
using Vortex.Core;
using Vortex.Recovery;

namespace Vortex.Tests;

public class CatalogTests
{
    [Fact]
    public void ChecksWindowsBuildEditionArchitectureRevisionAndSupportDate()
    {
        var today = new DateOnly(2026, 11, 30);
        var catalog = new CompatibilityCatalog([new(26200, "25H2", "Professional", Architecture.X64, today.AddDays(-1),
            [new(99, today, "synthetic-VM", ["test.alpha"])], "test")]);
        var compatible = catalog.Evaluate(TestData.System(), today);
        Assert.True(compatible.CanApply("test.alpha"));
        Assert.True(compatible.SecuritySupportEnded);
        Assert.Equal(MatchState.DiagnosticOnly, catalog.Evaluate(TestData.System(revision: 100), today).State);
        Assert.Equal(MatchState.Unknown, catalog.Evaluate(TestData.System(edition: "Core"), today).State);
        Assert.Equal(MatchState.Unknown, catalog.Evaluate(TestData.System(build: 12345), today).State);
        Assert.Equal(MatchState.Unknown, catalog.Evaluate(TestData.System(architecture: Architecture.Arm64), today).State);
    }

    [Fact]
    public async Task ImportsEveryBundledEditionAndCandidateManifest()
    {
        var root = FindRoot();
        var catalog = await PlaybookCatalog.LoadAsync(Path.Combine(root, "playbooks"));
        Assert.Equal(Enum.GetValues<Edition>().Length, catalog.Editions.Count);
        Assert.Contains("power.balanced", catalog.Operations.Keys);
        Assert.True(catalog.Operations["appearance.vortex"].RuntimeGuarded);
        Assert.True(catalog.Operations["power.balanced"].RuntimeGuarded);
        Assert.False(catalog.Operations["visual.reduce-window-animation"].RuntimeGuarded);
        var compatibility = await CompatibilityCatalog.LoadAsync(Path.Combine(root, "compatibility"));
        Assert.Equal(MatchState.DiagnosticOnly, compatibility.Evaluate(TestData.System(), new(2026, 11, 30)).State);
    }

    [Fact]
    public void DependenciesAreOrderedAndMissingSelectionsRejected()
    {
        var parent = TestData.Operation("parent", "first");
        var child = TestData.Operation("child", "second", "parent");
        var catalog = TestData.Catalog(child, parent);
        Assert.Equal(new[] { "parent", "child" }, catalog.Order(Edition.Hybrid, ["child", "parent"]).Select(item => item.Id));
        Assert.Throws<InvalidDataException>(() => catalog.Order(Edition.Hybrid, ["child"]));
    }

    [Theory]
    [InlineData(Risk.Moderate, Privilege.CurrentUser)]
    [InlineData(Risk.Low, Privilege.Administrator)]
    public void RuntimeGuardedOperationsMustBeLowRiskCurrentUser(Risk risk, Privilege privilege)
    {
        var operation = TestData.RuntimeGuardedOperation() with { Risk = risk, Privilege = privilege };
        Assert.Throws<InvalidDataException>(() => TestData.Catalog(operation));
    }

    [Fact]
    public void RejectsCyclicPlaybook()
    {
        var left = TestData.Operation("left", "first", "right");
        var right = TestData.Operation("right", "second", "left");
        Assert.Throws<InvalidDataException>(() => TestData.Catalog(left, right));
    }

    [Fact]
    public async Task RejectsNumericEnumAndUnknownJsonProperties()
    {
        using var scratch = new Scratch();
        var path = scratch.PathFor("config.json");
        await File.WriteAllTextAsync(path, """{"edition":0,"profile":"Balanced","selection":[],"schema":1}""");
        await Assert.ThrowsAsync<System.Text.Json.JsonException>(() => ConfigurationStore.ImportAsync(path));
        await File.WriteAllTextAsync(path, """{"edition":"Hybrid","profile":"Balanced","selection":[],"schema":1,"command":"untrusted"}""");
        await Assert.ThrowsAsync<System.Text.Json.JsonException>(() => ConfigurationStore.ImportAsync(path));
    }

    [Fact]
    public async Task CanSwitchEditionAndProfileAndRetainsPreviousConfiguration()
    {
        using var scratch = new Scratch();
        var store = new ConfigurationStore(scratch.Directory);
        var gaming = new VortexConfiguration(Edition.Gaming, Profile.Gaming, []);
        var hybrid = new VortexConfiguration(Edition.Hybrid, Profile.Development, []);
        await store.SaveAsync(gaming);
        await store.SaveAsync(hybrid);
        var current = await store.LoadAsync();
        Assert.Equal(Edition.Hybrid, current.Edition);
        Assert.Equal(Profile.Development, current.Profile);
        Assert.Equal(Profile.Gaming, (await ConfigurationStore.ImportAsync(scratch.PathFor("configuration.previous.json"))).Profile);
        await Assert.ThrowsAsync<InvalidDataException>(() => store.SaveAsync(gaming with { Profile = Profile.Development }));
        Assert.Equal(Edition.Gaming, (await store.RestorePreviousAsync())?.Edition);
        Assert.Equal(Profile.Gaming, (await store.LoadAsync()).Profile);
    }

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "VortexOS.slnx"))) return directory.FullName;
        throw new DirectoryNotFoundException("Repository root is missing.");
    }
}
