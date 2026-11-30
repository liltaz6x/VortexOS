using System.Runtime.InteropServices;

namespace Vortex.Updater;

public sealed record CachedInstaller(string Version, long Bytes, DateTime LastWriteUtc);

public sealed class UpdateCache(string root)
{
    public CachedInstaller[] Inspect()
    {
        if (!Directory.Exists(root) || HasReparsePoint(root)) return [];
        return Directory.EnumerateDirectories(root)
            .Select(InspectDirectory).OfType<CachedInstaller>()
            .OrderByDescending(item => item.LastWriteUtc).ToArray();
    }

    public long Reclaim(IEnumerable<CachedInstaller> selected)
    {
        long reclaimed = 0;
        foreach (var item in selected)
        {
            var version = SemanticVersion.Parse(item.Version);
            var directory = Path.Combine(root, version.ToString());
            if (HasReparsePoint(root) || InspectDirectory(directory) != item) continue;
            var path = Path.Combine(directory, ReleaseVerifier.InstallerFor(RuntimeInformation.ProcessArchitecture));
            try
            {
                // Use an exclusive handle and mark only this known installer for deletion.
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None, 1, FileOptions.DeleteOnClose))
                {
                    reclaimed += file.Length;
                }
            }
            catch (FileNotFoundException) { }
        }
        return reclaimed;
    }

    private static CachedInstaller? InspectDirectory(string directory)
    {
        try
        {
            var version = SemanticVersion.Parse(Path.GetFileName(directory));
            if (!Directory.Exists(directory) || HasReparsePoint(directory)) return null;
            var file = new FileInfo(Path.Combine(directory, ReleaseVerifier.InstallerFor(RuntimeInformation.ProcessArchitecture)));
            return file.Exists && !file.Attributes.HasFlag(FileAttributes.ReparsePoint)
                ? new(version.ToString(), file.Length, file.LastWriteTimeUtc) : null;
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException) { return null; }
    }

    private static bool HasReparsePoint(string path)
    {
        for (var directory = new DirectoryInfo(Path.GetFullPath(path)); directory is not null; directory = directory.Parent)
            if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint)) return true;
        return false;
    }
}
