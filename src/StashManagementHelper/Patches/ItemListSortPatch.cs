#nullable enable
using Il2CppSystem.Collections.Generic;
using System.Reflection;
using EFT.InventoryLogic;
using SPTushonka.Reflection.Patching;
using StashManagementHelper.Configuration;
using StashManagementHelper.Helpers;
using StashManagementHelper.SortingStrategy;

namespace StashManagementHelper.Patches;

public class ItemListSortPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return PatchTarget.Require(typeof(ItemSorter), nameof(ItemSorter.Sort), typeof(List<Item>), typeof(IEnumerable<Item>));
    }

    [PatchPostfix]
    private static void PatchPostfix(ref List<Item> __result, ref bool __runOriginal)
    {
        if (!__runOriginal || __result == null || __result.Count < 2) return;
        try
        {
            var first = __result[0];
            if (first == null) return;
            var trader = ItemManager.IsItemInTrader(first);
            if (SortScope.Inside ? !SortScope.Active || trader : !trader || !Settings.SortTraders.Value)
                return;
#if SMH_DIAGNOSTICS
            SortTrace.Event($"ItemListSort.postfix mode={SortScope.Mode} trader={trader}");
#endif
            // Key extraction and export use a separate list. Commit only after both succeed.
            __result = __result.SortItems();
        }
        catch (System.Exception e)
        {
            ItemManager.Logger.LogWarning($"Keeping EFT item order after ranking failed. {e}");
        }
    }
}
