#nullable enable
using System;
using System.Linq;
using BepInEx.Logging;
using Diz.LanguageExtensions;
using EFT.InventoryLogic;
using StashManagementHelper.Configuration;

namespace StashManagementHelper.Helpers;

public static class ItemManager
{
    public const string StashGridId = "hideout";
    private const string StashTemplateId = "566abbc34bdc2d92178b4576";

    // Set at plugin entry before any patch can execute.
    public static ManualLogSource Logger { get; set; } = null!;

    internal static bool TryGetFoldCandidate(Item item, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out FoldableComponent? foldable)
    {
        if (!ItemManipulator.CanFold(item, out foldable) || foldable == null || foldable.Folded)
            return false;
        return !(FoldablesCompatibility.IsFoldablesInstalled
            && Settings.FoldItemsWithContents != null
            && !Settings.FoldItemsWithContents.Value
            && item is CompoundItem compound
            && compound.Grids?.Any(g => g.Items.Any()) == true);
    }

    public static bool IsFreeToManipulate(Item item)
    {
        if (item == null || item.PinLockState != EItemPinLockState.Free)
        {
            return false;
        }

        return !ItemManipulator.HasLockedContent(item, out _);
    }

    public static bool IsStashGrid(Grid grid)
        => grid != null && string.Equals(grid.ID, StashGridId, StringComparison.Ordinal);

    /// <summary>
    /// True for the stash itself and anything nested inside it (backpacks, rigs, etc.).
    /// </summary>
    public static bool IsItemInStash(Item item)
    {
        if (item is null)
            return false;

        if (IsStashIdentity(item))
            return true;

        foreach (var parent in item.GetAllParentItems())
        {
            if (IsStashIdentity(parent))
                return true;
        }

        return false;
    }

    public static bool IsItemInTrader(Item item) => item?.Owner?.OwnerType == EOwnerType.Trader;

    private static bool IsStashIdentity(Item item)
        => item is Stash
           || string.Equals(item.StringTemplateId, StashTemplateId, StringComparison.Ordinal)
           || string.Equals((item.Owner as ItemController)?.ID, StashGridId, StringComparison.Ordinal);
}
