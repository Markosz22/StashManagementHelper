#nullable enable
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

    internal static string RulesPath => Config.FilePath;

    public static ItemList SortItems(this ItemList items)
        => Settings.SortingStrategy.Value == SortEnum.Custom
            ? items.SortByCustomOrder()
            : items;

    private static ItemList SortByCustomOrder(this ItemList source)
    {
        if (File.Exists(Editor.RuleFiles.Journal(RulesPath))) return source;
        Config.Load(ItemManager.Logger.LogInfo, ItemManager.Logger.LogWarning);

        if (source.Count <= 1)
        {
            return source;
        }

        var criteria = ActiveCriteria(Config);
        if (criteria.Count == 0) return source;

        if (criteria.Exists(c => c.Type == "Value"))
            TraderExtensions.RefreshSupplyData();
        var keyFor = KeyReader(Config, criteria);
        var keyed = new (Item Item, SortKey Key)[source.Count];
#if SMH_DIAGNOSTICS
        using (new SortTrace.Phase("native-keys"))
#endif
        for (var i = 0; i < source.Count; i++)
        {
            var item = source[i];
            keyed[i] = (item, keyFor(item));
        }

#if SMH_DIAGNOSTICS
        if (SortScope.Mode == SortMode.Value)
            SortTrace.Event($"Value priced={keyed.Count(pair => pair.Key.Value > 0)} of {keyed.Length} max={keyed.Max(pair => pair.Key.Value)}");
        using var phase = new SortTrace.Phase("rank-and-export");
#endif
        return [.. SortKey.Order(keyed, criteria)];
    }

    internal static SortConfiguration ReadSnapshot() => Config.ReadSnapshot(ItemManager.Logger.LogWarning);

    internal static List<(string Type, bool Descending)> ActiveCriteria(SortConfiguration config)
    {
        if (SortScope.Mode == SortMode.Weight) return [("Weight", true)];
        if (SortScope.Mode == SortMode.Value) return [("Value", true)];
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

    internal static System.Func<Item, SortKey> KeyReader(SortConfiguration config, List<(string Type, bool Descending)> criteria,
        bool? countCrates = null)
    {
        var traders = criteria.Exists(c => c.Type == "Value") ? SnapshotTraders() : null;
        return item => CreateSortKey(item, config, traders, countCrates ?? Settings.CountSingleUseCapacity.Value);
    }

    private static SortKey CreateSortKey(Item item, SortConfiguration config, List<(Trader Trader, SupplyData? Supply)>? traders, bool countCrates)
    {
        var size = item.CalculateCellSize();
        return new SortKey(
            GetContainerSize(item, countCrates),
            GetItemType(item, config),
            size.X * size.Y,
            item.TotalWeight,
            traders != null ? GetItemValue(item, traders) : 0d);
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

    internal static Func<Item, double>? PriceReader()
    {
        var traders = SnapshotTraders();
        return traders.Count == 0 ? null : item => GetItemValue(item, traders);
    }

    private static List<(Trader Trader, SupplyData? Supply)> SnapshotTraders()
    {
        var snapshot = new List<(Trader Trader, SupplyData? Supply)>();
        foreach (var trader in TraderExtensions.Traders)
        {
            snapshot.Add((trader, trader.GetSupplyData()));
        }

        return snapshot;
    }

    /// <summary>
    /// Highest sell-to-trader value in roubles.
    /// </summary>
    private static double GetItemValue(Item item, List<(Trader Trader, SupplyData? Supply)> traders)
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
