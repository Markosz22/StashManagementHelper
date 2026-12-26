using System;
using Il2CppSystem.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using EFT.Trading;
using System.Text.Json;
using StashManagementHelper.Configuration;
using StashManagementHelper.Helpers;
using Il2CppInterop.Runtime.Runtime;

namespace StashManagementHelper.SortingStrategy;

public static class SortingStrategy
{
    private static bool inSynch = false;
    private static DateTime lastConfigFileWriteTime = DateTime.MinValue;
    private static readonly string configPath;

    private static List<string> SortOrder { get; set; } = ["ContainerSize", "CellSize", "ItemType", "Weight", "Value"];

    private static List<int> ItemTypeOrder { get; set; } =
    [
        (int)ItemTypes.ItemType.Ammo,
        (int)ItemTypes.ItemType.Grenades,
        (int)ItemTypes.ItemType.Magazines,
        (int)ItemTypes.ItemType.Weapons,
        (int)ItemTypes.ItemType.Headgear,
        (int)ItemTypes.ItemType.HeadgearArmor,
        (int)ItemTypes.ItemType.Facecovers,
        (int)ItemTypes.ItemType.Rigs,
        (int)ItemTypes.ItemType.NightAndThermalVision,
        (int)ItemTypes.ItemType.Eyewear,
        (int)ItemTypes.ItemType.Melee,
        (int)ItemTypes.ItemType.Meds,
        (int)ItemTypes.ItemType.Food,
        (int)ItemTypes.ItemType.Drink,
        (int)ItemTypes.ItemType.Mods,
        (int)ItemTypes.ItemType.RepairKits,
        (int)ItemTypes.ItemType.SpecialEquipment,
        (int)ItemTypes.ItemType.Barter,
        (int)ItemTypes.ItemType.Keys,
        (int)ItemTypes.ItemType.Money,
        (int)ItemTypes.ItemType.Armor,
        (int)ItemTypes.ItemType.Info,
        (int)ItemTypes.ItemType.Backpacks,
        (int)ItemTypes.ItemType.Headsets,
        (int)ItemTypes.ItemType.Containers,
        (int)ItemTypes.ItemType.BallisticPlates,
        (int)ItemTypes.ItemType.Armband
    ];

    static SortingStrategy()
    {
        var dllPath = Assembly.GetExecutingAssembly().Location;
        configPath = Path.Combine(Path.GetDirectoryName(dllPath) ?? string.Empty, "customSortConfig.json");
    }

    private readonly struct SortKey
    {
        public readonly float ContainerSize;
        public readonly int ItemType;
        public readonly int CellSize;
        public readonly float Weight;
        public readonly double Value;

        public SortKey(float containerSize, int itemType, int cellSize, float weight, double value)
        {
            ContainerSize = containerSize;
            ItemType = itemType;
            CellSize = cellSize;
            Weight = weight;
            Value = value;
        }
    }

    public static List<Item> SortItems(this List<Item> items)
        => Settings.SortingStrategy.Value == SortEnum.Custom
            ? items.SortByCustomOrder()
            : [.. items];

    private static List<Item> SortByCustomOrder(this List<Item> items)
    {
        LoadSortOrder();

        var source = items;
        if (source.Count <= 1)
        {
            return [.. source];
        }

        var criteria = new List<Il2CppSystem.ValueTuple<string, bool>>();
         foreach (var type in SortOrder)
        {
            var option = Settings.GetSortOption(type);
            if (!option.HasFlag(SortOptions.Enabled))
            {
                continue;
            }

            criteria.Add(new Il2CppSystem.ValueTuple<string, bool>(type, option.HasFlag(SortOptions.Descending)));
        }

        if (criteria.Count == 0)
        {
            return [.. source];
        }

        var needValue = criteria.Exists(c => c.Item1 == "Value");
        List<Il2CppSystem.ValueTuple<Trader, SupplyData>> traders = null;
        if (needValue)
        {
            TraderExtensions.EnsureSupplyDataUpdated();
            traders = SnapshotTraders();
        }

        var keyed = new (Item Item, SortKey Key)[source.Count];
        for (var i = 0; i < source.Count; i++)
        {
            var item = source[i];
            keyed[i] = (item, CreateSortKey(item, traders));
        }

        System.Collections.Generic.IEnumerable<(Item Item, SortKey Key)> ordered = keyed;
        for (var i = 0; i < criteria.Count; i++)
        {
            var type = criteria[i].Item1;
            var descending = criteria[i].Item2;
            ordered = ApplyCriterion(ordered, type, descending, isPrimary: i == 0);
        }

        return [.. ordered.Select(x => x.Item)];
    }

