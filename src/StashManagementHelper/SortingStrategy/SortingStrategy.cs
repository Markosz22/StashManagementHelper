#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EFT.InventoryLogic;
using ItemList = Il2CppSystem.Collections.Generic.List<EFT.InventoryLogic.Item>;
using StashManagementHelper.Configuration;
using StashManagementHelper.Helpers;

namespace StashManagementHelper.SortingStrategy;

public static class SortingStrategy
{
    private static readonly SortConfiguration Config = new(
        Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty, "customSortConfig.json"));

    internal static string RulesPath => Config.FilePath;

    internal static SortConfiguration LoadOrder()
    {
        Config.Load(ItemManager.Logger.LogInfo, ItemManager.Logger.LogWarning);
        return Config.Snapshot();
    }

    public static ItemList SortItems(this ItemList items)
        => SortScope.Request != null || Settings.SortingStrategy.Value == SortEnum.Custom
            ? items.SortByCustomOrder()
            : items;

    private static ItemList SortByCustomOrder(this ItemList source)
    {
        if (SortScope.Request == null && File.Exists(Editor.RuleFiles.Journal(RulesPath))) return source;
        var request = SortScope.Request ?? new SortRequest(SortScope.Mode);
        var criteria = request.Criteria;
        if (source.Count <= 1 || criteria.Count == 0) return source;
        var keyed = new (Item Item, SortKey Key)[source.Count];
#if SMH_DIAGNOSTICS
        using (new SortTrace.Phase("native-keys"))
#endif
        for (var i = 0; i < source.Count; i++)
        {
            var item = source[i];
            keyed[i] = (item, request.Key(item));
        }

#if SMH_DIAGNOSTICS
        if (SortScope.Mode == SortMode.Value)
            SortTrace.Event($"Value priced={keyed.Count(pair => pair.Key.Value > 0)} of {keyed.Length} max={keyed.Max(pair => pair.Key.Value)}");
        using var phase = new SortTrace.Phase("rank-and-export");
#endif
        if (criteria.Count == 0) return source;
        return [.. SortKey.Order(keyed, criteria)];
    }

    internal static SortConfiguration ReadSnapshot() => Config.ReadSnapshot(ItemManager.Logger.LogWarning);

    internal static List<(string Type, bool Descending)> ActiveCriteria(SortConfiguration config, SortMode mode)
    {
        if (mode == SortMode.Weight) return [("Weight", true)];
        if (mode == SortMode.Value) return [("Value", true)];
        var criteria = new List<(string Type, bool Descending)>();
        foreach (var type in config.Criteria)
        {
            var option = Settings.GetSortOption(type);
            if (!option.HasFlag(SortOptions.Enabled))
            {
                continue;
            }

            criteria.Add((type, option.HasFlag(SortOptions.Descending)));
        }

        return criteria;
    }

    internal static SortKey CreateSortKey(Item item, SortConfiguration config, bool countCrates, double value)
    {
        var size = item.CalculateCellSize();
        return new SortKey(
            GetContainerSize(item, countCrates),
            GetItemType(item, config),
            size.X * size.Y,
            item.TotalWeight,
            value);
    }

    private static int GetItemType(Item item, SortConfiguration config)
    {
        foreach (var (type, matches) in ItemTypes.Matchers)
        {
            if (!matches(item))
            {
                continue;
            }

            var index = config.Types.IndexOf(type);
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
        if (item is not CompoundItem compound || compound.Grids is not { Length: > 0 } grids)
            return -1f;

        var slots = SortKey.GridCapacity(grids.Select(g => g == null ? default : (g.GridWidth, g.GridHeight)));
        return SortKey.Capacity(slots, item is SingleUseContainer, countCrates);
    }
}
