#nullable enable
using System;
using System.Collections.Generic;
using EFT;
using EFT.Trading;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using SPTushonka.Reflection.Utils;
using StashManagementHelper.Helpers;
using StashManagementHelper.SortingStrategy;
using SupplyTask = Il2CppSystem.Threading.Tasks.Task<Comfort.Common.Result<EFT.SupplyData>>;

internal static class PricingChecks
{
    internal static void Run(GridSortPanel panel)
    {
        static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        var trader = new Trader();
        ClientAppUtils.CurrentTraders = [trader];
        var old = IEftSession.Reply = new();
        TraderExtensions.RefreshSupplyData();
        TraderExtensions.RefreshSupplyData();
        Check(IEftSession.Calls == 1 && old.Reads == 0, "Duplicate or blocking supply request");
        old.Value = new(true, new());
        old.IsCompleted = true;
        ClientAppUtils.Session++;
        IEftSession.Reply = new();
        TraderExtensions.RefreshSupplyData();
        Check(trader._supplyData == null && old.Reads == 0, "Old session published a late quote");

        var supply = new SupplyData();
        supply.CurrencyCourses.Add("USD", 90);
        IEftSession.Reply.Value = new(true, supply);
        IEftSession.Reply.IsCompleted = true;
        TraderExtensions.RefreshSupplyData();
        var quotes = new Quotes();
        var item = panel._item.Grids[0].Items[0];
        Check(quotes.Read(item) == 90 * item.StackObjectsCount && !quotes.Changed(), "Missing valid supply");
        supply.CurrencyCourses["USD"] = 100;
        supply.CurrencyCourses._version++;
        Check(quotes.Changed() && quotes.Read(item) == 90 * item.StackObjectsCount, "Live rate leaked into frozen request");
        var order = SortRequest.Prepare(panel._item, SortMode.Value)!;
        var reads = trader.Reads;
        Check(!order.Blocked && order.Key(item).Value == 100 * item.StackObjectsCount &&
              trader.Reads == reads, "Ranking repeated the preflight");
        item.StackObjectsCount++;
        Check(order.Key(item).Value == 100 * item.StackObjectsCount, "Stale stack value");
        item.StackObjectsCount--;
        Check(item.Sizes == 0 && item.Matches == 0 && item.Weights == 0, "Value read unrelated metrics");
        SortingStrategy.Normal = [("ContainerSize", true), ("CellSize", true)];
        var box = new CompoundItem { Grids = [new(), new()] };
        var key = new SortRequest(SortMode.Normal).Key(box);
        Check(key.ContainerSize == 20 && key.CellSize == 6 && box.Sizes == 1 &&
            box.Matches == 0 && box.Weights == 0, "Default metrics");
        SortingStrategy.Normal = [("ItemType", true)];
        Check(new SortRequest(SortMode.Normal).Key(box).ItemType == 0 && box.Matches == 1 &&
            box.Sizes == 1 && box.Weights == 0, "Category metrics");
        var weightReads = trader.Reads;
        SortRequest.Prepare(panel._item, SortMode.Weight)!.Key(item);
        Check(item.Weights == 1 && item.Matches == 0 && item.Sizes == 0 && trader.Reads == weightReads, "Weight requested prices");

        supply.CurrencyCourses.Clear();
        SortingStrategy.Normal = [("Value", true), ("Weight", true)];
        var mixed = SortRequest.Prepare(panel._item, SortMode.Normal)!;
        Check(!mixed.Blocked && mixed.Plan.Active == Metrics.Weight && mixed.Criteria is [("Weight", true)], "Mixed fallback changed priority");
        SortingStrategy.Normal = [("Value", true)];
        Console.WriteLine("Passed session, rate revision, fallback and resized stack checks.");
    }
}

namespace Comfort.Common { public sealed record Result<T>(bool Succeed, T? Value); }

namespace EFT
{
    public sealed class Rates : Dictionary<string, double>
    {
        public nint Pointer = 1;
        public int _version;
    }
    public sealed class SupplyData
    {
        public nint Pointer = 2;
        public int SupplyNextTime;
        public Rates CurrencyCourses = new(), MarketPrices = new();
    }
    public abstract class IEftSession
    {
        public abstract nint Pointer { get; }
        public abstract Trader[] Traders { get; }
        public static SupplyTask Reply = new();
        public static int Calls;
        public SupplyTask GetSupplyData(string id) { Calls++; return Reply; }
    }
}

namespace EFT.Trading
{
    public readonly record struct Currency(string Value)
    {
        public static implicit operator string(Currency value) => value.Value;
    }
    public readonly record struct Offer(int Amount, Currency? CurrencyId);
    public sealed class Trader
    {
        public Trader Settings => this;
        public Trader? CurrentAssortment => null;
        public int Reads, LoyaltyLevel;
        public float CurrencyCoefficient;
        public bool AvailableInRaid;
        public nint Pointer = 1;
        public string Id => "test";
        public SupplyData? _supplyData;
        public Offer? GetUserItemPrice(Item item)
        {
            Reads++;
            return new Offer(item.StackObjectsCount, new Currency("USD"));
        }
    }
}

namespace StashManagementHelper.Editor
{
    static class RuleFiles { public static string Journal(string path) => path + ".pending"; }
}

namespace StashManagementHelper.SortingStrategy
{
    static class SortingStrategy
    {
        internal static List<(string, bool)> Normal = [];
        internal static string RulesPath => "";
        internal static SortConfiguration LoadOrder() => new("");
        internal static List<(string, bool)> ActiveCriteria(SortConfiguration config, SortMode mode) =>
            mode switch { SortMode.Value => [("Value", true)], SortMode.Weight => [("Weight", true)], _ => [.. Normal] };
    }

    public static partial class ItemTypes
    {
        internal static readonly (ItemType, Func<Item, bool>)[] Matchers =
            [(ItemType.Ammo, item => { item.Matches++; return true; })];
    }
}
