using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text.Json;
using Vortex.Core;
using Vortex.Updater;

namespace Vortex.Tests;

public class UpdateTests
{
    [Theory]
    [InlineData("1.0.0-alpha", "1.0.0")]
    [InlineData("1.0.0-alpha.2", "1.0.0-alpha.10")]
    [InlineData("1.0.0-1", "1.0.0-alpha")]
    [InlineData("1.0.0-alpha", "1.0.0-alpha.1")]
    public void OrdersSemanticVersions(string earlier, string later) =>
        Assert.True(SemanticVersion.Parse(earlier).CompareTo(SemanticVersion.Parse(later)) < 0);

    [Theory]
    [InlineData("01.2.3")]
    [InlineData("1.2.3-alpha.01")]
    [InlineData("1.2")]
    [InlineData("1.2.3\n")]
    public void RejectsInvalidVersions(string version) => Assert.Throws<FormatException>(() => SemanticVersion.Parse(version));

    [Fact]
    public async Task VerifiesSignedManifestAndRejectsFileAndManifestTampering()
    {
        using var scratch = new Scratch();
        using var key = RSA.Create(3072);
        var path = scratch.PathFor(ReleaseVerifier.Installer);
        var arm64Path = scratch.PathFor(ReleaseVerifier.Arm64Installer);
        var file = new byte[] { 1, 2, 3 };
        var arm64File = new byte[] { 4, 5, 6 };
        await File.WriteAllBytesAsync(path, file);
        await File.WriteAllBytesAsync(arm64Path, arm64File);
        var installer = new ReleaseFile(ReleaseVerifier.Installer, file.Length, Convert.ToHexString(SHA256.HashData(file)));
        var arm64Installer = new ReleaseFile(ReleaseVerifier.Arm64Installer, arm64File.Length,
            Convert.ToHexString(SHA256.HashData(arm64File)));
        var manifest = new ReleaseManifest(1, "0.1.0-alpha", ReleaseChannel.Experimental, "Notes",
            [installer, arm64Installer]);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(manifest, VortexJson.Options);
        var signature = key.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        var verifier = new ReleaseVerifier(key.ExportSubjectPublicKeyInfoPem());
        Assert.Equal(manifest.Version, verifier.VerifyManifest(bytes, signature).Version);
        await ReleaseVerifier.VerifyFileAsync(path, installer);
        await ReleaseVerifier.VerifyFileAsync(arm64Path, arm64Installer);
        await File.WriteAllBytesAsync(path, [1, 2, 4]);
        await Assert.ThrowsAsync<CryptographicException>(() => ReleaseVerifier.VerifyFileAsync(path, installer));
        bytes[0] ^= 1;
        Assert.Throws<CryptographicException>(() => verifier.VerifyManifest(bytes, signature));
    }

    [Fact]
    public void RejectsSignedPathTraversalAndWrongKey()
    {
        using var key = RSA.Create(3072);
        using var other = RSA.Create(3072);
        var manifest = new ReleaseManifest(1, "1.0.0", ReleaseChannel.Stable, "Notes",
            [new("../test.exe", 1, new('0', 64)), new(ReleaseVerifier.Installer, 1, new('0', 64)),
                new(ReleaseVerifier.Arm64Installer, 1, new('0', 64))]);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(manifest, VortexJson.Options);
        var signature = key.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        Assert.Throws<InvalidDataException>(() => new ReleaseVerifier(key.ExportSubjectPublicKeyInfoPem()).VerifyManifest(bytes, signature));
        Assert.Throws<CryptographicException>(() => new ReleaseVerifier(other.ExportSubjectPublicKeyInfoPem()).VerifyManifest(bytes, signature));
    }

    [Fact]
    public void RejectsManifestMissingArm64Installer()
    {
        using var key = RSA.Create(3072);
        var manifest = new ReleaseManifest(1, "1.0.0", ReleaseChannel.Stable, "Notes",
            [new(ReleaseVerifier.Installer, 1, new('0', 64))]);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(manifest, VortexJson.Options);
        var signature = key.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);

        Assert.Throws<InvalidDataException>(() =>
            new ReleaseVerifier(key.ExportSubjectPublicKeyInfoPem()).VerifyManifest(bytes, signature));
    }

    [Theory]
    [InlineData(Architecture.X64, ReleaseVerifier.Installer)]
    [InlineData(Architecture.Arm64, ReleaseVerifier.Arm64Installer)]
    public void SelectsInstallerForRuntimeArchitecture(Architecture architecture, string expected) =>
        Assert.Equal(expected, ReleaseVerifier.InstallerFor(architecture));

    [Fact]
    public async Task ClearsOnlySelectedUpdateInstallerAndReportsBytesRemoved()
    {
        using var scratch = new Scratch();
        var version = Directory.CreateDirectory(scratch.PathFor("0.1.0-alpha")).FullName;
        var installerName = ReleaseVerifier.InstallerFor(RuntimeInformation.ProcessArchitecture);
        var installer = Path.Combine(version, installerName);
        var other = Path.Combine(version, "synthetic.txt");
        await File.WriteAllBytesAsync(installer, [1, 2, 3, 4]);
        await File.WriteAllTextAsync(other, "kept");
        var cache = new UpdateCache(scratch.Directory);
        var item = Assert.Single(cache.Inspect());
        Assert.Equal(4, cache.Reclaim([item]));
        Assert.False(File.Exists(installer));
        Assert.True(File.Exists(other));
        Assert.Empty(cache.Inspect());
    }

    [Fact]
    public void AlertsRespectQuietHoursFullscreenSnoozeAndDismissal()
    {
        var preferences = new UpdatePreferences(Scheduled: true, Alerts: true);
        var midday = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        Assert.True(preferences.ShouldAlert("0.1.0-alpha", midday, false));
        Assert.False(preferences.ShouldAlert("0.1.0-alpha", midday, true));
        Assert.False(preferences.ShouldAlert("0.1.0-alpha", midday.AddHours(12), false));
        Assert.False((preferences with { SnoozedUntil = midday.AddHours(1) }).ShouldAlert("0.1.0-alpha", midday, false));
        Assert.False((preferences with { DismissedVersion = "0.1.0-alpha" }).ShouldAlert("0.1.0-alpha", midday, false));
        Assert.False((preferences with { Alerts = false }).ShouldAlert("0.1.0-alpha", midday, false));
    }
}
