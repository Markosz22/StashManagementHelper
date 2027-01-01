#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace StashManagementHelper.SortingStrategy;

internal readonly struct SortKey
{
    public readonly float ContainerSize;
    public readonly int ItemType;
    public readonly int CellSize;
    public readonly float Weight;
    public readonly double Value;

    public SortKey(float containerSize, int itemType, int cellSize, float weight, double value)
    {
        ContainerSize = containerSize;
        ItemType = itemType;
        CellSize = cellSize;
        Weight = weight;
        Value = value;
    }

    // Reverse the known ranks only. An unknown stays last within ties on earlier criteria.
    private int TypeRank(bool descending) => ItemType < 0 && !descending ? int.MaxValue : ItemType;

    public static float GridCapacity(IEnumerable<(int Width, int Height)> grids)
    {
        int slots = 0;
        foreach (var (width, height) in grids)
            if (width > 0 && height > 0)
                slots += width * height;
        return slots > 0 ? slots : -1f;
    }

    public static float Capacity(float? reported, bool singleUse, bool countSingleUse)
        => singleUse && !countSingleUse ? -1f : reported ?? -1f;

    public static IEnumerable<T> Order<T>((T Item, SortKey Key)[] keyed, List<(string Type, bool Descending)> criteria)
    {
        IEnumerable<(T Item, SortKey Key)> ordered = keyed;
        for (var i = 0; i < criteria.Count; i++)
        {
            var (type, descending) = criteria[i];
            ordered = Apply(ordered, x => x.Key.Metric(type, descending), descending, isPrimary: i == 0);
        }

        return ordered.Select(x => x.Item);
    }

    private static IOrderedEnumerable<T> Apply<T, TKey>(
        IEnumerable<T> source,
        Func<T, TKey> selector,
        bool descending,
        bool isPrimary)
        where TKey : IComparable<TKey>
    {
        if (isPrimary)
        {
            return descending ? source.OrderByDescending(selector) : source.OrderBy(selector);
        }

        var ordered = (IOrderedEnumerable<T>)source;
        return descending ? ordered.ThenByDescending(selector) : ordered.ThenBy(selector);
    }

    // Every current int and float key is represented exactly by a double.
    private double Metric(string type, bool descending) => type switch
    {
        "ContainerSize" => ContainerSize,
        "ItemType" => TypeRank(descending),
        "CellSize" => CellSize,
        "Weight" => Weight,
        "Value" => Value,
        _ => 0
    };

    public string DecidingRule(SortKey other, List<(string Type, bool Descending)> criteria)
    {
        foreach (var (type, descending) in criteria)
            if (!Metric(type, descending).Equals(other.Metric(type, descending))) return type;
        return "Tie";
    }
}
