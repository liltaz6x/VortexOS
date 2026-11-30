using System.Security.Cryptography;
using Vortex.Core;

namespace Vortex.Recovery;

public sealed record BackupEntry(string Category, string RelativePath, long Bytes, string Sha256);
public sealed record BackupIssue(string Category, string RelativePath, string Reason);
public sealed record BackupReport(DateTimeOffset Started, DateTimeOffset Completed, bool Cancelled,
    long VerifiedBytes, IReadOnlyList<BackupEntry> VerifiedFiles, IReadOnlyList<BackupIssue> Issues);
public sealed record BackupResult(string Location, BackupReport Report);
public sealed record BackupProgress(int Files, long VerifiedBytes);

public sealed class BackupService
{
    private const int BufferSize = 128 * 1024;

    public static readonly string[] Checklist =
    [
        "Documents", "Desktop files", "Downloads", "Pictures", "Videos", "Music", "Game saves",
        "Browser bookmarks", "Development projects", "Uncommitted Git changes", "Application configuration",
        "SSH keys", "Password manager recovery information", "BitLocker recovery keys", "Important licence information"
    ];

    public Task<BackupResult> CopyAsync(IEnumerable<string> sources, string destination,
        IProgress<BackupProgress>? progress = null, CancellationToken token = default) =>
        Task.Run(() => CopyCoreAsync(sources, destination, progress, token), token);

    private static async Task<BackupResult> CopyCoreAsync(IEnumerable<string> sources, string destination,
        IProgress<BackupProgress>? progress, CancellationToken token)
    {
        var started = DateTimeOffset.UtcNow;
        destination = Path.GetFullPath(destination);
        CheckPath(destination);
        if (!Directory.Exists(destination)) throw new DirectoryNotFoundException("Select an existing destination folder.");
        var roots = sources.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (roots.Length == 0) throw new ArgumentException("Select at least one source file or folder.");

        List<(string Source, string Destination, long Size)> plan = [];
        List<BackupIssue> issues = [];
        for (var index = 0; index < roots.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var root = roots[index];
            CheckPath(root);
            var pathRoot = Path.GetPathRoot(root);
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(root));
            if (string.IsNullOrWhiteSpace(name) || pathRoot is null || Path.TrimEndingDirectorySeparator(root)
                .Equals(Path.TrimEndingDirectorySeparator(pathRoot), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Select a specific folder or file instead of an entire drive.");
            if (Inside(root, destination)) throw new InvalidDataException("The destination is inside a source folder.");
            var prefix = Path.Combine((index + 1).ToString("D3"), name);
            Plan(root, prefix, plan, issues, token);
        }
        var available = new DriveInfo(Path.GetPathRoot(destination)!).AvailableFreeSpace;
        if (plan.Sum(item => item.Size) > available)
            throw new IOException("The destination does not have enough free space for the scan estimate.");
        token.ThrowIfCancellationRequested();

        var location = Path.Combine(destination, $"VortexBackup-{started:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(location);
        List<BackupEntry> verified = [];
        long bytes = 0;
        var cancelled = false;
        try
        {
            foreach (var item in plan)
            {
                token.ThrowIfCancellationRequested();
                var target = Path.Combine(location, item.Destination);
                var directory = Path.GetDirectoryName(target)!;
                var stage = target + $".{Guid.NewGuid():N}.partial";
                try
                {
                    CheckPath(item.Source);
                    Directory.CreateDirectory(directory);
                    CheckPath(directory);
                    await using var from = Open(item.Source);
                    if (from.Length != item.Size) throw new IOException("The source changed after the scan.");
                    var originalHash = await SHA256.HashDataAsync(from, token);
                    from.Position = 0;
                    await using (var to = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                        BufferSize, FileOptions.Asynchronous))
                    {
                        await from.CopyToAsync(to, token);
                        await to.FlushAsync(token);
                        to.Flush(flushToDisk: true);
                    }
                    await using (var result = Open(stage))
                    {
                        var copyHash = await SHA256.HashDataAsync(result, token);
                        if (from.Length != result.Length || !CryptographicOperations.FixedTimeEquals(originalHash, copyHash))
                            throw new IOException("The copy did not pass SHA-256 verification.");
                    }
                    File.Move(stage, target);
                    verified.Add(new("Selected source", item.Destination, from.Length, Convert.ToHexString(originalHash)));
                    bytes += from.Length;
                    if (verified.Count % 25 == 0) progress?.Report(new(verified.Count, bytes));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    issues.Add(new("Selected source", item.Destination, "The file could not be copied and verified."));
                }
                finally
                {
                    File.Delete(stage);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            cancelled = true;
        }
        var report = new BackupReport(started, DateTimeOffset.UtcNow, cancelled, bytes, verified, issues);
        await VortexJson.WriteAsync(Path.Combine(location, "vortex-backup-report.json"), report);
        progress?.Report(new(verified.Count, bytes));
        return new(location, report);
    }

    private static void Plan(string root, string prefix, List<(string, string, long)> plan,
        List<BackupIssue> issues, CancellationToken token)
    {
        var pending = new Stack<(string Path, string Relative)>();
        pending.Push((root, prefix));
        while (pending.TryPop(out var item))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var attributes = File.GetAttributes(item.Path);
                if (attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    issues.Add(new("Selected source", item.Relative, "A link or cloud placeholder was skipped."));
                }
                else if (attributes.HasFlag(FileAttributes.Directory))
                {
                    foreach (var child in Directory.EnumerateFileSystemEntries(item.Path))
                        pending.Push((child, Path.Combine(item.Relative, Path.GetFileName(child))));
                }
                else
                {
                    plan.Add((item.Path, item.Relative, new FileInfo(item.Path).Length));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                issues.Add(new("Selected source", item.Relative, "The source could not be read."));
            }
        }
    }

    private static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
        BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);

    private static bool Inside(string parent, string child)
    {
        var relative = Path.GetRelativePath(parent, child);
        return !Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static void CheckPath(string path)
    {
        for (string? part = path; part is not null; part = Path.GetDirectoryName(part))
            if (File.GetAttributes(part).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Backup paths cannot pass through a link or cloud placeholder.");
    }
}
