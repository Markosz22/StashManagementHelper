#nullable enable
using System;
using System.Reflection;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using StashManagementHelper.Configuration;
using StashManagementHelper.Helpers;

namespace StashManagementHelper.Patches;

internal sealed class PanelSort : ModulePatch
{
    [ThreadStatic] internal static string? Request;
    private static readonly MethodInfo Target = AccessTools.Method(typeof(GridSortPanel), nameof(GridSortPanel.Sort), Type.EmptyTypes);
    private static readonly MethodInfo Sort = AccessTools.Method(typeof(ItemManipulator), nameof(ItemManipulator.Sort));
    private static MethodInfo? stackFirst;

    protected override MethodBase GetTargetMethod() => Target;

    internal static void Install()
    {
        if (Target?.ReturnType != typeof(void)) throw new MissingMethodException("GridSortPanel.Sort()");
        new PanelSort().Enable();
        foreach (var prefix in Harmony.GetPatchInfo(Target).Prefixes)
        {
            var method = prefix.PatchMethod;
            if (method.DeclaringType?.FullName != "UIFixes.SortPatches+StackFirstPatch" ||
                method.Name != "Prefix" || method.ReturnType != typeof(bool) ||
                method.GetParameters() is not [{ ParameterType: var type }] || type != typeof(GridSortPanel))
                continue;
            new StackFirstGuard(method).Enable();
            stackFirst = method;
            ItemManager.Logger.LogInfo("Coordinating panel sorts with UIFixes StackFirst.");
        }
    }

    private static bool Handles(GridSortPanel panel) => SortCommand.Busy || Request != null ||
        (panel != null && panel._item != null &&
         (Settings.SortOtherContainers.Value || ItemManager.IsItemInStash(panel._item)));

    // HarmonyX can execute later prefixes after a veto. Only take ownership
    // when every other prefix is known and guarded, regardless of priority.
    [PatchPrefix]
    private static bool Begin(GridSortPanel __instance, ref bool __runOriginal)
    {
        if (!__runOriginal || !Handles(__instance)) return __runOriginal;
        if (SortCommand.Busy) return false;
        foreach (var prefix in Harmony.GetPatchInfo(Target).Prefixes)
            if (prefix.PatchMethod.DeclaringType != typeof(PanelSort) && prefix.PatchMethod != stackFirst)
            {
                ItemManager.Logger.LogDebug("Unknown panel prefix. Skipping inventory preparation.");
                return Request == null;
            }
        foreach (var prefix in Harmony.GetPatchInfo(Sort).Prefixes)
            if (prefix.PatchMethod.DeclaringType != typeof(SortPatch))
            {
                ItemManager.Logger.LogDebug("Unknown sort prefix. Skipping inventory preparation.");
                return Request == null;
            }
        SortCommand.Start(__instance, Request);
        return false;
    }

    // UIFixes 7.0.2 otherwise submits its own merges before the panel body,
    // including pinned stacks. Leave its setting and unrelated sorts alone.
    private sealed class StackFirstGuard(MethodInfo target) : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => target;

        [PatchPrefix]
        private static bool Guard(GridSortPanel __0, ref bool __result)
        {
            if (!Handles(__0)) return true;
            __result = true;
            return false;
        }
    }
}
