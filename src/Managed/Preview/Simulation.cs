#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using StashManagementHelper.SortingStrategy;

namespace StashManagementHelper.Preview;

internal readonly record struct Cell(int X, int Y, bool Vertical);

internal sealed record Piece(string Id, string Name, SortKey Key, int Width, int Height,
    Cell? Position, bool Fixed = false, int Count = 1, int Limit = 1, string? MergeGroup = null,
    (int Width, int Height)? FoldedSize = null);

internal sealed record Layout(int Width, int Height, int Skip, bool Flip, bool Rotate);

internal sealed record Prediction(Piece[] Items, string[] Warnings, bool Merged = false);

internal static class Simulation
{
    public static Prediction Predict(Layout layout, Piece[] source, List<(string Type, bool Descending)> criteria,
        string[]? nativeOrder = null, bool stackFirst = false, bool merge = true)
    {
        if (criteria.Count == 0) throw new InvalidOperationException("Native ordering is unavailable.");
        var warnings = new List<string>();
        var pieces = stackFirst ? StackBeforeSort(source) : (Piece[])source.Clone();
        if (merge) pieces = Merge(pieces);
        var merged = !pieces.SequenceEqual(source);
        if (merged)
            warnings.Add("Stack transfers are estimated. EFT can reject a transfer.");
        if (pieces.Any(p => p.FoldedSize.HasValue))
        {
            warnings.Add("Folded dimensions are estimated before the game accepts the fold.");
            for (int i = 0; i < pieces.Length; i++)
            {
                var p = pieces[i];
                if (p.Fixed || p.FoldedSize is not { } size)
                    continue;
                var k = p.Key;
                pieces[i] = p with { Width = size.Width, Height = size.Height,
                    Key = new(k.ContainerSize, k.ItemType, size.Width * size.Height, k.Weight, k.Value) };
            }
        }
        if (criteria.Any(c => c.Type == "Value"))
            warnings.Add("Cached trader prices may change before sorting.");

        // Live custom sorting is stable over ItemSorter.Sort's result. Keep merge selection
        // in grid order, then inherit native order for the surviving movable items only.
        var movable = pieces.Where(p => !p.Fixed).ToArray();
        if (nativeOrder != null)
        {
            var ids = source.Where(p => !p.Fixed).Select(p => p.Id).ToHashSet();
            if (nativeOrder.Length != ids.Count || !ids.SetEquals(nativeOrder))
                throw new InvalidOperationException("EFT returned a different set of movable items.");
            var survivors = movable.ToDictionary(p => p.Id);
            movable = nativeOrder.Where(survivors.ContainsKey).Select(id => survivors[id]).ToArray();
        }
        var ordered = SortKey.Order(movable.Select(p => (p, p.Key)).ToArray(), criteria);
        if (nativeOrder == null && ordered.Zip(ordered.Skip(1)).Any(pair => pair.First.Key.DecidingRule(pair.Second.Key, criteria) == "Tie"))
            warnings.Add("Ties use snapshot order. EFT may supply tied items in a different order.");

        var occupied = new bool[layout.Width, layout.Height];
        var skip = Math.Clamp(layout.Skip, 0, layout.Height / 2);
        // Occupancy only grows during this prediction. Earlier failed positions
        // stay blocked for every item with the same oriented footprint.
        var starts = new Dictionary<(int Width, int Height), (int Row, int Col)>();
        var result = new List<Piece>(pieces.Length);
        foreach (var piece in pieces.Where(p => p.Fixed))
        {
            Reserve(piece);
            result.Add(piece);
        }

        foreach (var piece in ordered)
        {
            var best = Find(piece.Width, piece.Height, false);
            if (piece.Width != piece.Height && (layout.Rotate || best == null))
            {
                var other = Find(piece.Height, piece.Width, true);
                // Match ChooseHigherPlacement even during a reversed scan.
                if (best == null || other?.Y < best.Value.Y) best = other;
            }
            var placed = piece with { Position = best };
            if (best != null) Reserve(placed);
            result.Add(placed);
        }
        if (result.Any(p => p.Position == null))
            warnings.Add("Some items did not fit. EFT may cancel or retry the sort.");
        return new(result.ToArray(), warnings.ToArray(), merged);

        void Reserve(Piece piece)
        {
            var cell = piece.Position ?? throw new InvalidOperationException("Missing fixed position.");
            var (w, h) = cell.Vertical ? (piece.Height, piece.Width) : (piece.Width, piece.Height);
            for (int y = cell.Y; y < cell.Y + h; y++)
                for (int x = cell.X; x < cell.X + w; x++)
                    occupied[x, y] = true;
        }

        Cell? Find(int w, int h, bool vertical)
        {
            if (!starts.TryGetValue((w, h), out var start)) start = (skip, 0);
            for (int row = start.Row; row <= layout.Height - h; row++)
            {
                var y = layout.Flip ? layout.Height - h - row : row;
                for (int col = row == start.Row ? start.Col : 0; col <= layout.Width - w; col++)
                {
                    var x = layout.Flip ? layout.Width - w - col : col;
                    if (!Fits(x, y, w, h)) continue;
                    // Recheck this candidate next time. The other orientation may win.
                    starts[(w, h)] = (row, col);
                    return new(x, y, vertical);
                }
            }
            starts[(w, h)] = (layout.Height, 0);
            return null;
        }

        bool Fits(int x, int y, int w, int h)
        {
            for (int j = y; j < y + h; j++)
                for (int i = x; i < x + w; i++)
                    if (occupied[i, j]) return false;
            return true;
        }
    }

