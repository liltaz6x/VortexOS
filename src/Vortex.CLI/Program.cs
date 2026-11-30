using System.IO;
using System.Text.Json;
using Vortex.Core;
using Vortex.Engine;
using Vortex.Recovery;
using Vortex.Updater;
using Vortex.Windows;

return await RunAsync(args);

static async Task<int> RunAsync(string[] args)
{
    if (args.Length == 0 || args is ["help" or "--help"])
    {
        Console.WriteLine("VORTEX OS " + VortexPaths.Version);
        Console.WriteLine("scan | compatibility | apps | services | startup | updates-windows");
        Console.WriteLine("edition <Gaming|Developer|Hybrid> [Balanced|Gaming|Development]");
        Console.WriteLine("preview <config.json> | apply <config.json> --yes | verify");
        Console.WriteLine("rollback <ID|all> --yes | history | update-check [Stable|Experimental]");
        Console.WriteLine("export <report.json> | backup <destination> <source> [source ...]");
        return 0;
    }

    using var cancellation = new CancellationTokenSource();
    Console.CancelKeyPress += (_, eventArgs) => { eventArgs.Cancel = true; cancellation.Cancel(); };
    var token = cancellation.Token;
    var install = VortexPaths.Installation;
    var state = VortexPaths.LocalState;
    var portable = File.Exists(Path.Combine(install, "portable.mode"));
    try
    {
        var platform = await WindowsPlatform.OpenAsync(install, state, token);
        switch (args)
        {
            case ["scan"]:
                Print(await platform.Inventory.ScanAsync(token));
                return 0;
            case ["compatibility"]:
                var result = platform.Compatible(await platform.Inventory.ScanAsync(token));
                Print(result);
                return result.State == MatchState.Validated ? 0 : 3;
            case ["apps"]:
                Print(WindowsInventory.Applications());
                return 0;
            case ["services"]:
                Print(await platform.Inventory.ServicesAsync(token));
                return 0;
            case ["startup"]:
                Print(WindowsInventory.Startup());
                return 0;
            case ["updates-windows"]:
                Print(await platform.Inventory.UpdatesAsync(token));
                return 0;
            case ["history"]:
                var history = await platform.Journal.ReadAsync(token);
                Print(history.Select(entry => new { entry.Id, entry.Transaction, entry.Operation, entry.At, entry.Status }));
                return 0;
            case ["verify"]:
                Print(await platform.Engine.VerifyAsync(token));
                return 0;
            case ["export", var destination]:
                if (File.Exists(destination)) throw new IOException("Select a new diagnostic report filename.");
                await platform.ExportReportAsync(destination, await platform.Inventory.ScanAsync(token), token);
                return 0;
            case ["edition", ..] when args.Length is 2 or 3:
                RequireInstalled();
                var selection = new VortexConfiguration(Parse<Edition>(args[1]), args.Length == 3 ? Parse<Profile>(args[2]) : Profile.Balanced, []);
                platform.Playbooks.Order(selection.Edition, selection.Selection);
                await platform.Config.SaveAsync(selection, token);
                Print(selection);
                return 0;
            case ["preview", var file]:
                var configuration = await ConfigurationStore.ImportAsync(file, token);
                var system = await platform.Inventory.ScanAsync(token);
                var plan = await platform.Engine.PreviewAsync(configuration, system, platform.Compatible(system), token);
                Print(plan);
                return plan.Any(item => item.State == PreviewState.Blocked) ? 3 : 0;
            case ["apply", var file, "--yes"]:
                RequireInstalled();
                var changes = await ConfigurationStore.ImportAsync(file, token);
                if (changes.Selection.Length == 0) throw new InvalidDataException("Select at least one operation.");
                var machine = await platform.Inventory.ScanAsync(token);
                Print(await platform.Engine.ApplyAsync(changes, machine, platform.Compatible(machine), token: token));
                await platform.Config.SaveAsync(changes, token);
                return 0;
            case ["rollback", var id, "--yes"]:
                RequireInstalled();
                var target = platform.Compatible(await platform.Inventory.ScanAsync(token));
                Print(new { ChangesRestored = await platform.Engine.RollbackAsync(id == "all" ? null : Guid.Parse(id), token: token, compatibility: target) });
                return 0;
            case ["backup", var destination, .. var sources] when sources.Length > 0:
                var copied = await new BackupService().CopyAsync(sources, destination, token: token);
                Print(new { VerifiedFiles = copied.Report.VerifiedFiles.Count, copied.Report.VerifiedBytes, Issues = copied.Report.Issues.Count, copied.Report.Cancelled });
                return copied.Report.Issues.Count == 0 && !copied.Report.Cancelled ? 0 : 4;
            case ["update-check"] or ["update-check", _]:
                var configFile = Path.Combine(install, "release-config", "github.json");
                if (!File.Exists(configFile)) throw new InvalidOperationException("The release feed is not configured for this build.");
                using (var client = new GitHubUpdates(await VortexJson.ReadAsync<ReleaseConfiguration>(configFile, token)))
                {
                    var channel = args.Length == 2 ? Parse<ReleaseChannel>(args[1]) : ReleaseChannel.Stable;
                    var release = await client.CheckAsync(channel, VortexPaths.Version, token);
                    Print(release?.Manifest);
                }
                return 0;
            default:
                Console.Error.WriteLine("Invalid arguments. Run with --help. Applying or rolling back requires --yes.");
                return 2;
        }
    }
    catch (OperationCanceledException)
    {
        Console.Error.WriteLine("Cancelled.");
        return 130;
    }
    catch (Exception ex) when (ex is not OutOfMemoryException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }

    void RequireInstalled()
    {
        if (portable) throw new InvalidOperationException("System or configuration changes are unavailable in the portable package.");
    }
}

static T Parse<T>(string name) where T : struct, Enum =>
    Enum.GetNames<T>().Any(value => value.Equals(name, StringComparison.OrdinalIgnoreCase)) ? Enum.Parse<T>(name, true)
        : throw new ArgumentException($"Unknown {typeof(T).Name}: {name}");

static void Print<T>(T result) => Console.WriteLine(JsonSerializer.Serialize(result, VortexJson.Options));
