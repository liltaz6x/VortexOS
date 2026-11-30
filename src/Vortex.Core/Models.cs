using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vortex.Core;

public enum Edition { Gaming, Developer, Hybrid }
public enum Profile { Balanced, Gaming, Development }
public enum Risk { Low, Moderate, High }
public enum Privilege { CurrentUser, Administrator }
public enum Capability { Unknown, Unavailable, Available }
public enum MatchState { Unknown, DiagnosticOnly, Validated }

public sealed record VortexConfiguration(Edition Edition, Profile Profile, string[] Selection, int Schema = 1)
{
    public static VortexConfiguration Default { get; } = new(Edition.Hybrid, Profile.Balanced, []);

    public void Validate()
    {
        if (Schema != 1 || !Enum.IsDefined(Edition) || !Enum.IsDefined(Profile) ||
            (Edition == Edition.Gaming && Profile == Profile.Development) ||
            (Edition == Edition.Developer && Profile == Profile.Gaming) || Selection is null ||
            Selection.Length > 100 || Selection.Any(id => !Identifiers.IsValid(id)) ||
            Selection.Distinct(StringComparer.Ordinal).Count() != Selection.Length)
            throw new InvalidDataException("The configuration contains unsupported selections.");
    }
}

public static class Identifiers
{
    public static bool IsValid(string? value) =>
        value is { Length: > 0 and <= 80 } &&
        value.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '.');
}

public sealed record GraphicsDevice(string Name, string Manufacturer);
public sealed record Volume(string Root, string Kind, long TotalBytes, long FreeBytes);
public sealed record PhysicalDisk(string Model, string Interface, long Size);
public sealed record SystemReport(
    string Windows, string EditionId, string DisplayVersion, int Build, int Revision, Architecture Architecture,
    string Cpu, string CpuManufacturer, int LogicalProcessors, long RamBytes, GraphicsDevice[] Gpus,
    Volume[] Volumes, PhysicalDisk[] PhysicalDisks, Capability Virtualisation, Capability Tpm, string? TpmVersion, Capability SecureBoot,
    string BitLocker, string Activation, bool? PendingRestart);
public sealed record LiveMetrics(double? CpuPercent, double? MemoryPercent, int ProcessCount);
public sealed record WindowsUpdates(string[] Titles, bool? RestartRequired, string Source);
public sealed record InstalledApplication(string Name, string Version, string Source);
public sealed record ServiceInfo(string Name, string DisplayName, string State, string StartMode, string Classification);
public sealed record StartupEntry(string Name, string Source);
public sealed record PackageInfo(string Name, string Publisher);
public sealed record StorageEstimate(string Category, long Bytes, int FileCount, int Skipped);
public sealed record ToolOption(string Name, string Command, string PackageId);

public static class VortexJson
{
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };
        options.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        return options;
    }

    public static async Task<T> ReadAsync<T>(string path, CancellationToken token = default)
    {
        await using var stream = File.OpenRead(path);
        if (stream.Length > 4 * 1024 * 1024) throw new InvalidDataException("The JSON file exceeds the size limit.");
        return await JsonSerializer.DeserializeAsync<T>(stream, Options, token)
            ?? throw new InvalidDataException("The JSON document is empty.");
    }

    public static async Task WriteAsync<T>(string path, T value, CancellationToken token = default)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, $".vortex-{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                bufferSize: 8192, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await JsonSerializer.SerializeAsync(stream, value, Options, token);
                await stream.FlushAsync(token);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}

public static class VortexPaths
{
    public const string Version = "0.1.0-alpha";
    public static string Installation { get; } = AppContext.BaseDirectory;
    public static string LocalState { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VortexOS");
}
