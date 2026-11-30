using Vortex.Core;

namespace Vortex.Windows;

public static class StorageInventory
{
    public static Task<StorageEstimate[]> ScanAsync(CancellationToken token = default) => Task.Run(() =>
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        (string Category, string Path)[] locations =
        [
            ("User temporary files", Path.GetTempPath()),
            ("Downloads", Path.Combine(profile, "Downloads")),
            ("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            ("Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)),
            ("Videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)),
            ("Music", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)),
            ("NuGet packages", Path.Combine(profile, ".nuget", "packages")),
            ("npm cache", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "npm-cache")),
            ("pip cache", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "pip", "Cache")),
            ("Cargo cache", Path.Combine(profile, ".cargo", "registry"))
        ];
        return locations.Select(item => Estimate(item.Category, item.Path, token)).ToArray();
    }, token);

    public static StorageEstimate Estimate(string category, string path, CancellationToken token)
    {
        long bytes = 0;
        int files = 0, skipped = 0;
        var directories = new Stack<string>();
        if (Directory.Exists(path)) directories.Push(path);
        while (directories.TryPop(out var directory))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint))
                {
                    skipped++;
                    continue;
                }
                foreach (var item in new DirectoryInfo(directory).EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    if (item.Attributes.HasFlag(FileAttributes.ReparsePoint)) skipped++;
                    else if (item is DirectoryInfo) directories.Push(item.FullName);
                    else if (item is FileInfo file)
                    {
                        bytes += file.Length;
                        files++;
                    }
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { skipped++; }
        }
        return new(category, bytes, files, skipped);
    }
}
