using Vortex.Core;

namespace Vortex.Updater;

public sealed record UpdatePreferences(ReleaseChannel Channel = ReleaseChannel.Stable, bool Scheduled = false,
    bool Alerts = false, int QuietStarts = 22, int QuietEnds = 8, DateTimeOffset? SnoozedUntil = null,
    string? DismissedVersion = null)
{
    public bool ShouldAlert(string version, DateTimeOffset now, bool fullscreen)
    {
        if (!Scheduled || !Alerts || fullscreen || SnoozedUntil > now ||
            string.Equals(version, DismissedVersion, StringComparison.Ordinal)) return false;
        var quiet = QuietStarts < QuietEnds ? now.Hour >= QuietStarts && now.Hour < QuietEnds :
            QuietStarts > QuietEnds && (now.Hour >= QuietStarts || now.Hour < QuietEnds);
        return !quiet;
    }

    public void Validate()
    {
        if (!Enum.IsDefined(Channel) || QuietStarts is < 0 or > 23 || QuietEnds is < 0 or > 23)
            throw new InvalidDataException("The update preferences are invalid.");
    }

    public static async Task<UpdatePreferences> LoadAsync(string root, CancellationToken token = default)
    {
        var path = Path.Combine(root, "updates.json");
        if (!File.Exists(path)) return new();
        var result = await VortexJson.ReadAsync<UpdatePreferences>(path, token);
        result.Validate();
        return result;
    }

    public Task SaveAsync(string root, CancellationToken token = default)
    {
        Validate();
        return VortexJson.WriteAsync(Path.Combine(root, "updates.json"), this, token);
    }
}
