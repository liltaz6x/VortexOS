using System.IO;
using Vortex.Core;
using Vortex.Updater;

namespace Vortex.Presentation;

public static class UpdateUi
{
    public static async Task<GitHubUpdates?> OpenAsync(CancellationToken token = default)
    {
        var path = Path.Combine(VortexPaths.Installation, "release-config", "github.json");
        return File.Exists(path) ? new GitHubUpdates(await VortexJson.ReadAsync<ReleaseConfiguration>(path, token)) : null;
    }
}
