using System;
using System.Linq;
using EFT.InventoryLogic;
using StashManagementHelper.Configuration;
using StashManagementHelper.Helpers;
using StashManagementHelper.SortingStrategy;
using ItemList = Il2CppSystem.Collections.Generic.List<EFT.InventoryLogic.Item>;

namespace StashManagementHelper.Preview;

// Read the live grid once per snapshot. Only detached values enter the simulation.
internal static class StashCapture
{
    internal static Layout Options(Grid grid) => new(grid.GridWidth, grid.GridHeight, Settings.SkipRows.Value,
        Settings.FlipSortDirection.Value, Settings.RotateItems.Value);

    internal static bool StackBeforeSort()
    {
        if (!BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins.TryGetValue("com.tyfon.uifixes", out var plugin))
            return false;
        var instance = plugin.Instance as BepInEx.Unity.IL2CPP.BasePlugin;
        return instance?.Config.Any(pair => pair.Key.Key == "Combine Stacks Before Sorting" &&
            pair.Value.BoxedValue is true) == true;
    }

    private static (int Width, int Height)? FoldedSize(Item item, IntVec2 size)
    {
        if (!Settings.FoldItems.Value || !ItemManager.TryGetFoldCandidate(item, out var f)) return null;
        if (item is CompoundItem compound)
        {
            // Calculate attachment extents with a fold override, without ever
            // toggling the live component. These are unrotated dimensions.
            try
            {
                var open = compound.CalculateExtraSize(f, false, null, null).Apply(item.Width, item.Height);
                var closed = compound.CalculateExtraSize(f, true, null, null).Apply(item.Width, item.Height);
                if (open.X == size.X && open.Y == size.Y && closed.X > 0 && closed.Y > 0 &&
                    (closed.X != open.X || closed.Y != open.Y))
                    return (closed.X, closed.Y);
            }
            catch (Exception e) { ItemManager.Logger.LogWarning($"[Preview] Attachment sizing failed: {e.Message}"); }
            if (item.CurrentAddress == null) return (size.X, size.Y);
            try
            {
                // The location-aware result may be rotated. Calibrate against the
                // unfolded footprint before passing unrotated dimensions to placement.
                var open = compound.GetSizeAfterFolding(item.CurrentAddress, f, false);
                var closed = compound.GetSizeAfterFolding(item.CurrentAddress, f, true);
                if (closed.X > 0 && closed.Y > 0)
                {
                    if (open.X == size.X && open.Y == size.Y) return (closed.X, closed.Y);
                    if (open.Y == size.X && open.X == size.Y) return (closed.Y, closed.X);
                }
            }
            catch (Exception e) { ItemManager.Logger.LogWarning($"[Preview] Fold sizing failed: {e.Message}"); }
        }
        return (Math.Max(1, size.X - Math.Max(0, f.SizeReduceRight)), size.Y);
    }

    internal static Piece[] Capture(Grid grid, SortConfiguration config)
    {
        var ranks = config.Ranks();
        return grid.Items.Select(item =>
        {
            var location = grid.ItemCollection[item];
            var size = item.CalculateCellSize();
            var movable = ItemManager.IsFreeToManipulate(item);
            var key = MetricReader.Read(item, Metrics.ContainerSize | Metrics.ItemType | Metrics.CellSize | Metrics.Weight,
                ranks, true, 0, size.X * size.Y);
            var name = key.ItemType < 0 ? "Unknown" : config.Types[key.ItemType].ToString();
            var fold = movable ? FoldedSize(item, size) : null;
            var merge = movable && item.StackMaxSize > 1 && item.Owner != null
                && Patches.StackOriginPatch.Read(item) is bool raid
                ? $"{item.StringTemplateId}:{raid}:{item.SpawnedInSession}:{item.MarkedAsSpawnedInSession}" : null;
            return new Piece(item.Id, $"{name} · {item.Template._name}", key, size.X, size.Y,
                new Cell(location.x, location.y, location.r == ItemRotation.Vertical), !movable,
                item.StackObjectsCount, item.StackMaxSize, merge, fold);
        }).ToArray();
    }

    internal static string[] ReadNativeOrder(Grid grid, Piece[] before)
    {
        // Only sort a separate list. Never invoke ItemManipulator.Sort or change live flags.
        if (Helpers.SortScope.Inside || Helpers.SortCommand.Busy) throw new InvalidOperationException("Wait for the current sort to finish.");
        var ids = before.Where(p => !p.Fixed).Select(p => p.Id).ToHashSet();
        if (ids.Count < 2) return ids.ToArray();
        var input = new ItemList(ids.Count);
        foreach (var item in grid.Items)
            if (ids.Contains(item.Id)) input.Add(item);
        var result = ItemSorter.Sort(input);
        return result.Select(item => item.Id).ToArray();
    }
}
