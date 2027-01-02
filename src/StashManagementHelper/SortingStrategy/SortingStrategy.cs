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
        int count = source.Count;
        if (count <= 1 || request.Criteria.Count == 0) return source;
#if SMH_DIAGNOSTICS
        SortTrace.Event($"ranking count={count} metrics={request.Plan.Active}");
#endif
        var keyed = new (Item Item, SortKey Key)[count];
#if SMH_DIAGNOSTICS
        using (new SortTrace.Phase("native-keys"))
#endif
        for (var i = 0; i < count; i++)
        {
            var item = source[i];
            keyed[i] = (item, request.Key(item));
        }

#if SMH_DIAGNOSTICS
        if (SortScope.Mode == SortMode.Value)
            SortTrace.Event($"Value priced={keyed.Count(pair => pair.Key.Value > 0)} of {keyed.Length} max={keyed.Max(pair => pair.Key.Value)}");
        using var phase = new SortTrace.Phase("rank-and-export");
#endif
        if (request.Criteria.Count == 0) return source;
        var output = new ItemList(count);
        foreach (var item in request.Plan.Order(keyed)) output.Add(item);
        return output;
    }

    internal static SortConfiguration ReadSnapshot() => Config.ReadSnapshot(ItemManager.Logger.LogWarning);

    internal static List<(string Type, bool Descending)> ActiveCriteria(SortConfiguration config, SortMode mode)
    {
        if (mode == SortMode.Weight) return [("Weight", true)];
        if (mode == SortMode.Value) return [("Value", true)];
        var criteria = new List<(string Type, bool Descending)>(config.Criteria.Length);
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
}