    // UIFixes 7 StackFirstPatch runs before ItemManipulator.Sort. Each partial
    // stack gets one transfer attempt into the first compatible stack in grid order.
    internal static Piece[] StackBeforeSort(Piece[] source)
    {
        var items = (Piece[])source.Clone();
        for (int i = items.Length - 1; i >= 0; i--)
        {
            var from = items[i];
            if (from.Fixed || from.MergeGroup == null || from.Count <= 0 || from.Count >= from.Limit) continue;
            for (int j = 0; j < items.Length; j++)
            {
                var target = items[j];
                if (i == j || target.Fixed || target.Count <= 0 || target.Count >= target.Limit ||
                    target.MergeGroup != from.MergeGroup) continue;
                var transfer = Math.Min(target.Limit - target.Count, from.Count);
                items[j] = Resize(target, target.Count + transfer);
                items[i] = Resize(from, from.Count - transfer);
                break;
            }
        }
        return items.Where(p => p.Count > 0).ToArray();
    }

    internal static bool MatchesStart(Piece[] before, Piece[] current, bool stackFirst)
    {
        var expected = stackFirst ? StackBeforeSort(before) : before;
        if (expected.Length != current.Length) return false;
        var actual = current.ToDictionary(p => p.Id);
        var original = before.ToDictionary(p => p.Id);
        foreach (var p in expected)
        {
            if (!actual.TryGetValue(p.Id, out var item)) return false;
            // Repriced and reweighed stacks can differ from proportional estimates.
            if (original[p.Id].Count == p.Count ? p != item : p with { Key = item.Key } != item)
                return false;
        }
        return true;
    }

    // Predict owns this array. Select by count and original ordinal without
    // touching the snapshot or repeatedly reordering after each transfer.
    private static Piece[] Merge(Piece[] items)
    {
        Dictionary<string, List<int>>? groups = null;
        for (int i = 0; i < items.Length; i++)
        {
            var p = items[i];
            if (p.Fixed || p.MergeGroup == null || p.Count <= 0 || p.Count >= p.Limit) continue;
            groups ??= new(StringComparer.Ordinal);
            if (!groups.TryGetValue(p.MergeGroup, out var group)) groups.Add(p.MergeGroup, group = []);
            group.Add(i);
        }
        if (groups == null) return items;

        int ByCount(int a, int b)
        {
            int order = items[b].Count.CompareTo(items[a].Count);
            return order != 0 ? order : a.CompareTo(b);
        }

        foreach (var stacks in groups.Values)
        {
            if (stacks.Count < 2) continue;
            stacks.Sort(ByCount);
            int first = 0, last = stacks.Count - 1;
            while (first < last)
            {
                var target = items[stacks[first]];
                var from = items[stacks[last]];
                var transfer = Math.Min(target.Limit - target.Count, from.Count);
                items[stacks[first]] = Resize(target, target.Count + transfer);
                items[stacks[last]] = Resize(from, from.Count - transfer);
                if (target.Count + transfer == target.Limit) first++;
                if (from.Count == transfer) last--;
            }
        }
        return items.Where(p => p.Count > 0).ToArray();
    }

    private static Piece Resize(Piece p, int count)
    {
        var ratio = (double)count / p.Count;
        var k = p.Key;
        return p with { Count = count, Key = new(k.ContainerSize, k.ItemType, k.CellSize,
            (float)(k.Weight * ratio), k.Value * ratio) };
    }
}
