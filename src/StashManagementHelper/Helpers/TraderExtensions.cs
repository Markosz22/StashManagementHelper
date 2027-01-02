#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using EFT;
using EFT.Trading;
using EFT.InventoryLogic;
using SPTushonka.Reflection.Utils;
using StashManagementHelper.SortingStrategy;
using SupplyTask = Il2CppSystem.Threading.Tasks.Task<Comfort.Common.Result<EFT.SupplyData>>;

namespace StashManagementHelper.Helpers;

// Main-thread ownership only. Never let a task continuation retain a trader,
// write through an old session, or replay a user command.
public static class TraderExtensions
{
    private sealed class Request
    {
        internal SupplyTask? Task;
        internal long Started;
        internal nint Trader, Supply;
        internal bool MissingRate;
    }

    private static readonly Dictionary<string, Request> Requests = [];
    private static IEftSession? session;
    private static nint owner;
    private static int pending;
    private static long lastPoll;
    internal static nint CurrentSession => ClientAppUtils.GetMainApp()?.GetClientBackEndSession()?.Pointer ?? 0;
    public static IEnumerable<Trader> Traders =>
        session?.Traders?.Where(t => !t.Settings.AvailableInRaid) ?? [];

    public static SupplyData? GetSupplyData(this Trader trader) => trader._supplyData;

    internal static void Missing(Trader trader)
    {
        if (Requests.TryGetValue(trader.Id, out var request)) request.MissingRate = true;
    }

    internal static void Poll()
    {
        if (pending == 0 || Stopwatch.GetElapsedTime(lastPoll).TotalMilliseconds < 200) return;
        lastPoll = Stopwatch.GetTimestamp();
        Update(false);
    }

    public static void RefreshSupplyData() => Update(true);

    private static void Update(bool demand)
    {
        try
        {
            var current = ClientAppUtils.GetMainApp()?.GetClientBackEndSession();
            var pointer = current?.Pointer ?? 0;
            if (owner != pointer)
            {
                Requests.Clear();
                pending = 0;
                owner = pointer;
                session = current;
            }
            if (current == null) return;

            var now = Stopwatch.GetTimestamp();
            int outstanding = 0;
            foreach (var trader in Traders)
            {
                var id = trader.Id;
                if (!Requests.TryGetValue(id, out var request) || request.Trader != trader.Pointer)
                    Requests[id] = request = new() { Trader = trader.Pointer };
                var supply = trader.GetSupplyData();
                if (request.Task is { } task)
                {
                    if (!task.IsCompleted && Stopwatch.GetElapsedTime(request.Started, now).TotalSeconds < 30)
                    {
                        outstanding++;
                        continue;
                    }
                    request.Task = null;
                    if (task.IsFaulted) _ = task.Exception;
                    else if (task.IsCompleted && !task.IsCanceled && request.Supply == (supply?.Pointer ?? 0))
                    {
                        var result = task.Result;
                        if (result is { Succeed: true, Value: not null })
                        {
                            trader._supplyData = result.Value;
                            request.MissingRate = false;
                            continue;
                        }
                    }
                }
                if (!demand || (supply != null && !request.MissingRate) ||
                    (request.Started != 0 && Stopwatch.GetElapsedTime(request.Started, now).TotalSeconds < 10)) continue;
                request.Started = now;
                request.Supply = supply?.Pointer ?? 0;
                request.Task = current.GetSupplyData(id);
                if (request.Task != null) outstanding++;
            }
            pending = outstanding;
        }
        catch (Exception ex)
        {
            Requests.Clear();
            owner = 0;
            session = null;
            pending = 0;
            ItemManager.Logger.LogWarning($"Trader refresh unavailable: {ex.Message}");
        }
    }
}

// One revision per captured set of traders and managed conversion tables.
// Offers are never shared across live operations.
internal sealed class Quotes
{
    private readonly record struct Revision(nint Trader, nint Assortment, int Level, float Coefficient,
        nint Supply, int Next, nint Prices, int PriceVersion, nint Courses, int CourseVersion)
    {
        internal static Revision Read(Trader trader)
        {
            var data = trader.GetSupplyData();
            var prices = data?.MarketPrices;
            var rates = data?.CurrencyCourses;
            return new(trader.Pointer, trader.CurrentAssortment?.Pointer ?? 0, trader.LoyaltyLevel,
                trader.CurrencyCoefficient, data?.Pointer ?? 0, data?.SupplyNextTime ?? 0,
                prices?.Pointer ?? 0, prices?._version ?? 0, rates?.Pointer ?? 0, rates?._version ?? 0);
        }
    }

    private readonly nint session;
    private readonly List<(Trader Trader, Revision Revision, Dictionary<string, double> Rates)> entries = [];
    internal bool Unavailable { get; private set; }

#if SMH_DIAGNOSTICS
    // A private fixture can withhold foreign conversions without editing EFT data.
    private readonly bool withhold = System.IO.File.Exists(SortingStrategy.SortingStrategy.RulesPath + ".test-no-rates");
#endif

    internal Quotes()
    {
        TraderExtensions.RefreshSupplyData();
        session = TraderExtensions.CurrentSession;
        if (session == 0) return;
        foreach (var trader in TraderExtensions.Traders)
        {
            var rates = new Dictionary<string, double>(StringComparer.Ordinal);
            if (trader.GetSupplyData()?.CurrencyCourses is { } courses)
                foreach (var pair in courses) rates[pair.Key] = pair.Value;
#if SMH_DIAGNOSTICS
            if (withhold) rates.Clear();
#endif
            entries.Add((trader, Revision.Read(trader), rates));
        }
    }

    internal bool Changed()
    {
        if (session == 0 || session != TraderExtensions.CurrentSession) return true;
        if (Unavailable) TraderExtensions.RefreshSupplyData();
#if SMH_DIAGNOSTICS
        if (withhold != System.IO.File.Exists(SortingStrategy.SortingStrategy.RulesPath + ".test-no-rates")) return true;
#endif
        int i = 0;
        foreach (var trader in TraderExtensions.Traders)
            if (i == entries.Count || Revision.Read(trader) != entries[i++].Revision) return true;
        return i != entries.Count;
    }

    internal double? Read(Item item)
    {
        if (entries.Count == 0) return Missing();
        var best = new BestOffer();
        foreach (var (trader, _, rates) in entries)
        {
            var offer = trader.GetUserItemPrice(item);
            if (!offer.HasValue) continue;
            var price = offer.Value;
            var id = price.CurrencyId;
            var currency = id.HasValue ? (string)id.Value : null;
            if (best.Include(price.Amount, currency, rates)) continue;
#if SMH_DIAGNOSTICS
            SortTrace.Event($"conversion unavailable currency={currency} rates={rates.Count}");
            if (!withhold)
#endif
            TraderExtensions.Missing(trader);
            return Missing();
        }
        return best.Value;
    }

    private double? Missing()
    {
        Unavailable = true;
        return null;
    }
}
