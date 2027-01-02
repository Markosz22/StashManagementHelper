#nullable enable
using EFT.InventoryLogic;
using StashManagementHelper.Helpers;

namespace StashManagementHelper.SortingStrategy;

internal static class MetricReader
{
    internal static SortKey Read(Item item, Metrics active, int[]? ranks, bool countCrates,
        double value, int? footprint = null)
    {
        if (footprint == null && active.HasFlag(Metrics.CellSize))
        {
            var size = item.CalculateCellSize();
            footprint = size.X * size.Y;
        }
        return new SortKey(
            active.HasFlag(Metrics.ContainerSize) ? GetContainerSize(item, countCrates) : -1,
            ranks == null ? -1 : GetItemType(item, ranks),
            footprint ?? 0,
            active.HasFlag(Metrics.Weight) ? item.TotalWeight : 0,
            value);
    }

    private static int GetItemType(Item item, int[] ranks)
    {
        foreach (var (type, matches) in ItemTypes.Matchers)
        {
            if (!matches(item))
            {
                continue;
            }

            var index = ranks[(int)type];
            if (index < 0)
            {
                ItemManager.Logger.LogDebug($"Item type {type} is not in the sort order list: {item.GetType().Name}");
                return -1;
            }

            return index;
        }

        ItemManager.Logger.LogDebug($"Unknown item type: {item.GetType().Name}");
        return -1;
    }

    private static float GetContainerSize(Item item, bool countCrates)
    {
        // Attribute IDs are IL2CPP enum wrappers. Comparing them to a boxed
        // managed enum silently misses ContainerSize. Read the actual grids.
        if (item is not CompoundItem compound || compound.Grids is not { } grids)
            return -1f;

        int slots = 0, count = grids.Length;
        for (int i = 0; i < count; i++)
        {
            var grid = grids[i];
            if (grid == null) continue;
            int width = grid.GridWidth, height = grid.GridHeight;
            if (width > 0 && height > 0) slots += width * height;
        }
        return SortKey.Capacity(slots > 0 ? slots : -1, item is SingleUseContainer, countCrates);
    }
}
