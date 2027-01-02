using System;
using System.Linq;
using StashManagementHelper.Preview;
using UnityEngine;

namespace StashManagementHelper.Editor;

internal static partial class RuleWindow
{
    private static void Inspector(int x,int y,int w)
    {
        var item = Find(chosen ?? hovered);
        var other = Find(second);
        if (item == null)
        {
            var merged = chosen == null ? null : result.Before.FirstOrDefault(p=>p.Id==chosen);
            Label(x,y,w,42,merged == null ? "Select an item to inspect it." :
                "Stack merged. Select a surviving stack.",Ink,16,true);
            Label(x,y+42,w,50,"Compare two items to see which rule wins. Smaller items can fill gaps above earlier items.",Muted,14);
            return;
        }

        int type = item.Key.ItemType;
        var category = type < 0 ? "Unknown" : System.Text.RegularExpressions.Regex.Replace(Current.Categories[type].ToString(), "(?<=[a-z])([A-Z])", " $1");
        string Name(Piece p) => p.Name.Length <= 18 ? p.Name : p.Name[..17] + "…";
        string Rank(Piece p) => p.Fixed ? "fixed" : result.After == null ? "" :
            "#" + (Array.FindIndex(Display,t=>t.Id==p.Id) + 1 - Display.Count(t=>t.Fixed));
        var title = other == null ? (item.Name == Current.Categories.ElementAtOrDefault(type).ToString() ||
            item.Name == category ? category : $"{Name(item)}   ·   {category}") :
            $"{Name(item)} {Rank(item)} vs {Name(other)} {Rank(other)}";
        Label(x,y,w,32,title,Ink,15,true);
        string detail;
        var rule = "ItemType";
        if (other != null && other.Id == item.Id)
            detail = "Both selections merged into this stack.";
        else if (second != null && other == null)
            detail = "Comparison stack merged. Choose another item.";
        else if (other != null)
        {
            var decision = result.Decision(item,other);
            if (decision is not null and not "Tie") rule = decision;
            detail = decision switch
            {
                null => "Fixed items keep their positions. They do not participate in ranking.",
                "Tie" => "All enabled rules tie. Source order decides.",
                _ => $"{Current.Priority.First(r=>r.Id==rule).Name} decides: {Metric(item,rule)} vs {Metric(other,rule)}."
            };
            if (result.After == null) detail = "No enabled rules. EFT sets the order.";
            if (result.ValueOmitted) detail = result.After == null
                ? "No trader rates. Value-only sort paused."
                : "Value skipped (no rates). " + detail;
        }
        else
        {
            var values = new System.Collections.Generic.List<string> { $"{item.Width} × {item.Height}" };
            if (item.Key.ContainerSize > 0) values.Add($"{item.Key.ContainerSize:0.#} slots");
            if (item.Count > 1) values.Add(type >= 0 && Current.Categories[type] == SortingStrategy.ItemTypes.ItemType.Ammo ?
                $"{item.Count} rounds" : $"×{item.Count}");
            if (item.Key.Weight > 0) values.Add($"{item.Key.Weight:0.##} kg");
            var price = IsLive ? live.InspectPrice(item) : item.Key.Value;
            if (price == null) values.Add("Price unavailable");
            else if (price > 0) values.Add($"{price:N0} RUB");
            if (item.Fixed) values.Add("Fixed");
            if (item.Position == null) values.Add("No space");
            if (chosen != null && chosen != item.Id) values.Add("Merged");
            detail = compareNext ? "Select another item to compare." : string.Join("   ·   ",values);
        }
        Label(x,y+29,w,38,detail,Muted,14);
        ButtonAt(x,y+69,w,second != null ? "Clear comparison" : compareNext ? "Cancel compare" : "Compare",() =>
        {
            compareNext = second == null && !compareNext;
            second = null;
            redraw = true;
        },compareNext,chosen!=null);
        Hint(new Rect(x,y+69,w,34),"Ranks show processing order. Left and Right select items.");
    }

    private static string Metric(Piece p,string rule) => rule switch
    {
        "ItemType" => p.Key.ItemType<0 ? "unknown" : Current.Categories[p.Key.ItemType].ToString(),
        "CellSize" => $"{p.Key.CellSize} cells",
        "Weight" => $"{p.Key.Weight:0.###} kg",
        "Value" => source.PricesAvailable ? $"{p.Key.Value:N0} RUB" : "no price",
        _ => p.Key.ContainerSize < 0 ? "no capacity" : $"{p.Key.ContainerSize} slots"
    };
}
