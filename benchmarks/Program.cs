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
