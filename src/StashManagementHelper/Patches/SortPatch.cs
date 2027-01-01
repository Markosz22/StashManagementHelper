#nullable enable
using System;
using Diz.LanguageExtensions;
using System.Reflection;
using EFT.InventoryLogic;
using SPTushonka.Reflection.Patching;
using StashManagementHelper.Helpers;

namespace StashManagementHelper.Patches;

public class SortPatch : ModulePatch
{
    internal static MethodInfo Target => PatchTarget.Require(
        typeof(ItemManipulator), nameof(ItemManipulator.Sort), typeof(OperationResult<ApplySortItemsPositionResult>),
        typeof(CompoundItem), typeof(InventoryController), typeof(bool));

    protected override MethodBase GetTargetMethod() => Target;

    [PatchPrefix]
    internal static void SortItem(CompoundItem sortedItem, InventoryController controller, bool simulate,
        ref bool __runOriginal, out SortScope __state)
    {
#if SMH_DIAGNOSTICS
        SortTrace.Begin(simulate, __runOriginal, SortScope.Active);
#endif
        __state = new SortScope(sortedItem, controller, simulate, __runOriginal);
    }

    [PatchFinalizer]
    internal static void Restore(Exception? __exception, SortScope? __state)
    {
        __state?.Dispose();
#if SMH_DIAGNOSTICS
        SortTrace.End(__exception, SortScope.Active);
#endif
    }
}
