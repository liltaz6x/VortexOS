using System.Runtime.InteropServices;

namespace Vortex.Core;

public sealed record VmEvidence(int Revision, DateOnly TestedOn, string Reference, string[] Operations);
public sealed record CompatibilityTarget(int Build, string Release, string EditionId, Architecture Architecture,
    DateOnly? SecuritySupportEnds, VmEvidence[] Validations, string Notes);
public sealed record CompatibilityResult(MatchState State, string Message, bool SecuritySupportEnded,
    IReadOnlySet<string> ValidatedOperations)
{
    public bool CanApply(string operation) => State == MatchState.Validated && ValidatedOperations.Contains(operation);
}

public sealed class CompatibilityCatalog
{
    private readonly CompatibilityTarget[] targets;

    public CompatibilityCatalog(IEnumerable<CompatibilityTarget> targets)
    {
        this.targets = targets.ToArray();
        if (this.targets.Any(entry => entry.Build <= 0 || string.IsNullOrWhiteSpace(entry.EditionId) ||
            entry.Validations is null || entry.Validations.Any(run => run.Revision < 0 ||
                string.IsNullOrWhiteSpace(run.Reference) || run.Operations is null || run.Operations.Length == 0 ||
                run.Operations.Any(id => !Identifiers.IsValid(id)))) ||
            this.targets.DistinctBy(entry => (entry.Build, entry.EditionId.ToUpperInvariant(), entry.Architecture)).Count()
                != this.targets.Length)
            throw new InvalidDataException("Invalid or duplicate compatibility entries.");
    }

    public static async Task<CompatibilityCatalog> LoadAsync(string root, CancellationToken token = default)
    {
        List<CompatibilityTarget> entries = [];
        foreach (var file in Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories).Order())
            entries.AddRange(await VortexJson.ReadAsync<CompatibilityTarget[]>(file, token));
        return new(entries);
    }

    public CompatibilityResult Evaluate(SystemReport report, DateOnly today)
    {
        var target = targets.SingleOrDefault(entry => entry.Build == report.Build &&
            entry.EditionId.Equals(report.EditionId, StringComparison.OrdinalIgnoreCase) &&
            entry.Architecture == report.Architecture);
        if (target is null)
            return new(MatchState.Unknown, "Windows build, edition, or architecture is an unknown target. Diagnostics are available.", false,
                new HashSet<string>(StringComparer.Ordinal));

        var ended = target.SecuritySupportEnds is { } date && date < today;
        var operations = target.Validations.Where(run => run.Revision == report.Revision && run.TestedOn <= today)
            .SelectMany(run => run.Operations).ToHashSet(StringComparer.Ordinal);
        var message = operations.Count == 0
            ? $"Windows {target.Release} is a candidate target. This update revision is diagnostic-only."
            : $"Windows {target.Release} has VM evidence for {operations.Count} operation(s).";
        if (ended)
            message += " Regular Microsoft security servicing for this edition has ended. Check ESU eligibility if applicable.";
        return new(operations.Count == 0 ? MatchState.DiagnosticOnly : MatchState.Validated, message, ended, operations);
    }
}
