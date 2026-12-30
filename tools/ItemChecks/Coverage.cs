namespace ItemChecks;

internal record ItemClass(string Name, string Parent);
internal record Rule(string Type, string Category);

internal sealed class Coverage
{
    public List<string> Errors { get; } = [];
    public SortedDictionary<string, string> Rows { get; } = new(StringComparer.Ordinal);

    public Coverage(List<ItemClass> classes, List<Rule> rules, string[] categories,
        IReadOnlyDictionary<string, string> exclusions)
    {
        if (!rules.Select(r => r.Category).ToHashSet().SetEquals(categories))
            Errors.Add("Matcher categories differ from the ItemType enum.");
        var parents = classes.ToDictionary(c => c.Name, c => c.Parent);
        var winners = new HashSet<Rule>();
        foreach (var item in classes)
        {
            var lineage = new HashSet<string>();
            for (var name = item.Name; parents.TryGetValue(name, out var parent); name = parent)
                lineage.Add(name);

            var matches = rules.Where(r => lineage.Contains(r.Type)).ToArray();
            string result;
            if (exclusions.TryGetValue(item.Name, out var reason))
            {
                if (matches.Length > 0 || string.IsNullOrWhiteSpace(reason))
                    Errors.Add($"Invalid exclusion for {item.Name}. Must be unmatched with a reason.");
                result = $"Excluded: {reason}";
            }
            else if (matches.Length == 0)
            {
                result = "UNMATCHED";
                Errors.Add($"Unmatched: {item.Name} (base {item.Parent})");
            }
            else
            {
                winners.Add(matches[0]);
                result = matches[0].Category;
            }
            var trace = string.Join(", ", matches.Select(r => $"{r.Type}→{r.Category}"));
            Rows.Add(item.Name, $"{item.Name} | {item.Parent} | {trace} | {result}");
        }
        foreach (var key in exclusions.Keys.Except(parents.Keys))
            Errors.Add($"Stale exclusion: {key}");
        foreach (var rule in rules.Except(winners))
            Errors.Add($"Unreachable: {rule.Type} → {rule.Category}. Check earlier rules.");
        if (rules.Distinct().Count() != rules.Count)
            Errors.Add("Duplicate matcher.");
    }

    public void Compare(IEnumerable<string> reviewed)
    {
        var expected = reviewed.ToDictionary(line => line.Split(" | ")[0], StringComparer.Ordinal);
        foreach (var key in expected.Keys.Union(Rows.Keys).Order(StringComparer.Ordinal))
        {
            if (expected.GetValueOrDefault(key) == Rows.GetValueOrDefault(key))
                continue;
            if (expected.TryGetValue(key, out var old)) Errors.Add($"- {old}");
            if (Rows.TryGetValue(key, out var current)) Errors.Add($"+ {current}");
        }
    }
}
