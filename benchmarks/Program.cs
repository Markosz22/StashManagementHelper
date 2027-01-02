using System.Diagnostics;
using StashManagementHelper.SortingStrategy;
using StashManagementHelper.Preview;
using StashManagementHelper.Editor;
using static StashManagementHelper.SortingStrategy.ItemTypes;

var source = PreviewSource.Sample(true, true, 3);
var rules = Rules.Defaults with
{
    Priority = [new("ItemType", SortOptions.Enabled | SortOptions.Descending),
                new("CellSize", SortOptions.Enabled | SortOptions.Descending)]
};
var first = rules.Move(true, Array.IndexOf(rules.Categories, ItemType.Backpacks), 0);
var ammo = source.Evaluate(rules).After!.Items.First(p => p.Name == "Rounds");
var items = Enumerable.Range(0, 720).Select(i => ammo with
{
    Id = i.ToString(), Position = new Cell(i % 10, i / 10, false)
}).ToArray();
var stash = source with
{
    Layout = new(10, 72, 0, false, true), Items = items, Native = items.Select(p => p.Id).ToArray()
};

// The same harness runs against the Stage 5 managed sources. Prices are
// deterministic stand-ins, excluding EFT calls, server time and rendering.
stash = stash with { PricesAvailable = false };
var value = rules with { Priority = [new("Value", SortOptions.Enabled | SortOptions.Descending)] };
var mixed = value with { Priority = [.. value.Priority, new("Weight", SortOptions.Enabled)] };
int reads = 0;
double? Read(string id)
{
    reads++;
    return 100 + id[^1] - '0';
}
var cache = new PreviewPrices(Read);
var priced = cache.ForRules(stash, value);
if (!priced.PricesAvailable || reads != items.Length) throw new InvalidOperationException("Bad price fixture");

if (args.Contains("--ranking"))
{
    var random = new Random(737);
    var keys = Enumerable.Range(0, 720).Select(i => (Item: i, Key: new SortKey(
        i % 7 == 0 ? random.Next(6, 196) : -1, random.Next(-1, 31),
        random.Next(1, 9), random.Next(1, 200) / 10f, random.Next(50000)))).ToArray();
    var ties = keys.Select(p => (p.Item, new SortKey(-1, p.Item % 4, 1, 1, 0))).ToArray();
    List<(string, bool)> defaults = [("ContainerSize", true), ("CellSize", true)];
    List<(string, bool)> all = [.. defaults, ("ItemType", false), ("Weight", true), ("Value", true)];
    List<(string, bool)> weight = [("Weight", true)];
    foreach (var n in new[] { 191, 720 })
    {
        var input = keys[..n];
        var tied = ties[..n];
        Measure($"default-{n}", _ => Rank(input, defaults), 0);
        Measure($"mixed-{n}", _ => Rank(input, all), 0);
        Measure($"ties-{n}", _ => Rank(tied, all), 0);
        Measure($"weight-{n}", _ => Rank(input, weight), 0);
    }
    var stacks = items.Select((p, i) => p with
    {
        Count = 1 + i * 17 % 59, Limit = 60, MergeGroup = (i % 80).ToString()
    }).ToArray();
    Measure("stacks-720", _ => Simulation.Predict(stash.Layout, stacks, defaults, stash.Native), 0);
    return;
}

Measure("edit", i => stash.Evaluate(i % 2 == 0 ? first : rules), 0);
Measure("value-off", _ => new PreviewPrices(Read).ForRules(stash, rules), 0);
Measure("fresh-quotes", _ => new PreviewPrices(Read).ForRules(stash, value), items.Length);
Measure("cached-edit", i =>
{
    var draft = i % 2 == 0 ? mixed : value;
    return cache.ForRules(priced, draft).Evaluate(draft);
}, 0);

void Measure(string name, Func<int, object> operation, int expectedReads)
{
    const int iterations = 256;
    const int batches = 11;
    var times = new double[batches];
    var allocations = new long[batches];
    object? last = null;
    for (int i = 0; i < 128; i++) last = operation(i);
    for (int batch = 0; batch < batches; batch++)
    {
        reads = 0;
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < iterations; i++) last = operation(i);
        times[batch] = Stopwatch.GetElapsedTime(start).TotalMicroseconds / iterations;
        allocations[batch] = (GC.GetAllocatedBytesForCurrentThread() - bytes) / iterations;
        if (reads != expectedReads * iterations) throw new InvalidOperationException(name);
    }
    GC.KeepAlive(last);
    Array.Sort(times);
    Array.Sort(allocations);
    Console.WriteLine($"{name} median-us={times[batches/2]:F3} median-bytes={allocations[batches/2]} reads={expectedReads}");
}

// Fully materialize both the Stage 6 LINQ result and any array-based candidate.
static int[] Rank((int Item, SortKey Key)[] keys, List<(string, bool)> criteria)
{
    IEnumerable<int> sorted = SortKey.Order(keys, criteria);
    return sorted as int[] ?? sorted.ToArray();
}
