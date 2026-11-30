using System.Security.Cryptography;
using System.Text.Json;
using Vortex.Core;
using Vortex.Updater;

try
{
    if (args is ["configure", var repository, var path])
    {
        var parts = repository.Split('/');
        if (parts.Length != 2) throw new ArgumentException("Supply owner/repository.");
        using var key = LoadKey();
        var config = new ReleaseConfiguration(parts[0], parts[1], key.ExportSubjectPublicKeyInfoPem());
        config.Validate();
        await VortexJson.WriteAsync(path, config);
        return 0;
    }
    if (args is ["sign", var version, var directory])
    {
        var parsed = SemanticVersion.Parse(version);
        if (version != VortexPaths.Version)
            throw new InvalidDataException("The signed release version must match the compiled application version.");
        using var key = LoadKey();
        string[] names = [ReleaseVerifier.Installer, ReleaseVerifier.Arm64Installer, "VortexOS-Portable.zip",
            "VortexOS-Portable-arm64.zip", "VortexOS-VM-Lab.zip", "VortexOS-Gaming.vortex.json",
            "VortexOS-Developer.vortex.json", "VortexOS-Hybrid.vortex.json", "SHA256SUMS.txt"];
        List<ReleaseFile> assets = [];
        foreach (var name in names)
        {
            await using var file = File.OpenRead(Path.Combine(directory, name));
            assets.Add(new(name, file.Length, Convert.ToHexString(await SHA256.HashDataAsync(file)).ToLowerInvariant()));
        }
        var manifest = new ReleaseManifest(1, version, parsed.IsPrerelease ? ReleaseChannel.Experimental : ReleaseChannel.Stable,
            Environment.GetEnvironmentVariable("VORTEX_RELEASE_NOTES") ?? $"VORTEX OS {version}. See the release page for changes.",
            assets.ToArray());
        var bytes = JsonSerializer.SerializeToUtf8Bytes(manifest, VortexJson.Options);
        var signature = key.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        var verifier = new ReleaseVerifier(key.ExportSubjectPublicKeyInfoPem());
        verifier.VerifyManifest(bytes, signature);
        await File.WriteAllBytesAsync(Path.Combine(directory, ReleaseVerifier.Manifest), bytes);
        await File.WriteAllBytesAsync(Path.Combine(directory, ReleaseVerifier.Signature), signature);
        return 0;
    }
    if (args is ["verify", var publicKey, var releaseDirectory])
    {
        var verifier = new ReleaseVerifier(await File.ReadAllTextAsync(publicKey));
        var bytes = await File.ReadAllBytesAsync(Path.Combine(releaseDirectory, ReleaseVerifier.Manifest));
        var signature = await File.ReadAllBytesAsync(Path.Combine(releaseDirectory, ReleaseVerifier.Signature));
        var manifest = verifier.VerifyManifest(bytes, signature);
        foreach (var asset in manifest.Files)
            await ReleaseVerifier.VerifyFileAsync(Path.Combine(releaseDirectory, asset.Name), asset);
        Console.WriteLine($"Verified {manifest.Version} and {manifest.Files.Length} signed files.");
        return 0;
    }
    throw new ArgumentException("Use configure <owner/repository> <file>, sign <version> <directory>, or verify <public-key> <directory>.");
}
catch (Exception error) when (error is not OutOfMemoryException)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

static RSA LoadKey()
{
    var pem = Environment.GetEnvironmentVariable("VORTEX_RELEASE_PRIVATE_KEY_PEM");
    var publicPem = Environment.GetEnvironmentVariable("VORTEX_RELEASE_PUBLIC_KEY_PEM");
    if (string.IsNullOrWhiteSpace(pem) || string.IsNullOrWhiteSpace(publicPem))
        throw new InvalidOperationException("Set the private signing key and independently pinned public key in the release environment.");
    var key = RSA.Create();
    try
    {
        key.ImportFromPem(pem);
        using var pin = RSA.Create();
        pin.ImportFromPem(publicPem);
        if (key.KeySize is < 3072 or > 8192 || !CryptographicOperations.FixedTimeEquals(
            key.ExportSubjectPublicKeyInfo(), pin.ExportSubjectPublicKeyInfo()))
            throw new InvalidOperationException("The signing key must match the public RSA pin and meet the key size requirement.");
        return key;
    }
    catch { key.Dispose(); throw; }
}
