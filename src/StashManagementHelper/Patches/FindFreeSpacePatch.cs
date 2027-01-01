#nullable enable
using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using StashManagementHelper.Preview;
using System.Reflection;
using EFT.InventoryLogic;
using SPTushonka.Reflection.Patching;
using StashManagementHelper.Configuration;
using StashManagementHelper.Helpers;

namespace StashManagementHelper.Patches;

public class FindFreeSpacePatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() => PatchTarget.Require(typeof(Grid), nameof(Grid.FindFreeSpace), typeof(LocationInGrid), typeof(Item));

    /// <summary>
    /// Prefix for <see cref="Grid.FindFreeSpace"/>. HarmonyX runs every prefix, so honour
    /// <paramref name="__runOriginal"/> if another mod already skipped the original.
    /// </summary>
    [PatchPrefix]
    private static bool PatchPrefix(Grid __instance, ref LocationInGrid? __result, Item item, ref bool __runOriginal)
    {
        if (!__runOriginal)
        {
            return false;
        }

        if (!SortScope.Active || !ItemManager.IsStashGrid(__instance) || !SortScope.Owns(__instance))
        {
            return true;
        }

#if SMH_DIAGNOSTICS
        using var phase = new SortTrace.Phase("FindFreeSpace");
#endif
        if (!__instance.CanAccept(item))
        {
            __result = null;
            __runOriginal = false;
            return false;
        }

        var grid = __instance;
        var size = item.CalculateCellSize();
        Cell? original = null;
        if (grid.Contains(item))
        {
            var location = grid.ItemCollection[item];
            original = new(location.x, location.y, location.r == ItemRotation.Vertical);
        }

        int width = grid.GridWidth, height = grid.GridHeight;
        var horizontal = grid.Horizontal;
        int count = horizontal.Count;
        var data = horizontal._items.Cast<Il2CppStructArray<int>>();
        var search = new Placement(data.AsSpan()[..count], width, height,
            Settings.SkipRows.Value, Settings.FlipSortDirection.Value, Settings.RotateItems.Value,
            grid.CanStretchHorizontally, grid.CanStretchVertically);
        var fit = search.Find(size.X, size.Y, original);
        GC.KeepAlive(data);
        __result = fit is { } cell
            ? new LocationInGrid(cell.X, cell.Y, cell.Vertical ? ItemRotation.Vertical : ItemRotation.Horizontal)
            : null;
#if SMH_DIAGNOSTICS
        if (original != null || fit == null)
            SortTrace.Event($"placement contained={original.HasValue} fit={fit.HasValue} grid={width}x{height}");
#endif
        __runOriginal = false;
        return false;
    }
}
