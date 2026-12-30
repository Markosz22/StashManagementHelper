using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using EFT.Trading;
using ItemList = Il2CppSystem.Collections.Generic.List<EFT.InventoryLogic.Item>;
using StashManagementHelper.Configuration;
using StashManagementHelper.Helpers;

namespace StashManagementHelper.SortingStrategy;

public static class SortingStrategy
{
    private static readonly SortConfiguration Config = new(
        Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty, "customSortConfig.json"));

    public static ItemList SortItems(this ItemList items)
        => Settings.SortingStrategy.Value == SortEnum.Custom
            ? items.SortByCustomOrder()
            : items;

    private static ItemList SortByCustomOrder(this ItemList source)
    {
        Config.Load(ItemManager.Logger.LogInfo, ItemManager.Logger.LogWarning);

        if (source.Count <= 1)
        {
            return source;
        }

        var criteria = new List<(string Type, bool Descending)>();
        foreach (var type in Config.Criteria)
        {
            var option = Settings.GetSortOption(type);
            if (!option.HasFlag(SortOptions.Enabled))
            {
                continue;
            }

            criteria.Add((type, option.HasFlag(SortOptions.Descending)));
        }

        if (criteria.Count == 0)
        {
            return source;
        }

        var needValue = criteria.Exists(c => c.Type == "Value");
        List<(Trader Trader, SupplyData Supply)> traders = null;
        if (needValue)
        {
            TraderExtensions.RefreshSupplyData();
            traders = SnapshotTraders();
        }

        var keyed = new (Item Item, SortKey Key)[source.Count];
        for (var i = 0; i < source.Count; i++)
        {
            var item = source[i];
            keyed[i] = (item, CreateSortKey(item, traders));
        }

        return [.. SortKey.Order(keyed, criteria)];
    }

    private static SortKey CreateSortKey(Item item, List<(Trader Trader, SupplyData Supply)> traders)
    {
        var size = item.CalculateCellSize();
        return new SortKey(
            GetContainerSize(item),
            GetItemType(item),
            size.X * size.Y,
            item.TotalWeight,
            traders != null ? GetItemValue(item, traders) : 0d);
    }

    private static int GetItemType(Item item)
    {
        foreach (var (type, matches) in ItemTypes.Matchers)
        {
            if (!matches(item))
            {
                continue;
            }

            var index = Config.Types.IndexOf(type);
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

    private static float GetContainerSize(Item item)
    {
        var attr = item.Attributes.FirstOrDefault(y => y.Id.Equals(EItemAttributeId.ContainerSize));
        return SortKey.Capacity(attr?.Base?.Invoke(), item is SingleUseContainer, Settings.CountSingleUseCapacity.Value);
    }

    private static List<(Trader Trader, SupplyData Supply)> SnapshotTraders()
    {
        var snapshot = new List<(Trader Trader, SupplyData Supply)>();
        foreach (var trader in TraderExtensions.Traders)
        {
            snapshot.Add((trader, trader.GetSupplyData()));
        }

        return snapshot;
    }

    /// <summary>
    /// Highest sell-to-trader value in roubles.
    /// </summary>
    private static double GetItemValue(Item item, List<(Trader Trader, SupplyData Supply)> traders)
    {
        var best = 0d;

        foreach (var (trader, supply) in traders)
        {
            var price = trader.GetUserItemPrice(item);
            if (!price.HasValue)
                continue;

            var pd = price.Value;
            var currencyId = pd.CurrencyId.HasValue ? (string)pd.CurrencyId.Value : null;
            var course = currencyId != null && supply?.CurrencyCourses.TryGetValue(currencyId, out var c) == true ? c : 1.0;

            var val = pd.Amount * course;
            if (val > best)
                best = val;
        }
        return best;
    }
}
