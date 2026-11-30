namespace Vortex.Core;

public sealed record OperationSpec(
    string Id, string Name, string Description, string Category, string Handler, string Desired,
    int[] Builds, Edition[] Editions, Risk Risk, Privilege Privilege, string[] Dependencies,
    string Detection, string Apply, string Verification, string Rollback, bool RestartRequired,
    bool RuntimeGuarded = false)
{
    public bool CanApply(CompatibilityResult compatibility) => RuntimeGuarded || compatibility.CanApply(Id);
}

public sealed record Playbook(int Schema, Edition Edition, string Name, OperationSpec[] Operations);

public sealed class PlaybookCatalog
{
    public IReadOnlyDictionary<string, OperationSpec> Operations { get; }
    public IReadOnlyDictionary<Edition, Playbook> Editions { get; }

    public PlaybookCatalog(IEnumerable<Playbook> playbooks)
    {
        var books = playbooks.ToArray();
        if (books.Any(book => book.Schema != 1 || !Enum.IsDefined(book.Edition) ||
            string.IsNullOrWhiteSpace(book.Name) || book.Operations is null) ||
            books.Select(book => book.Edition).Distinct().Count() != books.Length)
            throw new InvalidDataException("The playbook catalog has an invalid or duplicate edition.");
        Editions = books.ToDictionary(book => book.Edition);

        Dictionary<string, OperationSpec> operations = new(StringComparer.Ordinal);
        foreach (var book in books)
        {
            HashSet<string> unique = new(StringComparer.Ordinal);
            foreach (var item in book.Operations)
            {
                Validate(item);
                if (!item.Editions.Contains(book.Edition) || !unique.Add(item.Id))
                    throw new InvalidDataException("An edition has an invalid or duplicate operation.");
                if (operations.TryGetValue(item.Id, out var previous) &&
                    System.Text.Json.JsonSerializer.Serialize(previous, VortexJson.Options) !=
                    System.Text.Json.JsonSerializer.Serialize(item, VortexJson.Options))
                    throw new InvalidDataException($"Conflicting definitions for {item.Id}.");
                operations[item.Id] = item;
            }
        }
        Operations = operations;

        foreach (var book in books)
            Order(book.Edition, book.Operations.Select(item => item.Id));
    }

    public static async Task<PlaybookCatalog> LoadAsync(string root, CancellationToken token = default)
    {
        List<Playbook> playbooks = [];
        foreach (var file in Directory.EnumerateFiles(root, "*.vortex.json", SearchOption.AllDirectories).Order())
            playbooks.Add(await VortexJson.ReadAsync<Playbook>(file, token));
        return new(playbooks);
    }

    public IReadOnlyList<OperationSpec> Order(Edition edition, IEnumerable<string> ids)
    {
        if (!Editions.TryGetValue(edition, out var book))
            throw new InvalidDataException("The selected edition is missing.");
        var available = book.Operations.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var requested = ids.ToHashSet(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        List<OperationSpec> ordered = [];
        foreach (var id in requested) Visit(id);
        return ordered;

        void Visit(string id)
        {
            if (visited.Contains(id)) return;
            if (!requested.Contains(id) || !available.TryGetValue(id, out var item))
                throw new InvalidDataException($"Operation {id} is unavailable or a dependency was deselected.");
            if (!visiting.Add(id)) throw new InvalidDataException($"Cyclic dependency at {id}.");
            foreach (var dependency in item.Dependencies) Visit(dependency);
            visiting.Remove(id);
            visited.Add(id);
            ordered.Add(item);
        }
    }

    private static void Validate(OperationSpec item)
    {
        if (!Identifiers.IsValid(item.Id) || !Identifiers.IsValid(item.Handler) ||
            new[] { item.Name, item.Description, item.Category, item.Desired, item.Detection,
                item.Apply, item.Verification, item.Rollback }.Any(string.IsNullOrWhiteSpace) ||
            item.Builds is not { Length: > 0 } || item.Builds.Any(build => build <= 0) ||
            item.Editions is not { Length: > 0 } || item.Editions.Any(edition => !Enum.IsDefined(edition)) ||
            !Enum.IsDefined(item.Risk) || !Enum.IsDefined(item.Privilege) ||
            (item.RuntimeGuarded && (item.Risk != Risk.Low || item.Privilege != Privilege.CurrentUser)) ||
            item.Dependencies is null || item.Dependencies.Any(id => !Identifiers.IsValid(id)))
            throw new InvalidDataException("An operation is missing required metadata.");
    }
}
