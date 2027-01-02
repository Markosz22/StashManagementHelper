#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using StashManagementHelper.Editor;
using StashManagementHelper.SortingStrategy;
using Category = StashManagementHelper.SortingStrategy.ItemTypes.ItemType;

namespace StashManagementHelper.Preview;

// Raw keys store category indices in the order used at capture, plus unfiltered capacity.
internal sealed record PreviewSource(Layout Layout, Piece[] Items, Category[] Types, string[] Native,
    bool StackFirst, bool Merge, bool PricesAvailable)
{
    internal Category? CategoryOf(Piece item) => item.Key.ItemType < 0 ? null : Types[item.Key.ItemType];

    // A background retry may change stash availability, never the user's sample selection.
    internal static PreviewSource AfterRefresh(PreviewSource? current, PreviewSource sample, PreviewSource? stash)
        => ReferenceEquals(current, sample) ? sample : stash ?? sample;

    internal PreviewResult Evaluate(Rules rules)
    {
        // The visible order already incorporates legacy descending category settings.
        var criteria = rules.Priority.Where(r => r.Enabled)
            .Select(r => (r.Id, Descending: r.Id != "ItemType" && r.Descending)).ToList();
        var omitted = !PricesAvailable && Pricing.OmitValue(criteria);
        var order = rules.Categories;
        var mapped = Items.Select(item =>
        {
            var key = item.Key;
            var type = CategoryOf(item);
            int rank = type.HasValue ? Array.IndexOf(order, type.Value) : -1;
            var capacity = SortKey.Capacity(key.ContainerSize, type == Category.SingleUseContainers, rules.CountCrates);
            return item with { Key = new(capacity, rank, key.CellSize, key.Weight, key.Value) };
        }).ToArray();
        var prediction = criteria.Count == 0 ? null :
            Simulation.Predict(Layout, mapped, criteria, Native, StackFirst, Merge);
        return new(mapped, prediction, criteria, omitted);
    }

    internal static PreviewSource Sample(bool flip, bool rotate, int skip)
    {
        var types = ItemTypes.DefaultOrder;
        var items = new List<Piece>();
        void Add(Category c, string name, int w, int h, float weight, int value, int capacity = -1)
        {
            var key = new SortKey(capacity, Array.IndexOf(types, c), w*h, weight, value);
            items.Add(new Piece("sample-" + items.Count, name, key, w, h, null));
        }
        Add(Category.Backpacks,"Day pack",3,3,1.3f,9400,20);
        Add(Category.Ammo,"Rounds",1,1,.6f,3500);
        Add(Category.Weapons,"Carbine",5,2,3.8f,31500);
        Add(Category.SingleUseContainers,"Gift",2,2,.8f,3000,6);
        Add(Category.SingleUseContainers,"Gear crate",5,3,5,12000,35);
        Add(Category.Containers,"Ammo case",2,2,2,45000,49);
        Add(Category.Rigs,"Tactical rig",3,3,1.8f,15000,12);
        Add(Category.Armor,"Vest",3,3,6,29000);
        Add(Category.Meds,"Med kit",2,1,.5f,6700);
        Add(Category.SecureContainers,"Pouch",2,2,.7f,0,9);
        Add(Category.Backpacks,"Hiking pack",4,5,2.4f,26200,32);
        foreach (var t in types)
        {
            if (items.Any(p => p.Key.ItemType == Array.IndexOf(types,t))) continue;
            var large = t is Category.Headgear or Category.Headsets or Category.RepairKits or Category.BallisticPlates;
            var tall = large || t is Category.Drink or Category.Melee or Category.Magazines;
            Add(t, t.ToString(), large ? 2 : 1, tall ? 2 : 1, .1f + items.Count * .04f, 900 + items.Count * 270);
        }
        var grid = new Layout(10,32,skip,flip,rotate);
        var original = Simulation.Predict(grid with { Skip = 0, Flip = false }, items.ToArray(),
            [("Weight",false)]).Items;
        return new(grid, original, types, items.Select(p=>p.Id).ToArray(), false, false, true);
    }
}

internal sealed record PreviewResult(Piece[] Before, Prediction? After, List<(string Id, bool Descending)> Criteria, bool ValueOmitted = false)
{
    // Only identify a merge destination when exactly one compatible stack grew.
    public Piece? Survivor(string id)
    {
        var lost = Before.FirstOrDefault(p => p.Id == id);
        if (After == null || lost?.MergeGroup == null || After.Items.Any(p=>p.Id==id)) return null;
        var original = Before.ToDictionary(p=>p.Id);
        var matches = After.Items.Where(p => p.MergeGroup == lost.MergeGroup &&
            p.Count > original[p.Id].Count).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    public string? Decision(Piece a, Piece b) => a.Fixed || b.Fixed || After == null ? null :
        a.Key.DecidingRule(b.Key, Criteria);
}
