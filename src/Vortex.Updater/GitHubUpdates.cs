using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Vortex.Core;

namespace Vortex.Updater;

public sealed record AvailableRelease(ReleaseManifest Manifest, string ReleasePage, byte[] ManifestBytes, byte[] SignatureBytes,
    Uri InstallerUri, string InstallerName);

public sealed class GitHubUpdates : IDisposable
{
    private readonly ReleaseConfiguration configuration;
    private readonly ReleaseVerifier verifier;
    private readonly HttpClient http;
    private string RepoPath => $"/{configuration.Owner}/{configuration.Repository}";

    public GitHubUpdates(ReleaseConfiguration configuration)
    {
        configuration.Validate();
        this.configuration = configuration;
        verifier = new(configuration.PublicKeyPem);
        http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"VortexOS/{VortexPaths.Version}");
    }

    public async Task<AvailableRelease?> CheckAsync(ReleaseChannel channel, string currentVersion, CancellationToken token = default)
    {
        var current = SemanticVersion.Parse(currentVersion);
        var releases = await ListAsync(token);
        foreach (var candidate in releases.Where(item => !item.Release.Draft && item.Version.CompareTo(current) > 0 &&
            (channel == ReleaseChannel.Experimental || !item.Version.IsPrerelease)))
        {
            return await ReadReleaseAsync(candidate.Release, candidate.Version, token);
        }
        return null;
    }

    public async Task<AvailableRelease?> PreviousAsync(ReleaseChannel channel, string currentVersion, CancellationToken token = default)
    {
        var current = SemanticVersion.Parse(currentVersion);
        var releases = await ListAsync(token);
        foreach (var candidate in releases.Where(item => !item.Release.Draft && item.Version.CompareTo(current) < 0 &&
            (channel == ReleaseChannel.Experimental || !item.Version.IsPrerelease)))
        {
            return await ReadReleaseAsync(candidate.Release, candidate.Version, token);
        }
        return null;
    }

    private async Task<(GitHubRelease Release, SemanticVersion Version)[]> ListAsync(CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        token = deadline.Token;
        var redirectFree = new Uri($"https://api.github.com/repos{RepoPath}/releases?per_page=50");
        using var response = await http.GetAsync(redirectFree, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        var body = await ReadBytesAsync(response, 4 * 1024 * 1024, token);
        var releases = JsonSerializer.Deserialize<GitHubRelease[]>(body) ?? [];
        return releases.Select(release => (Release: release, Version: TagVersion(release.Tag)))
            .Where(item => item.Version is not null)
            .Select(item => (item.Release, Version: item.Version!))
            .OrderByDescending(item => item.Version).ToArray();
    }

    private async Task<AvailableRelease> ReadReleaseAsync(GitHubRelease release, SemanticVersion version, CancellationToken token)
    {
        var manifestBytes = await ReadAssetAsync(release, ReleaseVerifier.Manifest, 256 * 1024, token);
        var signature = await ReadAssetAsync(release, ReleaseVerifier.Signature, 1024, token);
        var manifest = verifier.VerifyManifest(manifestBytes, signature);
        if (manifest.Version != version.ToString() || release.Prerelease != version.IsPrerelease)
            throw new InvalidDataException("The release tag and signed manifest disagree.");
        var installerName = ReleaseVerifier.InstallerFor(RuntimeInformation.ProcessArchitecture);
        if (!manifest.Files.Any(item => item.Name == installerName))
            throw new InvalidDataException($"The signed release does not contain an installer for {RuntimeInformation.ProcessArchitecture}.");
        var page = $"https://github.com{RepoPath}/releases/tag/{Uri.EscapeDataString(release.Tag)}";
        return new(manifest, page, manifestBytes, signature, AssetUri(release, installerName), installerName);
    }

    public async Task<string> DownloadAsync(AvailableRelease release, string stagingRoot, CancellationToken token = default)
    {
        var manifest = verifier.VerifyManifest(release.ManifestBytes, release.SignatureBytes);
        var expected = manifest.Files.Single(item => item.Name == release.InstallerName);
        var version = SemanticVersion.Parse(manifest.Version);
        var directory = Path.Combine(stagingRoot, version.ToString());
        Directory.CreateDirectory(directory);
        var target = Path.Combine(directory, expected.Name);
        var staged = Path.Combine(directory, $"{Guid.NewGuid():N}.partial");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(20));
        try
        {
            using var response = await GetAssetAsync(release.InstallerUri, timeout.Token);
            if (response.Content.Headers.ContentLength is { } length && length != expected.Size)
                throw new InvalidDataException("The update download size disagrees with the signed manifest.");
            await using (var input = await response.Content.ReadAsStreamAsync(timeout.Token))
            await using (var output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                await CopyBoundedAsync(input, output, expected.Size, timeout.Token);
            await ReleaseVerifier.VerifyFileAsync(staged, expected, timeout.Token);
            File.Move(staged, target, overwrite: true);
            return target;
        }
        finally { File.Delete(staged); }
    }

    public Task VerifyDownloadedAsync(AvailableRelease release, string path, CancellationToken token = default)
    {
        var manifest = verifier.VerifyManifest(release.ManifestBytes, release.SignatureBytes);
        return ReleaseVerifier.VerifyFileAsync(path, manifest.Files.Single(item => item.Name == release.InstallerName), token);
    }

    private async Task<byte[]> ReadAssetAsync(GitHubRelease release, string name, int max, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        using var response = await GetAssetAsync(AssetUri(release, name), deadline.Token);
        return await ReadBytesAsync(response, max, deadline.Token);
    }

    private Uri AssetUri(GitHubRelease release, string name)
    {
        var value = release.Assets?.SingleOrDefault(item => item.Name == name)?.Url
            ?? throw new InvalidDataException($"Required GitHub release asset is unavailable: {name}");
        var expected = $"{RepoPath}/releases/download/{Uri.EscapeDataString(release.Tag)}/{name}";
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || !IsSecure(uri) || uri.Host != "github.com" ||
            !uri.AbsolutePath.Equals(expected, StringComparison.OrdinalIgnoreCase) || uri.Query.Length > 0)
            throw new InvalidDataException("A GitHub release asset URL is unexpected.");
        return uri;
    }

    private async Task<HttpResponseMessage> GetAssetAsync(Uri original, CancellationToken token)
    {
        if (!IsSecure(original) || original.Host != "github.com" ||
            !original.AbsolutePath.StartsWith($"{RepoPath}/releases/download/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("An update asset points outside the configured repository.");
        var uri = original;
        for (var hop = 0; hop < 4; hop++)
        {
            var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token);
            if (response.IsSuccessStatusCode) return response;
            using (response)
            {
                if (response.StatusCode is not (HttpStatusCode.MovedPermanently or HttpStatusCode.Found or
                    HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect) ||
                    response.Headers.Location is not { } location)
                    response.EnsureSuccessStatusCode();
                uri = new Uri(uri, response.Headers.Location!);
                if (!IsSecure(uri) || uri.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                    throw new InvalidDataException("The update server redirected outside the GitHub release CDN.");
            }
        }
        throw new InvalidDataException("Too many GitHub release redirects.");
    }

    private static bool IsSecure(Uri uri) => uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps &&
        uri.IsDefaultPort && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0;

    private static async Task<byte[]> ReadBytesAsync(HttpResponseMessage response, int max, CancellationToken token)
    {
        using var stream = new MemoryStream();
        await using var input = await response.Content.ReadAsStreamAsync(token);
        await CopyBoundedAsync(input, stream, max, token);
        return stream.ToArray();
    }

    private static async Task CopyBoundedAsync(Stream input, Stream output, long max, CancellationToken token)
    {
        var buffer = new byte[32 * 1024];
        long total = 0;
        int count;
        while ((count = await input.ReadAsync(buffer, token)) > 0)
        {
            total += count;
            if (total > max) throw new InvalidDataException("The release asset exceeded its permitted size.");
            await output.WriteAsync(buffer.AsMemory(0, count), token);
        }
    }

    private static SemanticVersion? TagVersion(string tag)
    {
        try { return SemanticVersion.Parse(tag.StartsWith('v') ? tag[1..] : tag); }
        catch (FormatException) { return null; }
    }

    public void Dispose() => http.Dispose();

    private sealed record GitHubAsset([property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("browser_download_url")] string Url);
    private sealed record GitHubRelease([property: JsonPropertyName("tag_name")] string Tag,
        [property: JsonPropertyName("draft")] bool Draft, [property: JsonPropertyName("prerelease")] bool Prerelease,
        [property: JsonPropertyName("assets")] GitHubAsset[] Assets);
}
