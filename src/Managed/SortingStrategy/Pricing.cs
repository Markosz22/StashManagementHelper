#nullable enable
using System;
using System.Collections.Generic;

namespace StashManagementHelper.SortingStrategy;

// An empty set of offers is worth zero. An unconvertible positive offer
// invalidates the entire comparison, even if a different trader buys for RUB.
internal struct BestOffer
{
    internal const string Roubles = "5449016a4bdc2d6f028b456f";
    public double Value { get; private set; }

    public bool Include(double amount, string? currency, Dictionary<string, double> rates)
    {
        if (amount <= 0) return true;
        if (currency != Roubles)
        {
            if (currency == null || !rates.TryGetValue(currency, out var rate) || !(rate > 0)) return false;
            amount *= rate;
        }
        if (!double.IsFinite(amount)) return false;
        Value = Math.Max(Value, amount);
        return true;
    }
}

internal static class Pricing
{
    // Both callers own a fresh per-operation list. Preserve all remaining
    // directions and tie breakers, and never mix priced and unpriced keys.
    public static bool OmitValue(List<(string Type, bool Descending)> criteria) =>
        criteria.RemoveAll(static c => c.Type == "Value") != 0;
}
