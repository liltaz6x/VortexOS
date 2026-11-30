using System.Runtime.InteropServices;
using System.Text.Json;
using Vortex.Core;
using Vortex.Engine;
using Vortex.Recovery;
using Vortex.Windows;

const string operationId = "visual.reduce-window-animation";

if (args is [] or ["--help"])
{
    Console.WriteLine("VORTEX OS VM Lab");
    Console.WriteLine("  --probe    Check guest identity and read the window animation setting.");
    Console.WriteLine("  --run      Test one reversible setting after taking a VM checkpoint.");
    Console.WriteLine("  --recover  Roll back an interrupted lab run from the same guest account.");
    return 0;
}

if (args is not (["--probe"] or ["--run"] or ["--recover"]))
{
    Console.Error.WriteLine("Run with --help for valid commands.");
    return 2;
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};
var token = cancellation.Token;

try
{
    if (!OperatingSystem.IsWindows() || RuntimeInformation.OSArchitecture != Architecture.X64 ||
        RuntimeInformation.ProcessArchitecture != Architecture.X64 || !Environment.UserInteractive)
        throw new InvalidOperationException("Open the lab from an interactive desktop inside a Windows x64 VM.");

    var guest = await DetectGuestAsync(token);
    if (guest is null)
    {
        Console.Error.WriteLine("This computer did not identify as a Hyper-V or VirtualBox guest. No test started.");
        return 3;
    }

    var system = await new WindowsInventory().ScanAsync(token);
    var book = await VortexJson.ReadAsync<Playbook>(
        Path.Combine(VortexPaths.Installation, "VortexOS-Hybrid.vortex.json"), token);
    var catalog = new PlaybookCatalog([book]);
    var spec = catalog.Operations[operationId];
    if (!spec.Builds.Contains(system.Build) || system.Revision < 0)
        throw new InvalidOperationException($"Windows build {system.Build}.{system.Revision} is outside the lab's candidate builds.");

    IOperationHandler handler = new AnimationOperation();
    Console.WriteLine($"{guest} guest | {system.EditionId} | Windows {system.Build}.{system.Revision} | {system.Architecture}");
    if (args is ["--probe"])
    {
        Console.WriteLine($"Window minimise animation is {(await handler.DetectAsync(token) == "on" ? "enabled" : "disabled")}.");
        return 0;
    }

    var state = Path.Combine(VortexPaths.LocalState, "VmLab");
    Directory.CreateDirectory(state);
    using var labLock = new FileStream(Path.Combine(state, "lab.lock"), FileMode.OpenOrCreate,
        FileAccess.ReadWrite, FileShare.None);
    var journal = new ChangeJournal(state);
    var engine = new OptimisationEngine(catalog, journal, [handler]);
    var labPermit = new CompatibilityResult(MatchState.Validated, "Disposable guest experiment", false,
        new HashSet<string>(StringComparer.Ordinal) { operationId });

    if (args is ["--recover"])
    {
        var count = await engine.RollbackAsync(null, token: token, compatibility: labPermit);
        Console.WriteLine($"Recovered {count} lab change(s).");
        return 0;
    }

    if ((await journal.ReadAsync(token)).Any(entry => entry.Status != ChangeStatus.Reverted))
        throw new InvalidOperationException("The lab journal has an interrupted change. Run --recover or restore the VM checkpoint first.");

    var config = new VortexConfiguration(Edition.Hybrid, Profile.Balanced, [operationId]);
    var before = await handler.DetectAsync(token);
    var preview = (await engine.PreviewAsync(config, system, labPermit, token)).Single();
    Console.WriteLine($"Preview {preview.State} | {preview.Reason}");
    if (!handler.IsEqual(before, await handler.DetectAsync(token)))
        throw new InvalidOperationException("The animation setting changed during preview.");
    if (preview.State == PreviewState.AlreadySet)
    {
        Console.WriteLine("The setting is already off. Enable window minimise animation in the guest and retry for an apply/rollback result.");
        return 4;
    }
    if (preview.State != PreviewState.Ready)
        throw new InvalidOperationException(preview.Reason);

    var expected = await handler.ResolveAsync(spec.Desired, token);
    string? observed = null;
    try
    {
        var first = await engine.ApplyAsync(config, system, labPermit, token: token);
        observed = await handler.DetectAsync(token);
        if (first.Applied != 1 || !handler.IsEqual(expected, observed))
            throw new InvalidOperationException("The first apply did not verify the expected animation setting.");

        var second = await engine.ApplyAsync(config, system, labPermit, token: token);
        if (second.Applied != 0 || second.AlreadySet != 1)
            throw new InvalidOperationException("The repeated apply did not leave the existing setting in place.");
    }
    finally
    {
        await engine.RollbackAsync(null, compatibility: labPermit);
        var restored = await handler.DetectAsync(CancellationToken.None);
        if (!handler.IsEqual(before, restored))
            throw new InvalidOperationException("The lab did not restore the original setting. Restore the VM checkpoint.");
    }

    var reportPath = Path.Combine(state, $"result-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
    await VortexJson.WriteAsync(reportPath, new
    {
        TestedAt = DateTimeOffset.UtcNow,
        VortexVersion = VortexPaths.Version,
        Guest = guest,
        system.EditionId,
        system.Build,
        system.Revision,
        system.Architecture,
        Operation = operationId,
        Before = before,
        Applied = observed,
        Restored = before,
        PreviewVerified = true,
        RepeatVerified = true,
        RollbackVerified = true
    });
    Console.WriteLine($"Verified apply, repeated apply, and rollback. Report saved to {reportPath}");
    return 0;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Lab cancelled. Run --recover inside the same guest if needed.");
    return 130;
}
catch (Exception ex) when (ex is not OutOfMemoryException)
{
    Console.Error.WriteLine(ex.Message);
    Console.Error.WriteLine("For an interrupted run, use --recover in the guest or restore the VM checkpoint.");
    return 1;
}

static async Task<string?> DetectGuestAsync(CancellationToken token)
{
    var powershell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
    const string script = "$ErrorActionPreference='Stop'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; " +
        "Get-CimInstance -ClassName Win32_ComputerSystem | Select-Object Manufacturer,Model | ConvertTo-Json -Compress";
    var output = await WindowsProcess.RunAsync(powershell, ["-NoProfile", "-NonInteractive", "-Command", script],
        TimeSpan.FromSeconds(20), token);
    using var info = JsonDocument.Parse(output.TrimStart('\uFEFF'));
    var manufacturer = info.RootElement.GetProperty("Manufacturer").GetString()?.Trim().ToUpperInvariant();
    var model = info.RootElement.GetProperty("Model").GetString()?.Trim().ToUpperInvariant();
    return (manufacturer, model) switch
    {
        ("MICROSOFT CORPORATION", "VIRTUAL MACHINE") => "Hyper-V",
        ("INNOTEK GMBH" or "ORACLE CORPORATION", "VIRTUALBOX") => "VirtualBox",
        _ => null
    };
}
