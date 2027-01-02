#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using StashManagementHelper.Configuration;
using StashManagementHelper.Helpers;
using StashManagementHelper.Preview;
using Engine = StashManagementHelper.SortingStrategy.SortingStrategy;

// Game objects are used only on the UI thread, never by the prediction engine.
namespace StashManagementHelper.Editor;

internal sealed class StashSnapshot
{
    private readonly Grid grid;
    private readonly Dictionary<string, Item> items;
    private readonly Dictionary<string, ItemIcon?> icons = new();
    private readonly PreviewPrices prices;
    private readonly nint session = TraderExtensions.CurrentSession;
    private Quotes? quotes;
    private bool failed;
    public PreviewSource Source { get; private set; }

    public PreviewSource ForRules(Rules rules)
    {
        Source = prices.ForRules(Source, rules);
#if SMH_DIAGNOSTICS
        if (rules.Priority.Any(r => r.Enabled && r.Id == "Value"))
            SortTrace.Event($"preview prices={Source.PricesAvailable}");
#endif
        return Source;
    }

    public double? InspectPrice(Piece piece)
    {
        if (Source.PricesAvailable && !piece.Fixed) return piece.Key.Value;
        var original = Source.Items.First(p => p.Id == piece.Id);
        return prices.Price(piece.Id) * piece.Count / original.Count;
    }

    public static StashSnapshot? Read(CompoundItem? context)
    {
        var grid = context?.Grids?.FirstOrDefault(ItemManager.IsStashGrid);
        if (grid == null && ItemUiContext.Instance?.PlayerStash is { } stash)
            foreach (var container in stash)
            {
                grid = container?.Grids?.FirstOrDefault(ItemManager.IsStashGrid);
                if (grid != null) break;
            }
        return grid == null ? null : new StashSnapshot(grid);
    }

    private StashSnapshot(Grid grid)
    {
#if SMH_DIAGNOSTICS
        using var phase = new SortTrace.Phase("capture");
#endif
        this.grid = grid;
        var config = Engine.ReadSnapshot();
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var pieces = StashCapture.Capture(grid, item => Engine.CreateSortKey(item, config, true, 0), config);
        items = grid.Items.ToDictionary(i => i.Id);
        prices = new PreviewPrices(id =>
        {
            try
            {
                if (session == 0 || (quotes == null && session != TraderExtensions.CurrentSession)) { failed = true; return null; }
                quotes ??= new Quotes();
                return quotes.Read(items[id]);
            }
            catch (Exception e)
            {
                failed = true;
                ItemManager.Logger.LogWarning("[Editor] Price unavailable: " + e.Message);
                return null;
            }
        });
        for (int i = 0; i < pieces.Length; i++)
        {
            var item = items[pieces[i].Id];
            var name = item.Template._name;
            try
            {
                var localized = EFT.LocalizationExtensions.Localized(item.ShortName, "");
                if (!string.IsNullOrEmpty(localized) && !localized.Contains(item.StringTemplateId)) name = localized;
            }
            catch { /* Early in menu loading the locale may not be ready. */ }
            pieces[i] = pieces[i] with { Name = name };
        }
        Source = new(StashCapture.Options(grid), pieces, config.Types.ToArray(), StashCapture.ReadNativeOrder(grid, pieces),
            StashCapture.StackBeforeSort(), Settings.MergeItems.Value, false);
        ItemManager.Logger.LogInfo($"[Editor] Captured {pieces.Length} items in {timer.ElapsedMilliseconds} ms.");
    }

    // Called on the existing five-second editor timer, including F12 opens.
    // A changed generation expires both successful and failed inspector reads.
    public bool RefreshPrices()
    {
        if (quotes == null && !failed) return false;
        if (!failed && quotes != null && !quotes.Changed()) return false;
        prices.Invalidate();
        quotes = null;
        failed = false;
        Source = Source with { PricesAvailable = false };
        return true;
    }

    public bool Changed()
    {
#if SMH_DIAGNOSTICS
        using var phase = new SortTrace.Phase("change-scan");
#endif
        if (session != TraderExtensions.CurrentSession || grid == null || Source.Layout != StashCapture.Options(grid) || Source.Merge != Settings.MergeItems.Value ||
            Source.StackFirst != StashCapture.StackBeforeSort() || grid.ItemCollection.Count != items.Count) return true;
        foreach (var p in Source.Items)
        {
            var item = items[p.Id];
            if (item == null || item.StackObjectsCount != p.Count || !grid.Contains(item)) return true;
            var loc = grid.ItemCollection[item];
            var size = item.CalculateCellSize();
            if (p.Width != size.X || p.Height != size.Y || item.TotalWeight != p.Key.Weight ||
                p.Fixed == ItemManager.IsFreeToManipulate(item) ||
                p.Position != new Cell(loc.x,loc.y,loc.r == ItemRotation.Vertical)) return true;
        }
        return false;
    }

    // Request only visible icons, without forcing a render. EFT owns the sprites.
    public UnityEngine.Sprite? Icon(string id, ref int budget, out bool waiting)
    {
        waiting = false;
        try
        {
            if (!icons.TryGetValue(id, out var icon))
            {
                if (budget <= 0) { waiting = true; return null; }
                budget--;
                icons[id] = icon = ItemViewFactory.LoadItemIcon(items[id], 1, false);
            }
            var sprite = icon?.Sprite;
            waiting = icon != null && sprite == null;
            return sprite;
        }
        catch (Exception e)
        {
            icons[id] = null;
            ItemManager.Logger.LogDebug("[Editor] Text icon fallback: " + e.Message);
            return null;
        }
    }
}
