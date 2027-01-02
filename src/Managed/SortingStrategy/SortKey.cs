#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace StashManagementHelper.SortingStrategy;

[Flags]
internal enum Metrics { None = 0, ContainerSize = 1, ItemType = 2, CellSize = 4, Weight = 8, Value = 16 }

internal sealed class SortPlan
{
    private readonly (Metrics Field, bool Descending)[] rules;
    internal Metrics Active { get; }

    internal SortPlan(List<(string Type, bool Descending)> criteria)
    {
        rules = new (Metrics, bool)[criteria.Count];
        for (int i = 0; i < criteria.Count; i++)
        {
            var (name, descending) = criteria[i];
            var field = Resolve(name);
            rules[i] = (field, descending);
            Active |= field;
        }
    }

    internal static Metrics Resolve(string name) => name switch
    {
        "ContainerSize" => Metrics.ContainerSize,
        "ItemType" => Metrics.ItemType,
        "CellSize" => Metrics.CellSize,
        "Weight" => Metrics.Weight,
        "Value" => Metrics.Value,
        _ => Metrics.None
    };

    internal T[] Order<T>((T Item, SortKey Key)[] keyed)
    {
        // A single LINQ selector is faster than dispatching a rule on every comparison.
        if (rules.Length == 1) return Single(keyed).ToArray();

        var indices = new int[keyed.Length];
        for (int i = 0; i < indices.Length; i++) indices[i] = i;
        indices.AsSpan().Sort(new ByKey<T>(keyed, rules));
        var result = new T[keyed.Length];
        for (int i = 0; i < result.Length; i++) result[i] = keyed[indices[i]].Item;
        return result;
    }

    private IEnumerable<T> Single<T>((T Item, SortKey Key)[] keyed)
    {
        var (field, descending) = rules[0];
        var indices = Enumerable.Range(0, keyed.Length);
        Func<int, double> select = field switch
        {
            Metrics.Weight => i => keyed[i].Key.Weight,
            Metrics.Value => i => keyed[i].Key.Value,
            _ => i => keyed[i].Key.Metric(field, descending)
        };
        return (descending ? indices.OrderByDescending(select) : indices.OrderBy(select))
            .Select(i => keyed[i].Item);
    }

    private readonly struct ByKey<T>((T Item, SortKey Key)[] keyed,
        (Metrics Field, bool Descending)[] rules) : IComparer<int>
    {
        public int Compare(int x, int y)
        {
            ref readonly var a = ref keyed[x].Key;
            ref readonly var b = ref keyed[y].Key;
            foreach (var (field, descending) in rules)
            {
                int result = field switch
                {
                    Metrics.ContainerSize => a.ContainerSize.CompareTo(b.ContainerSize),
                    Metrics.ItemType => a.TypeRank(descending).CompareTo(b.TypeRank(descending)),
                    Metrics.CellSize => a.CellSize.CompareTo(b.CellSize),
                    Metrics.Weight => a.Weight.CompareTo(b.Weight),
                    Metrics.Value => a.Value.CompareTo(b.Value),
                    _ => 0
                };
                if (result != 0) return descending ? -result : result;
            }
            return x.CompareTo(y);
        }
    }
}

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
    internal int TypeRank(bool descending) => ItemType < 0 && !descending ? int.MaxValue : ItemType;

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

    public static T[] Order<T>((T Item, SortKey Key)[] keyed, List<(string Type, bool Descending)> criteria)
        => new SortPlan(criteria).Order(keyed);

    // Every current int and float key is represented exactly by a double.
    internal double Metric(Metrics type, bool descending) => type switch
    {
        Metrics.ContainerSize => ContainerSize,
        Metrics.ItemType => TypeRank(descending),
        Metrics.CellSize => CellSize,
        Metrics.Weight => Weight,
        Metrics.Value => Value,
        _ => 0
    };

    public string DecidingRule(SortKey other, List<(string Type, bool Descending)> criteria)
    {
        foreach (var (type, descending) in criteria)
        {
            var field = SortPlan.Resolve(type);
            if (!Metric(field, descending).Equals(other.Metric(field, descending))) return type;
        }
        return "Tie";
    }
}
