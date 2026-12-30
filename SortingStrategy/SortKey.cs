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

    public static float Capacity(float? reported, bool singleUse, bool countSingleUse)
        => singleUse && !countSingleUse ? -1f : reported ?? -1f;

    public static IEnumerable<T> Order<T>((T Item, SortKey Key)[] keyed, List<(string Type, bool Descending)> criteria)
    {
        IEnumerable<(T Item, SortKey Key)> ordered = keyed;
        for (var i = 0; i < criteria.Count; i++)
        {
            var (type, descending) = criteria[i];
            ordered = ApplyCriterion(ordered, type, descending, isPrimary: i == 0);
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

    private static IOrderedEnumerable<(T Item, SortKey Key)> ApplyCriterion<T>(
        IEnumerable<(T Item, SortKey Key)> source,
        string sortType,
        bool descending,
        bool isPrimary)
    {
        return sortType switch
        {
            "ContainerSize" => Apply(source, x => x.Key.ContainerSize, descending, isPrimary),
            "ItemType" => Apply(source, x => x.Key.TypeRank(descending), descending, isPrimary),
            "CellSize" => Apply(source, x => x.Key.CellSize, descending, isPrimary),
            "Weight" => Apply(source, x => x.Key.Weight, descending, isPrimary),
            "Value" => Apply(source, x => x.Key.Value, descending, isPrimary),
            _ => Apply(source, _ => 0, descending, isPrimary),
        };
    }
}
