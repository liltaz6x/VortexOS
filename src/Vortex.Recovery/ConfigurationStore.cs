using Vortex.Core;

namespace Vortex.Recovery;

public sealed class ConfigurationStore(string directory)
{
    private string PathToConfiguration => Path.Combine(directory, "configuration.json");

    public async Task<VortexConfiguration> LoadAsync(CancellationToken token = default)
    {
        if (!File.Exists(PathToConfiguration)) return VortexConfiguration.Default;
        return await ImportAsync(PathToConfiguration, token);
    }

    public async Task SaveAsync(VortexConfiguration configuration, CancellationToken token = default)
    {
        configuration.Validate();
        Directory.CreateDirectory(directory);
        await using var held = await new ChangeJournal(directory).AcquireAsync(token);
        if (File.Exists(PathToConfiguration))
        {
            var previous = await LoadAsync(token);
            await VortexJson.WriteAsync(Path.Combine(directory, "configuration.previous.json"), previous, token);
        }
        await VortexJson.WriteAsync(PathToConfiguration, configuration, token);
    }

    public async Task<VortexConfiguration?> RestorePreviousAsync(CancellationToken token = default)
    {
        var previousPath = Path.Combine(directory, "configuration.previous.json");
        await using var held = await new ChangeJournal(directory).AcquireAsync(token);
        if (!File.Exists(previousPath)) return null;
        var previous = await ImportAsync(previousPath, token);
        await VortexJson.WriteAsync(PathToConfiguration, previous, token);
        return previous;
    }

    public static async Task<VortexConfiguration> ImportAsync(string path, CancellationToken token = default)
    {
        var config = await VortexJson.ReadAsync<VortexConfiguration>(path, token);
        config.Validate();
        return config;
    }
}
