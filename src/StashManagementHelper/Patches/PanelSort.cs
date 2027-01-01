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
    [ThreadStatic] private static (nint Panel, nint Item, SortMode Mode) request;

    internal static void Quick(GridSortPanel panel, SortMode mode)
    {
        if (!Ready(panel) || Settings.SortingStrategy.Value != SortingStrategy.SortEnum.Custom) return;
        var previous = request;
        request = (panel.Pointer, panel._item.Pointer, mode);
        try { panel.Sort(); }
        finally { request = previous; }
    }

    internal static bool Ready(GridSortPanel panel) => panel != null && panel.isActiveAndEnabled &&
        !panel._inProgress && !SortCommand.Busy && panel._controller != null && Eligible(panel);

    private static bool Eligible(GridSortPanel panel) => panel != null && panel._item != null &&
        !ItemManager.IsItemInTrader(panel._item) &&
        (Settings.SortOtherContainers.Value || ItemManager.IsItemInStash(panel._item));

    private static readonly MethodInfo Target = PatchTarget.Require(typeof(GridSortPanel), nameof(GridSortPanel.Sort), typeof(void));
    private static readonly MethodInfo Sort = SortPatch.Target;
    private static MethodInfo? stackFirst;

    protected override MethodBase GetTargetMethod() => Target;

    internal static void Install(Action<ModulePatch> enable)
    {
        if (Target?.ReturnType != typeof(void)) throw new MissingMethodException("GridSortPanel.Sort()");
        stackFirst = null;
        enable(new PanelSort());
        foreach (var prefix in Harmony.GetPatchInfo(Target).Prefixes)
        {
            var method = prefix.PatchMethod;
            if (method.DeclaringType?.FullName != "UIFixes.SortPatches+StackFirstPatch" ||
                method.Name != "Prefix" || method.ReturnType != typeof(bool) ||
                method.GetParameters() is not [{ ParameterType: var type }] || type != typeof(GridSortPanel))
                continue;
            enable(new StackFirstGuard(method));
            stackFirst = method;
            ItemManager.Logger.LogInfo("Coordinating panel sorts with UIFixes StackFirst.");
        }
    }

    private static bool Handles(GridSortPanel panel) => SortCommand.Busy ||
        request.Panel == panel.Pointer || Eligible(panel);

    // HarmonyX can execute later prefixes after a veto. Only take ownership
    // when every other prefix is known and guarded, regardless of priority.
    [PatchPrefix]
    private static bool Begin(GridSortPanel __instance, ref bool __runOriginal)
    {
        if (!__runOriginal || !Handles(__instance)) return __runOriginal;
        var quick = request.Panel == __instance.Pointer;
        var mode = quick ? request.Mode : SortMode.Normal;
        if (!Ready(__instance) || (quick && request.Item != __instance._item.Pointer)) return false;
        foreach (var prefix in Harmony.GetPatchInfo(Target).Prefixes)
            if (prefix.PatchMethod.DeclaringType != typeof(PanelSort) && prefix.PatchMethod != stackFirst)
            {
                ItemManager.Logger.LogDebug("Unknown panel prefix. Skipping inventory preparation.");
                return !quick;
            }
        foreach (var prefix in Harmony.GetPatchInfo(Sort).Prefixes)
            if (prefix.PatchMethod.DeclaringType != typeof(SortPatch))
            {
                ItemManager.Logger.LogDebug("Unknown sort prefix. Skipping inventory preparation.");
                return !quick;
            }
        SortCommand.Start(__instance, mode);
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
