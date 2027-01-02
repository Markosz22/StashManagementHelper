#nullable enable
using System;
using Diz.LanguageExtensions;
using EFT.InventoryLogic;
using StashManagementHelper.Configuration;

namespace StashManagementHelper.Helpers;

internal enum SortMode { Normal, Weight, Value }

// The UI command can outlive a frame. Only its synchronous call to EFT may
// lend the requested mode to a single matching, non-simulated invocation.
internal sealed class SortScope : IDisposable
{
    [ThreadStatic] private static SortScope? current;
    [ThreadStatic] private static (nint Item, nint Controller, SortMode Mode, SortRequest? Request) next;

    private readonly SortScope? parent;
    private readonly CompoundItem? target;
    internal static bool Active => current?.target != null;
    internal static bool Inside => current != null;
    internal static SortMode Mode => current?.mode ?? SortMode.Normal;
    internal static SortRequest? Request => current?.order;
    private readonly SortRequest? order;
    private readonly SortMode mode;
    private nint lastGrid;

    internal static OperationResult Place(CompoundItem item, InventoryController controller, SortMode mode, SortRequest? order = null)
    {
        var saved = next;
        next = (item.Pointer, controller.Pointer, mode, order);
        try { return ItemManipulator.Sort(item, controller, false); }
        finally { next = saved; }
    }

    internal SortScope(CompoundItem item, InventoryController controller, bool simulate, bool run)
    {
        parent = current;
        var request = next;
        next = default;
        if (run && item != null && !ItemManager.IsItemInTrader(item) &&
            (Settings.SortOtherContainers.Value || ItemManager.IsItemInStash(item)))
        {
            target = item;
            if (!simulate && request.Item == item.Pointer && request.Controller == controller?.Pointer)
            {
                mode = request.Mode;
                order = request.Request;
            }
        }
        current = this;
    }

    internal static bool Owns(Grid grid)
    {
        if (current?.target is not { } item) return false;
        var pointer = grid.Pointer;
        if (current.lastGrid == pointer) return true;
        foreach (var candidate in item.Grids)
        {
            if (candidate?.Pointer != pointer) continue;
            current.lastGrid = pointer;
            return true;
        }
        return false;
    }

    public void Dispose()
    {
        if (ReferenceEquals(current, this)) current = parent;
    }
}
