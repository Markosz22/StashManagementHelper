using Il2CppSystem.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using StashManagementHelper.Configuration;
using StashManagementHelper.Helpers;
using StashManagementHelper.SortingStrategy;

namespace StashManagementHelper.Patches;

public class ItemListSortPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(ItemSorter), nameof(ItemSorter.Sort), [typeof(IEnumerable<Item>)]);
    }

    [PatchPostfix]
    private static void PatchPostfix(ref List<Item> __result)
    {
        var shouldSort = Settings.Sorting;
#if SMH_DIAGNOSTICS
        SortTrace.Event($"ItemListSort.postfix sorting={shouldSort}");
#endif

        // Check if we should apply sorting for traders
        if (!shouldSort && Settings.SortTraders.Value)
        {
            var firstItem = __result.FirstOrDefault();
            shouldSort = firstItem != null && ItemManager.IsItemInTrader(firstItem);
        }

        if (shouldSort)
        {
            __result = __result.SortItems();
        }
    }
}
