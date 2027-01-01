using System;
using System.Reflection;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using StashManagementHelper.Configuration;
using StashManagementHelper.Helpers;

namespace StashManagementHelper.Patches;

// The typed EFT operation belongs to the caller. Even a non-simulated call
// can be vetoed or discarded. Only scope ranking and placement here.
public class SortPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(ItemManipulator), nameof(ItemManipulator.Sort));

    [PatchPrefix]
    internal static void SortItem(CompoundItem sortedItem, bool simulate, ref bool __runOriginal, out bool __state)
    {
        __state = Settings.Sorting;
#if SMH_DIAGNOSTICS
        SortTrace.Begin(simulate, __runOriginal, __state);
#endif
        Settings.Sorting = false;
        if (__runOriginal)
            Settings.Sorting = Settings.SortOtherContainers.Value || ItemManager.IsItemInStash(sortedItem);
    }

    [PatchFinalizer]
    internal static void Restore(Exception __exception, bool __state)
    {
        Settings.Sorting = __state;
#if SMH_DIAGNOSTICS
        SortTrace.End(__exception, __state);
#endif
    }
}
