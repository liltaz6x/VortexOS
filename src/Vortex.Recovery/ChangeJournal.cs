using Vortex.Core;

namespace Vortex.Recovery;

public enum ChangeStatus { Prepared, Applied, Reverting, Reverted, Conflict }
public sealed record ChangeRecord(Guid Id, Guid Transaction, string Operation, string Handler, string Before,
    string After, ChangeStatus Status, DateTimeOffset At, bool RestartRequired);

public sealed class ChangeJournal(string directory)
{
    private string JournalPath => Path.Combine(directory, "journal.json");

    public async Task<FileStream> AcquireAsync(CancellationToken token)
    {
        Directory.CreateDirectory(directory);
        for (var attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                return new FileStream(Path.Combine(directory, "operations.lock"), FileMode.OpenOrCreate,
                    FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (attempt < 30)
            {
                await Task.Delay(100, token);
            }
        }
    }

    public async Task<List<ChangeRecord>> ReadAsync(CancellationToken token = default) =>
        File.Exists(JournalPath) ? await VortexJson.ReadAsync<List<ChangeRecord>>(JournalPath, token) : [];

    public Task SaveAsync(List<ChangeRecord> entries, CancellationToken token = default) =>
        VortexJson.WriteAsync(JournalPath, entries, token);
}
