#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using StashManagementHelper.SortingStrategy;
using Category = StashManagementHelper.SortingStrategy.ItemTypes.ItemType;

namespace StashManagementHelper.Editor;

internal readonly record struct Rule(string Id, SortOptions Flags)
{
    public bool Enabled => Flags.HasFlag(SortOptions.Enabled);
    public bool Descending => Flags.HasFlag(SortOptions.Descending);
    public string Name => Id switch
    {
        "ContainerSize" => "Container size",
        "CellSize" => "Item size",
        "ItemType" => "Item type",
        "Value" => "Trader value",
        _ => "Weight"
    };
    public string Direction => Id switch
    {
        "ItemType" => "List order",
        "Value" => Descending ? "Highest first" : "Lowest first",
        "Weight" => Descending ? "Heaviest first" : "Lightest first",
        _ => Descending ? "Largest first" : "Smallest first"
    };
}

internal sealed record Rules(SortEnum Mode, Rule[] Priority, Category[] Categories, bool CountCrates)
{
    public static Rules Defaults => new(SortEnum.Custom, SortConfiguration.DefaultCriteria.Select(id =>
        new Rule(id, id is "ContainerSize" or "CellSize" ? SortOptions.Enabled | SortOptions.Descending : SortOptions.None)).ToArray(),
        [.. ItemTypes.DefaultOrder], false);

    public static Rules Read(SortConfiguration config, SortEnum mode, Func<string, SortOptions> flags, bool crates)
    {
        var known = SortConfiguration.DefaultCriteria;
        var list = config.Criteria.Where(known.Contains).Concat(known.Except(config.Criteria))
            .Select(id => new Rule(id, config.Criteria.Contains(id) ? flags(id) : flags(id) & ~SortOptions.Enabled)).ToArray();
        var types = config.Types.ToArray();
        if (flags("ItemType").HasFlag(SortOptions.Descending)) Array.Reverse(types);
        return new(mode, list, types, crates);
    }

    public Category[] StoredCategories => Priority.First(r => r.Id == "ItemType").Descending
        ? Categories.Reverse().ToArray() : Categories;

    public bool Same(Rules other) => Mode == other.Mode && CountCrates == other.CountCrates &&
        Priority.SequenceEqual(other.Priority) && Categories.SequenceEqual(other.Categories);

    public Rules Toggle(int index, SortOptions bit)
    {
        var rules = Priority.ToArray();
        var rule = rules[index];
        rules[index] = rule with { Flags = rule.Flags ^ bit };
        return this with { Priority = rules };
    }

    public Rules Move(bool categories, int from, int to)
    {
        static T[] Reorder<T>(T[] source, int from, int to)
        {
            var list = source.ToList();
            list.RemoveAt(from);
            list.Insert(to, source[from]);
            return list.ToArray();
        }
        return categories ? this with { Categories = Reorder(Categories, from, to) }
            : this with { Priority = Reorder(Priority, from, to) };
    }

    public Rules Reverse() => this with { Categories = Categories.Reverse().ToArray() };
}

internal sealed class Draft
{
    private Rules saved;
    internal void MarkSaved() => saved = Current;
    public Draft(Rules initial) => Current = saved = initial;
    private readonly Stack<Rules> undo = new(), redo = new();
    public Rules Current { get; private set; }
    public bool Dirty => !Current.Same(saved);
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;
    public void Change(Rules next)
    {
        if (next.Same(Current)) return;
        undo.Push(Current);
        redo.Clear();
        Current = next;
    }
    public void Undo() => Step(undo, redo);
    public void Redo() => Step(redo, undo);
    private void Step(Stack<Rules> from, Stack<Rules> to)
    {
        if (!from.TryPop(out var next)) return;
        to.Push(Current);
        Current = next;
    }
}
