#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using EFT.InventoryLogic;
using StashManagementHelper.Configuration;
using StashManagementHelper.SortingStrategy;
using Engine = StashManagementHelper.SortingStrategy.SortingStrategy;

namespace StashManagementHelper.Helpers;

// Capture the order before preparation. Only detached totals survive stack
// changes. Re-read the affected survivor against the same conversion table.
internal sealed class SortRequest
{
    internal readonly List<(string Type, bool Descending)> Criteria;
    internal SortPlan Plan { get; private set; }
    private readonly int[]? ranks;
    private Dictionary<string, (int Count, double Price)>? values;
    private bool useValue;
    private readonly bool countCrates = Settings.CountSingleUseCapacity.Value;
    private Quotes? quotes;
    internal bool Blocked { get; private set; }

    internal SortRequest(SortMode mode)
    {
        var config = Engine.LoadOrder();
        Criteria = Engine.ActiveCriteria(config, mode);
        Plan = new(Criteria);
        if (Plan.Active.HasFlag(Metrics.ItemType)) ranks = config.Ranks();
        useValue = Plan.Active.HasFlag(Metrics.Value);
    }

    internal static SortRequest? Prepare(CompoundItem container, SortMode mode)
    {
        if (Settings.SortingStrategy.Value != SortEnum.Custom) return null;
        if (File.Exists(Editor.RuleFiles.Journal(Engine.RulesPath)))
            throw new InvalidOperationException("Recover the interrupted settings save before sorting.");
        var request = new SortRequest(mode);
        if (!request.useValue) return request;
#if SMH_DIAGNOSTICS
        using var phase = new SortTrace.Phase("quote-preflight");
#endif
        try
        {
            request.quotes = new Quotes();
            request.values = [];
            foreach (var grid in container.Grids)
            foreach (var item in grid.Items)
            {
                if (!ItemManager.IsFreeToManipulate(item)) continue;
                if (request.quotes.Read(item) is not double value)
                {
                    request.Omit();
                    return request;
                }
                request.values.Add(item.Id, (item.StackObjectsCount, value));
            }
        }
        catch (Exception ex) { request.Omit(ex.Message); }
        return request;
    }

    internal void Invalidate(string? source, string target)
    {
        if (values == null) return;
        if (source != null) values.Remove(source);
        values.Remove(target);
    }

    private void Omit(string? reason = null)
    {
        if (!Pricing.OmitValue(Criteria)) return;
        Plan = new(Criteria);
        useValue = false;
        values = null;
        quotes = null;
        Blocked = Criteria.Count == 0;
        var action = Blocked ? "No rules remain. Sort canceled." : "Using remaining criteria.";
        ItemManager.Logger.LogWarning($"Trader pricing unavailable. Skipping Value. {action} {reason}");
    }

    // Also covers direct EFT list sorts with no panel preparation.
    private double Value(Item item)
    {
        if (values != null && values.TryGetValue(item.Id, out var value) && value.Count == item.StackObjectsCount)
            return value.Price;
        try
        {
            quotes ??= new Quotes();
            if (quotes.Read(item) is double price) return price;
            Omit();
        }
        catch (Exception ex) { Omit(ex.Message); }
        return 0;
    }

    internal SortKey Key(Item item) => MetricReader.Read(item, Plan.Active, ranks, countCrates,
        useValue ? Value(item) : 0);
}
