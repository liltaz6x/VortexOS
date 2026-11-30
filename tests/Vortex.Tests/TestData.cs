using System.Runtime.InteropServices;
using Vortex.Core;
using Vortex.Engine;

namespace Vortex.Tests;

internal static class TestData
{
    public static SystemReport System(int build = 26200, int revision = 99, string edition = "Professional",
        Architecture architecture = Architecture.X64) => new("Windows 11", edition, "25H2", build, revision,
        architecture, "Test CPU", "AMD", 8, 16L << 30, [new("Test Radeon", "AMD")], [], [],
        Capability.Available, Capability.Available, "2.0", Capability.Available, "On", "Licensed", false);

    public static OperationSpec Operation(string id = "test.alpha", string handler = "test-handler", params string[] dependencies) =>
        new(id, id, "Synthetic operation.", "Test", handler, "on",
            [26200], [Edition.Gaming, Edition.Developer, Edition.Hybrid], Risk.Low, Privilege.CurrentUser, dependencies,
            "Read value", "Write value", "Compare value", "Restore value", false);

    public static OperationSpec RuntimeGuardedOperation(string id = "appearance.vortex", string handler = "test-handler") =>
        Operation(id, handler) with { RuntimeGuarded = true };

    public static PlaybookCatalog Catalog(params OperationSpec[] specs) => new([new(1, Edition.Hybrid, "Test", specs)]);

    public static CompatibilityResult Approval(params string[] ids) =>
        new(MatchState.Validated, "Mock VM result", false, ids.ToHashSet(StringComparer.Ordinal));

    public static VortexConfiguration Configuration(params string[] ids) => new(Edition.Hybrid, Profile.Balanced, ids);
}

internal sealed class Scratch : IDisposable
{
    public string Directory { get; } = Path.Combine(Path.GetTempPath(), "Vortex-tests", Guid.NewGuid().ToString("N"));

    public Scratch() => System.IO.Directory.CreateDirectory(Directory);

    public string PathFor(string name) => Path.Combine(Directory, name);

    public void Dispose() => System.IO.Directory.Delete(Directory, recursive: true);
}

internal sealed class FakeOperation(string key = "test-handler") : IOperationHandler
{
    public string Key => key;
    public Privilege Privilege => Privilege.CurrentUser;
    public string Value { get; set; } = "off";
    public int Writes { get; private set; }
    public bool FailAfterWrite { get; set; }
    public bool IgnoreWrite { get; set; }
    public bool Accepts(string desired) => desired == "on";
    public Task<string> DetectAsync(CancellationToken token) => Task.FromResult(Value);
    public Task<string> ResolveAsync(string desired, CancellationToken token) => Task.FromResult(desired);

    public Task WriteAsync(string value, CancellationToken token)
    {
        Writes++;
        if (!IgnoreWrite) Value = value;
        if (FailAfterWrite && value == "on") throw new IOException("Interrupted Windows write.");
        return Task.CompletedTask;
    }
}