    private static SortKey CreateSortKey(Item item, List<Il2CppSystem.ValueTuple<Trader, SupplyData>> traders)
    {
        var size = item.CalculateCellSize();
        return new SortKey(
            GetContainerSize(item),
            GetItemType(item),
            size.X * size.Y,
            item.TotalWeight,
            traders != null ? GetItemValue(item, traders) : 0d);
    }

    private static IOrderedEnumerable<T> Apply<T, TKey>(
        System.Collections.Generic.IEnumerable<T> source,
        Func<T, TKey> selector,
        bool descending,
        bool isPrimary)
        where TKey : IComparable<TKey>
    {
        if (isPrimary)
        {
            return descending ? source.OrderByDescending(selector) : source.OrderBy(selector);
        }

        var ordered = (IOrderedEnumerable<T>)source;
        return descending ? ordered.ThenByDescending(selector) : ordered.ThenBy(selector);
    }

    private static IOrderedEnumerable<(Item Item, SortKey Key)> ApplyCriterion(
        System.Collections.Generic.IEnumerable<(Item Item, SortKey Key)> source,
        string sortType,
        bool descending,
        bool isPrimary)
    {
        return sortType switch
        {
            "ContainerSize" => Apply(source, x => x.Key.ContainerSize, descending, isPrimary),
            "ItemType" => Apply(source, x => x.Key.ItemType, descending, isPrimary),
            "CellSize" => Apply(source, x => x.Key.CellSize, descending, isPrimary),
            "Weight" => Apply(source, x => x.Key.Weight, descending, isPrimary),
            "Value" => Apply(source, x => x.Key.Value, descending, isPrimary),
            _ => Apply(source, _ => 0, descending, isPrimary),
        };
    }

    private static int GetItemType(Item item)
    {
        foreach (var (type, matches) in ItemTypes.Matchers)
        {
            if (!matches(item))
            {
                continue;
            }

            var index = ItemTypeOrder.IndexOf((int)type);
            if (index < 0)
            {
                ItemManager.Logger.LogDebug($"Item type {type} is not in the sort order list: {item.GetType().Name}");
                return ItemTypeOrder.Count + 100;
            }

            return index;
        }

        ItemManager.Logger.LogDebug($"Unknown item type: {item.GetType().Name}");
        return ItemTypeOrder.Count + 100;
    }

    private static float GetContainerSize(Item item)
    {
        var attr = item.Attributes.FirstOrDefault(y => y.Id.Equals(EItemAttributeId.ContainerSize));
        if (attr?.Base == null)
        {
            return -1f;
        }

        return attr.Base.Invoke();
    }

    private static List<Il2CppSystem.ValueTuple<Trader, SupplyData>> SnapshotTraders()
    {
        var snapshot = new List<Il2CppSystem.ValueTuple<Trader, SupplyData>>();
        foreach (var trader in TraderExtensions.Traders)
        {
            snapshot.Add(new Il2CppSystem.ValueTuple<Trader, SupplyData>(trader, trader.GetSupplyData()));
        }

        return snapshot;
    }

