using System.Security.Cryptography;
using Vortex.Recovery;

namespace Vortex.Tests;

public class BackupTests
{
    [Fact]
    public async Task CopiesAndVerifiesSelectedFilesAndProducesLocalReport()
    {
        using var scratch = new Scratch();
        var source = Directory.CreateDirectory(scratch.PathFor("source"));
        var destination = Directory.CreateDirectory(scratch.PathFor("destination"));
        var file = Path.Combine(source.FullName, "sample.txt");
        await File.WriteAllTextAsync(file, "synthetic data");
        var result = await new BackupService().CopyAsync([source.FullName], destination.FullName);
        var entry = Assert.Single(result.Report.VerifiedFiles);
        Assert.Empty(result.Report.Issues);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(file))), entry.Sha256);
        Assert.Equal(await File.ReadAllTextAsync(file), await File.ReadAllTextAsync(Path.Combine(result.Location, entry.RelativePath)));
        Assert.True(File.Exists(Path.Combine(result.Location, "vortex-backup-report.json")));
    }

    [Fact]
    public async Task PreventsCopyingIntoItsOwnSource()
    {
        using var scratch = new Scratch();
        var nested = Directory.CreateDirectory(scratch.PathFor("nested"));
        await Assert.ThrowsAsync<InvalidDataException>(() => new BackupService().CopyAsync([scratch.Directory], nested.FullName));
    }

    [Fact]
    public async Task RejectsCancelledBackupBeforeWriting()
    {
        using var scratch = new Scratch();
        var file = scratch.PathFor("source.txt");
        await File.WriteAllTextAsync(file, "synthetic");
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new BackupService().CopyAsync([file], scratch.Directory, token: canceled.Token));
        Assert.Single(Directory.GetFileSystemEntries(scratch.Directory));
    }
}
