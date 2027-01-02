#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using StashManagementHelper.Editor;
using StashManagementHelper.SortingStrategy;

namespace StashManagementHelper.Preview;

// Each stash capture owns a cache. Sorting needs original stack values,
// while the inspector can request a single resized stack.
internal sealed class PreviewPrices(Func<string, double?> read)
{
    private readonly Dictionary<string, double?> prices = new();
    private bool attempted;

    public void Invalidate()
    {
        prices.Clear();
        attempted = false;
    }

    public double? Price(string id)
    {
        if (!prices.TryGetValue(id, out var value)) prices[id] = value = read(id);
        return value;
    }

    public PreviewSource ForRules(PreviewSource source, Rules rules)
    {
        if (attempted || !rules.Priority.Any(r => r.Enabled && r.Id == "Value")) return source;
        attempted = true;
        prices.EnsureCapacity(source.Items.Length);
        var items = new Piece[source.Items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            var p = source.Items[i];
            if (p.Fixed) { items[i] = p; continue; }
            if (Price(p.Id) is not double value) return source;
            var k = p.Key;
            items[i] = p with { Key = new SortKey(k.ContainerSize, k.ItemType, k.CellSize, k.Weight, value) };
        }
        return source with { Items = items, PricesAvailable = true };
    }
}