    /// <summary>
    /// Highest sell-to-trader value in roubles.
    /// </summary>
    private static double GetItemValue(Item item, List<Il2CppSystem.ValueTuple<Trader, SupplyData>> traders)
    {
        var best = 0d;

        foreach (var traderData in traders)
        {
            var trader = traderData.Item1;
            var supply = traderData.Item2;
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

    private static void SyncItemTypeOrder()
    {
        if (inSynch)
        {
            return;
        }

        var mapItemTypes = ItemTypes.Matchers.Select(m => (int)m.Type).ToList();
        var missingTypes = mapItemTypes.Except(ItemTypeOrder).ToList();
        var extraTypes = ItemTypeOrder.Except(mapItemTypes).ToList();

        if (missingTypes.Any())
        {
            ItemManager.Logger.LogInfo($"Found {missingTypes.Count} item types in map but not in order: {string.Join(", ", missingTypes)}");

            foreach (var missingType in missingTypes)
            {
                var enumValue = missingType;

                bool inserted = false;
                for (int i = 0; i < ItemTypeOrder.Count - 1; i++)
                {
                    int currentEnumValue = ItemTypeOrder[i];
                    int nextEnumValue = ItemTypeOrder[i + 1];

                    if (enumValue > currentEnumValue && enumValue < nextEnumValue)
                    {
                        ItemTypeOrder.Insert(i + 1, missingType);
                        inserted = true;
                        ItemManager.Logger.LogInfo($"Inserted {(ItemTypes.ItemType)missingType} after {(ItemTypes.ItemType)ItemTypeOrder[i]}");
                        break;
                    }
                }

                if (!inserted)
                {
                    ItemTypeOrder.Add(missingType);
                    ItemManager.Logger.LogInfo($"Added {(ItemTypes.ItemType)missingType} to the end of order list");
                }
            }
        }

        if (extraTypes.Any())
        {
            ItemManager.Logger.LogInfo($"Found {extraTypes.Count} item types in order but not in map: {string.Join(", ", extraTypes)}");
        }

        inSynch = true;
    }

    private static void LoadSortOrder()
    {
        try
        {
            if (!File.Exists(configPath))
            {
                SyncItemTypeOrder();

                var defaultConfig = new
                {
                    sortOrder = SortOrder.ToArray(),
                    itemTypeOrder = ItemTypeOrder.Select(itemType => ((ItemTypes.ItemType)itemType).ToString()).ToArray()
                };
                var defaultJson = JsonSerializer.Serialize(defaultConfig, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(configPath, defaultJson);
                lastConfigFileWriteTime = File.GetLastWriteTimeUtc(configPath);
            }
            else
            {
                var currentWriteTime = File.GetLastWriteTimeUtc(configPath);
                if (currentWriteTime > lastConfigFileWriteTime)
                {
                    ItemManager.Logger.LogInfo($"Config file '{configPath}' has changed. Reloading.");
                    var json = File.ReadAllText(configPath);
                    var config = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(json);

                    if (config.TryGetValue("sortOrder", out var loadedSortOrder))
                    {
                        SortOrder = loadedSortOrder ?? SortOrder;
                    }
                    else
                    {
                        ItemManager.Logger.LogWarning("Config file missing 'sortOrder' key. Using default.");
                    }

                    if (config.TryGetValue("itemTypeOrder", out var loadedItemTypeOrderStrings))
                    {
                        var newItemTypeOrder = new List<int>();
                        if (loadedItemTypeOrderStrings != null)
                        {
                            foreach (var typeStr in loadedItemTypeOrderStrings)
                            {
                                if (Enum.TryParse<ItemTypes.ItemType>(typeStr, out var itemType))
                                {
                                    newItemTypeOrder.Add((int)itemType);
                                }
                                else
                                {
                                    ItemManager.Logger.LogWarning($"Skipping invalid item type in config: {typeStr}");
                                }
                            }
                            ItemTypeOrder = newItemTypeOrder;
                        }
                        else
                        {
                            ItemManager.Logger.LogWarning("Config file contains null 'itemTypeOrder'. Using previous or default.");
                        }
                    }
                    else
                    {
                        ItemManager.Logger.LogWarning("Config file missing 'itemTypeOrder' key. Using previous or default.");
                    }

                    inSynch = false;
                    SyncItemTypeOrder();

                    lastConfigFileWriteTime = currentWriteTime;
                }
                else
                {
                    SyncItemTypeOrder();
                }
            }
        }
        catch (Exception e)
        {
            ItemManager.Logger.LogError($"Error loading sort configuration: {e.Message}");
            inSynch = false;
            SyncItemTypeOrder();
        }
    }
}