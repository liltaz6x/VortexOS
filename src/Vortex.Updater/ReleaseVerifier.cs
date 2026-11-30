using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text.Json;
using Vortex.Core;

namespace Vortex.Updater;

public enum ReleaseChannel { Stable, Experimental }
public sealed record ReleaseFile(string Name, long Size, string Sha256);
public sealed record ReleaseManifest(int Schema, string Version, ReleaseChannel Channel,
    string Notes, ReleaseFile[] Files);
public sealed record ReleaseConfiguration(string Owner, string Repository, string PublicKeyPem)
{
    public void Validate()
    {
        static bool ValidName(string value) => value is { Length: > 0 and <= 100 } &&
            value.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.') &&
            value is not "." and not "..";
        if (!ValidName(Owner) || !ValidName(Repository) || string.IsNullOrWhiteSpace(PublicKeyPem) ||
            !PublicKeyPem.StartsWith("-----BEGIN PUBLIC KEY-----", StringComparison.Ordinal))
            throw new InvalidDataException("The release repository or public key is invalid.");
    }
}

public sealed class ReleaseVerifier(string publicKeyPem)
{
    public const string Installer = "VortexOS-Setup.exe";
    public const string Arm64Installer = "VortexOS-Setup-arm64.exe";
    public const string Manifest = "VortexOS-release.json";
    public const string Signature = "VortexOS-release.sig";

    public static string InstallerFor(Architecture architecture) => architecture switch
    {
        Architecture.X64 => Installer,
        Architecture.Arm64 => Arm64Installer,
        _ => throw new PlatformNotSupportedException($"VORTEX updates are unavailable for {architecture}.")
    };

    public ReleaseManifest VerifyManifest(ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> signature)
    {
        if (bytes.Length is 0 or > 256 * 1024 || signature.Length is 0 or > 1024)
            throw new InvalidDataException("The release signature or manifest is too large or empty.");
        using var key = RSA.Create();
        key.ImportFromPem(publicKeyPem);
        if (key.KeySize is < 3072 or > 8192 ||
            !key.VerifyData(bytes, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))
            throw new CryptographicException("The release manifest signature is invalid.");
        var manifest = JsonSerializer.Deserialize<ReleaseManifest>(bytes, VortexJson.Options)
            ?? throw new InvalidDataException("The signed manifest is empty.");
        var version = SemanticVersion.Parse(manifest.Version);
        if (manifest.Schema != 1 || !Enum.IsDefined(manifest.Channel) ||
            (manifest.Channel == ReleaseChannel.Stable) == version.IsPrerelease ||
            manifest.Notes is null || manifest.Notes.Length > 16_000 || manifest.Files is not { Length: > 0 and <= 32 } ||
            manifest.Files.Any(file => !IsFileName(file.Name) || file.Size is <= 0 or > 2L * 1024 * 1024 * 1024 ||
                file.Sha256 is not { Length: 64 } || !file.Sha256.All(char.IsAsciiHexDigit)) ||
            manifest.Files.Select(file => file.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != manifest.Files.Length ||
            !manifest.Files.Any(file => file.Name == Installer) ||
            !manifest.Files.Any(file => file.Name == Arm64Installer))
            throw new InvalidDataException("The signed release metadata is inconsistent.");
        return manifest;
    }

    public static async Task VerifyFileAsync(string path, ReleaseFile expected, CancellationToken token = default)
    {
        await using var stream = File.OpenRead(path);
        if (stream.Length != expected.Size)
            throw new CryptographicException("The update file size does not match the signed manifest.");
        var hash = await SHA256.HashDataAsync(stream, token);
        if (!CryptographicOperations.FixedTimeEquals(hash, Convert.FromHexString(expected.Sha256)))
            throw new CryptographicException("The update checksum does not match the signed manifest.");
    }

    private static bool IsFileName(string value) => value is { Length: > 0 and <= 128 } &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_') &&
        value is not "." and not "..";
}
