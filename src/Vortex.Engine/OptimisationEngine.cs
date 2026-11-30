using Vortex.Core;
using Vortex.Recovery;

namespace Vortex.Engine;

public sealed class OptimisationEngine(PlaybookCatalog catalog, ChangeJournal journal,
    IEnumerable<IOperationHandler> handlers)
{
    private readonly Dictionary<string, IOperationHandler> handlers = handlers.ToDictionary(item => item.Key, StringComparer.Ordinal);

    public async Task<IReadOnlyList<PreviewItem>> PreviewAsync(VortexConfiguration config, SystemReport system,
        CompatibilityResult compatibility, CancellationToken token = default)
    {
        config.Validate();
        List<PreviewItem> plan = [];
        var ordered = catalog.Order(config.Edition, config.Selection);
        if (ordered.GroupBy(spec => spec.Handler).Any(group => group.Count() > 1))
            throw new InvalidDataException("Select only one value for each setting.");
        foreach (var spec in ordered)
            plan.Add(await PreviewOneAsync(spec, system, compatibility, plan, token));
        return plan;
    }

    public async Task<ApplyResult> ApplyAsync(VortexConfiguration config, SystemReport system,
        CompatibilityResult compatibility, IProgress<OperationEvent>? progress = null, CancellationToken token = default)
    {
        await using var held = await journal.AcquireAsync(token);
        var history = await journal.ReadAsync(token);
        if (history.Any(item => item.Status is ChangeStatus.Prepared or ChangeStatus.Reverting or ChangeStatus.Conflict))
            throw new InvalidOperationException("Resolve interrupted or conflicting changes in Recovery before applying another selection.");
        var preview = await PreviewAsync(config, system, compatibility, token);
        var blocked = preview.FirstOrDefault(item => item.State == PreviewState.Blocked);
        if (blocked is not null) throw new InvalidOperationException($"{blocked.Name}: {blocked.Reason}");

        var transaction = Guid.NewGuid();
        int applied = 0, skipped = 0;
        bool restart = false;
        try
        {
            foreach (var spec in catalog.Order(config.Edition, config.Selection))
            {
                token.ThrowIfCancellationRequested();
                var handler = handlers[spec.Handler];
                var before = await handler.DetectAsync(token);
                var after = await handler.ResolveAsync(spec.Desired, token);
                if (handler.IsEqual(after, before))
                {
                    skipped++;
                    progress?.Report(new(spec.Id, "Verify", "Already configured."));
                    continue;
                }

                var entry = new ChangeRecord(Guid.NewGuid(), transaction, spec.Id, spec.Handler, before, after,
                    ChangeStatus.Prepared, DateTimeOffset.UtcNow, spec.RestartRequired);
                history.Add(entry);
                await journal.SaveAsync(history, token);
                progress?.Report(new(spec.Id, "Apply", "Previous setting recorded."));
                await handler.WriteAsync(after, token);
                if (!handler.IsEqual(after, await handler.DetectAsync(token)))
                    throw new InvalidOperationException($"Verification failed for {spec.Name}.");
                history[^1] = entry with { Status = ChangeStatus.Applied };
                await journal.SaveAsync(history, token);
                applied++;
                restart |= spec.RestartRequired;
                progress?.Report(new(spec.Id, "Verify", "Verified and recorded."));
            }
        }
        catch
        {
            for (var index = history.Count - 1; index >= 0 && history[index].Transaction == transaction; index--)
            {
                try
                {
                    await RevertAsync(history, index, progress, CancellationToken.None);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    progress?.Report(new(history[index].Operation, "Rollback", "Automatic recovery stopped. Inspect the journal."));
                    break;
                }
            }
            throw;
        }
        return new(transaction, applied, skipped, restart);
    }

    public async Task<int> RollbackAsync(Guid? id, IProgress<OperationEvent>? progress = null,
        CancellationToken token = default, CompatibilityResult? compatibility = null)
    {
        await using var held = await journal.AcquireAsync(token);
        var history = await journal.ReadAsync(token);
        if (compatibility is not null && history.Any(item => item.Status != ChangeStatus.Reverted &&
            (id is null || item.Id == id) &&
            (!catalog.Operations.TryGetValue(item.Operation, out var spec) || !spec.CanApply(compatibility))))
            throw new InvalidOperationException("This Windows build lacks VM evidence for rolling back one or more of these changes.");
        var count = 0;
        for (var index = history.Count - 1; index >= 0; index--)
        {
            var item = history[index];
            if (item.Status == ChangeStatus.Reverted || (id is not null && item.Id != id)) continue;
            if (history.Skip(index + 1).Any(next => next.Handler == item.Handler && next.Status != ChangeStatus.Reverted))
                throw new InvalidOperationException("Roll back the newer change to this setting first.");
            await RevertAsync(history, index, progress, token);
            count++;
        }
        return count;
    }

    public async Task<IReadOnlyList<OperationEvent>> VerifyAsync(CancellationToken token = default)
    {
        var history = await journal.ReadAsync(token);
        List<OperationEvent> results = [];
        foreach (var item in history.Where(item => item.Status != ChangeStatus.Reverted).Reverse().DistinctBy(item => item.Handler))
        {
            if (item.Status != ChangeStatus.Applied)
            {
                results.Add(new(item.Operation, "Recovery", $"Journal status: {item.Status}. Review the recorded change."));
                continue;
            }
            var result = handlers.TryGetValue(item.Handler, out var handler) &&
                handler.IsEqual(item.After, await handler.DetectAsync(token));
            results.Add(new(item.Operation, "Verify", result ? "The expected setting is active." : "The setting differs from the journal."));
        }
        return results;
    }

    private async Task RevertAsync(List<ChangeRecord> entries, int index, IProgress<OperationEvent>? progress,
        CancellationToken token)
    {
        var entry = entries[index];
        if (!handlers.TryGetValue(entry.Handler, out var handler))
            throw new InvalidOperationException($"Handler for {entry.Operation} is unavailable.");
        var current = await handler.DetectAsync(token);
        if (!handler.IsEqual(entry.Before, current))
        {
            if (!handler.IsEqual(entry.After, current))
            {
                entries[index] = entry with { Status = ChangeStatus.Conflict };
                await journal.SaveAsync(entries, token);
                throw new InvalidOperationException($"The current setting for {entry.Operation} differs from both saved states.");
            }
            entries[index] = entry with { Status = ChangeStatus.Reverting };
            await journal.SaveAsync(entries, token);
            await handler.WriteAsync(entry.Before, token);
            if (!handler.IsEqual(entry.Before, await handler.DetectAsync(token)))
                throw new InvalidOperationException($"Rollback verification failed for {entry.Operation}.");
        }
        entries[index] = entry with { Status = ChangeStatus.Reverted };
        await journal.SaveAsync(entries, token);
        progress?.Report(new(entry.Operation, "Rollback", "Previous setting verified."));
    }

    private async Task<PreviewItem> PreviewOneAsync(OperationSpec spec, SystemReport system,
        CompatibilityResult compatibility, List<PreviewItem> previous, CancellationToken token)
    {
        PreviewItem Response(PreviewState state, string reason) =>
            new(spec.Id, spec.Name, spec.Description, spec.Category, spec.Risk, spec.Privilege, spec.RestartRequired, state, reason);

        if (!spec.Builds.Contains(system.Build) || !spec.CanApply(compatibility))
            return Response(PreviewState.Blocked, "This Windows build, edition, and update revision lack VM validation for this change.");
        if (spec.Privilege != Privilege.CurrentUser || !handlers.TryGetValue(spec.Handler, out var handler) ||
            handler.Privilege != spec.Privilege || !handler.Accepts(spec.Desired))
            return Response(PreviewState.Blocked, "No approved handler can perform this selection.");
        if (spec.Dependencies.Any(id => previous.Any(item => item.Id == id && item.State == PreviewState.Blocked)))
            return Response(PreviewState.Blocked, "A required change is unavailable.");
        try
        {
            var before = await handler.DetectAsync(token);
            var after = await handler.ResolveAsync(spec.Desired, token);
            return handler.IsEqual(after, before)
                ? Response(PreviewState.AlreadySet, "The expected setting is already active.")
                : Response(PreviewState.Ready, spec.Apply);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            return Response(PreviewState.Blocked, ex is InvalidOperationException or FileNotFoundException
                ? ex.Message
                : "Windows could not read this setting. Check Windows Personalisation settings and retry. Error: " + ex.GetType().Name);
        }
    }
}
