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

void Evaluate(int count)
{
    for (int i = 0; i < count; i++)
        stash.Evaluate(i % 2 == 0 ? first : rules);
}

Evaluate(32);
const int iterations = 256;
long start = System.Diagnostics.Stopwatch.GetTimestamp();
long bytes = GC.GetAllocatedBytesForCurrentThread();
Evaluate(iterations);
long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start);
Console.WriteLine($"720 items, {iterations} edits, {elapsed.TotalMilliseconds / iterations:F3} ms and {allocated / iterations:N0} bytes per evaluation");
