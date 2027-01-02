using System;
using System.Collections.Generic;
using System.Linq;
using StashManagementHelper.Configuration;
using StashManagementHelper.Helpers;
using StashManagementHelper.Preview;
using StashManagementHelper.SortingStrategy;
using UnityEngine;
using UnityEngine.UI;

namespace StashManagementHelper.Editor;

internal static partial class RuleWindow
{
    private static EFT.InventoryLogic.CompoundItem previewContext;
    private static StashSnapshot live;
    private static PreviewSource sample, source;
    private static PreviewResult result;
#nullable enable annotations
    private static Rules? evaluated;
#nullable restore annotations
    private static bool compareNext, follow;
    private static string chosen, second, hovered, failure;
    private static int highlightedCategory;
    private static float firstRow, rows, scrollGoal;
    private sealed class Bookmark
    {
        public float Row = -1;
        public string Primary, Secondary;
    }
    private static Bookmark stashMark, sampleMark;
    private static Rect viewport;
    private static readonly List<(Rect Bounds, Piece Item)> hits = [];
    private static readonly List<(Tile Tile, Piece Item, bool Vertical)> loading = [];
    private static float nextCheck, iconDeadline, nextIcon;
    private static Piece[] Display => result.After == null ? result.Before : result.After.Items;
    [System.Diagnostics.CodeAnalysis.MemberNotNullWhen(true, nameof(live))]
    private static bool IsLive => live != null && source == live.Source;

    private static void StartPreview()
    {
        sample = PreviewSource.Sample(Settings.FlipSortDirection.Value, Settings.RotateItems.Value, Settings.SkipRows.Value);
        stashMark = new();
        sampleMark = new();
        Refresh();
    }

    private static void EndPreview()
    {
        sampleSprites.Clear();
        hits.Clear();
        loading.Clear();
        live = null;
        source = sample = null;
        previewContext = null;
        result = null;
        evaluated = null;
    }

    private static void Remember()
    {
        if (source == null) return;
        var mark = IsLive ? stashMark : sampleMark;
        mark.Row = firstRow;
        mark.Primary = chosen;
        mark.Secondary = second;
    }

    private static void Refresh()
    {
        var hadStash = live != null;
        Remember();
        try { live = StashSnapshot.Read(previewContext); }
        catch (Exception ex)
        {
            live = null;
            ItemManager.Logger.LogWarning("[Editor] Stash capture failed. Using sample. " + ex);
        }
        nextCheck = Time.unscaledTime + 5;
        if (hadStash != (live != null)) redraw = true;
        SwitchSource(PreviewSource.AfterRefresh(source, sample, live?.Source), remembered: true);
    }

    private static void SwitchSource(PreviewSource next, bool remembered = false)
    {
        if (next == null || ReferenceEquals(source,next)) return;
        if (!remembered) Remember();
        source = next;
        var mark = IsLive ? stashMark : sampleMark;
        chosen = source.Items.Any(p=>p.Id==mark.Primary) ? mark.Primary : null;
        second = chosen != null && source.Items.Any(p=>p.Id==mark.Secondary) ? mark.Secondary : null;
        hovered = null;
        compareNext = false;
        evaluated = null;
        firstRow = scrollGoal = mark.Row >= 0 ? mark.Row : source.Layout.Flip ? source.Layout.Height : 0;
        redraw = true;
    }

    private static void EvaluatePreview()
    {
        if (ReferenceEquals(Current, evaluated)) return;
        var changed = evaluated != null;
        evaluated = Current;
        failure = null;
        try
        {
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            if (IsLive) source = live.ForRules(Current);
#if SMH_DIAGNOSTICS
            using (new SortTrace.Phase("evaluate"))
#endif
            result = source.Evaluate(Current);
            var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start);
            ItemManager.Logger.LogDebug($"[Editor] Evaluated {source.Items.Length} items in {elapsed.TotalMilliseconds:F2} ms.");
        }
        catch (Exception ex)
        {
            ItemManager.Logger.LogWarning("[Editor] Preview unavailable: " + ex);
            failure = "Prediction unavailable. Try Sample.";
            result = new(source.Items, null, []);
        }
        follow = changed;
        hovered = null;
        UpdateHighlight();
    }

    private static Piece Find(string id) => id == null ? null :
        Display.FirstOrDefault(p => p.Id == id) ?? result.Survivor(id);

    private static void UpdateHighlight()
    {
        highlightedCategory = Find(hovered ?? second ?? chosen)?.Key.ItemType ?? -1;
    }

    private static void Inspect(string id)
    {
        if (compareNext && id != Find(chosen)?.Id)
        {
            second = id;
            compareNext = false;
        }
        else
        {
            chosen = id;
            second = null;
            compareNext = false;
        }
        var type = Find(id)?.Key.ItemType ?? -1;
        if (type >= 0) Select(true,type);
        UpdateHighlight();
        redraw = true;
    }

    private static void InspectCategory(int index)
    {
        var first = Display.FirstOrDefault(p => p.Key.ItemType == index);
        if (first == null)
        {
            message = "No items from that category in this view. Try Sample.";
            return;
        }
        message = null;
        Inspect(first.Id);
        follow = true;
    }

    private static void PreviewTick()
    {
        var now = Time.unscaledTime;
        if (now >= nextCheck && !confirming && drag<0 && grab==0 && !Input.GetMouseButton(0))
        {
            nextCheck = now + 5;
            try
            {
                if (live == null || live.Changed()) Refresh();
                else if (IsLive && live.RefreshPrices())
                {
                    source = live.Source;
                    evaluated = null;
                    redraw = true;
                }
            }
            catch { Refresh(); }
        }
        if (Input.GetMouseButtonDown(0)) scrollGoal = firstRow;
        if (scrollGoal != firstRow && !confirming)
        {
            firstRow = Mathf.Lerp(firstRow,scrollGoal,1-Mathf.Exp(-22*Time.unscaledDeltaTime));
            if (Math.Abs(scrollGoal-firstRow)<.015f) firstRow = scrollGoal;
            redraw = true;
        }
        if (!IsLive || redraw || loading.Count == 0 || now < nextIcon || now > iconDeadline) return;
        nextIcon = now + .08f;
        int budget = 5;
        for (int i = loading.Count-1; i >= 0 && budget > 0; i--)
        {
            var (tile, item, vertical) = loading[i];
            var sprite = live.Icon(item.Id, ref budget, out var waiting);
            if (waiting) continue;
            loading.RemoveAt(i);
            if (sprite != null) SetIcon(tile, sprite, vertical, item);
        }
    }

    private static void SetIcon(Tile tile, Sprite sprite, bool vertical, Piece item, bool sampleIcon = false)
    {
        if (tile.Icon == null)
        {
            var obj = new GameObject("Stash icon");
            obj.layer = 5;
            var rt = obj.AddComponent<RectTransform>();
            rt.SetParent(tile.Rect, false);
            rt.SetAsFirstSibling();
            tile.Icon = obj.AddComponent<Image>();
            tile.Icon.raycastTarget = false;
            tile.Icon.preserveAspect = true;
        }
        var rect = tile.Icon.rectTransform;
        var size = tile.Rect.sizeDelta;
        size.y = tile.FullHeight;
        var center = new Vector2(0,tile.ClipTop-(size.y-tile.Rect.sizeDelta.y)/2);
        var bounds = (vertical ? new Vector2(size.y,size.x) : size) * .91f;
        if (sampleIcon)
        {
            // These are small toolbar sprites. Avoid enlarging or placing
            // their edges between pixels, even on a large backpack tile.
            var native = sprite.rect.size;
            if (native.x <= 0 || native.y <= 0) return;
            var fit = Math.Min(1f,Math.Min(bounds.x/native.x,bounds.y/native.y));
            bounds = native * fit;
            var corner = tile.Rect.anchoredPosition + new Vector2(tile.Rect.sizeDelta.x,-tile.Rect.sizeDelta.y)/2
                + center - bounds/2;
            center += new Vector2(Mathf.Round(corner.x)-corner.x,Mathf.Round(corner.y)-corner.y);
        }
        rect.anchoredPosition = center;
        rect.sizeDelta = bounds;
        rect.localRotation = Quaternion.Euler(0,0,vertical ? -90 : 0);
        tile.Icon.sprite = sprite;
        tile.Icon.enabled = true;
        tile.Label.text = item.Count > 1 ? item.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) : item.Fixed ? "PIN" : "";
        tile.Label.alignment = TextAnchor.LowerRight;
    }

    private static void Scroll(float delta)
    {
        scrollGoal = Math.Clamp(scrollGoal + delta, 0, Math.Max(0,source.Layout.Height-rows));
        hovered = null;
        UpdateHighlight();
        redraw = true;
    }

    private static void PreviewPointer(Vector2 mouse)
    {
        if ((viewport.Contains(mouse) || gridTrack.Contains(mouse)) && Input.mouseScrollDelta.y != 0)
        {
            Scroll(-Math.Sign(Input.mouseScrollDelta.y)*2);
            return;
        }
        var id = hits.FirstOrDefault(t => t.Bounds.Contains(mouse)).Item?.Id;
        if (hovered == id) return;
        hovered = id;
        UpdateHighlight();
        redraw = true;
    }

    private static void PreviewKeys()
    {
        if (Input.GetKeyDown(KeyCode.PageDown)) Scroll(rows);
        if (Input.GetKeyDown(KeyCode.PageUp)) Scroll(-rows);
        var step = Input.GetKeyDown(KeyCode.RightArrow) ? 1 : Input.GetKeyDown(KeyCode.LeftArrow) ? -1 : 0;
        if (step == 0 || Display.Length == 0) return;
        var index = Array.FindIndex(Display,p => p.Id == (second ?? chosen));
        var next = Display[(index < 0 ? 0 : (index + step + Display.Length) % Display.Length)];
        if (second != null) compareNext = true;
        Inspect(next.Id);
        follow = true;
    }

    private static void DrawPreview(int x, int y, int w, int h)
    {
        Box(x,y,w,h,"",Panel,Ink);
        ButtonAt(x+10,y+10,100,"My stash",() => SwitchSource(live?.Source),IsLive,live != null);
        ButtonAt(x+114,y+10,90,"Sample",() => SwitchSource(sample),!IsLive);
        Hint(new Rect(x+114,y+10,90,34),"Sample items use illustrative sizes, weights and prices.");
        if (live == null) Label(x+214,y+10,w-222,34,"Stash unavailable",Muted,14);
        var note = PreviewNote();
        var top = y+54;
        if (note != null)
        {
            Label(x+10,top,w-20,38,note,Gold,14);
            top += 42;
        }
        var layout = source.Layout;
        var cell = Math.Min(43f,(w-40)/(float)layout.Width);
        var bottom = y+h-116;
        rows = Math.Min((bottom-top)/cell,layout.Height);
        var limit = layout.Height-rows;
        firstRow = Math.Clamp(firstRow,0,limit);
        scrollGoal = Math.Clamp(scrollGoal,0,limit);
        if (follow && Find(second ?? chosen) is { Position: Cell loc } item)
        {
            int height = loc.Vertical ? item.Width : item.Height;
            firstRow = scrollGoal = new ScrollRange(layout.Height,rows,bottom-top).Reveal(firstRow,loc.Y,height);
        }
        follow = false;
        viewport = new Rect(x+(w-16-cell*layout.Width)/2,top,cell*layout.Width,cell*rows);
        gridTrack = new Rect(viewport.xMax+2,top,14,viewport.height);
        DrawGrid(cell);
        Rail(gridTrack,firstRow,rows,layout.Height);
        Inspector(x+10,bottom+4,w-20);
    }

    private static string PreviewNote()
    {
        if (failure != null) return failure;
        if (result.ValueOmitted) return result.After == null
            ? "Trader rates unavailable. Value-only sort paused. No items will move."
            : "Trader rates unavailable. Skipping Value and using the other rules.";
        if (result.After == null) return "No active rules. EFT will determine the order.";
        if (!IsLive) return null;
        var reasons = new List<string>();
        var prediction = result.After.Items;
        if (prediction.Any(p=>p.Position == null)) reasons.Add("items may not fit");
        if (prediction.Any(p=>p.FoldedSize != null)) reasons.Add("folds");
        if (result.After.Merged) reasons.Add("merges");
        if (result.Criteria.Any(c=>c.Id=="Value")) reasons.Add(source.PricesAvailable ? "cached prices" : "prices unavailable");
        return reasons.Count == 0 ? null :
            "Estimate / " + string.Join(", ",reasons) + " may affect placement.";
    }

    private static void DrawGrid(float cell)
    {
        hits.Clear();
        loading.Clear();
        iconDeadline = Time.unscaledTime + 4;
        var area = viewport;
        Box(area.x,area.y,area.width,area.height,"",Dark,Muted);
        for (int col=1;col<source.Layout.Width;col++)
            Box(area.x+cell*col,area.y,1,area.height,"",Row,Muted);
        for (int row=(int)firstRow+1;row<firstRow+rows;row++)
            Box(area.x,area.y+cell*(row-firstRow),area.width,1,"",Row,Muted);
        int budget = 5;
        var primary = Find(chosen)?.Id;
        var secondary = Find(second)?.Id;
        foreach (var p in Display)
        {
            if (p.Position is not Cell c) continue;
            var (w,h) = c.Vertical ? (p.Height,p.Width) : (p.Width,p.Height);
            var start = Math.Max(firstRow,c.Y);
            var end = Math.Min(firstRow+rows,c.Y+h);
            if ((end-start)*cell<=2) continue;
            var rect = new Rect(area.x+c.X*cell+1,area.y+(start-firstRow)*cell+1,w*cell-2,(end-start)*cell-2);
            hits.Add((rect,p));
            bool active = p.Id==primary || p.Id==secondary;
            var color = active ? Accent : p.Id==hovered ? Rgb(135,99,44) : p.Fixed ? Rgb(67,63,76) :
                p.Key.ItemType == highlightedCategory && highlightedCategory>=0 ? Focus :
                p.Key.ItemType%2==0 ? Rgb(42,57,65) : Rgb(45,53,56);
            var label = IsLive ? p.Name : TileLabel(p,rect.width);
            Box(rect.x,rect.y,rect.width,rect.height,label,color,Ink,12,() => Inspect(p.Id));
            var tile = pool[used-1];
            tile.FullHeight = (h*cell-2)*scale;
            tile.ClipTop = (start-c.Y)*cell*scale;
            if (end-start < h)
            {
                if (tile.Crop == null) tile.Crop = tile.Obj.AddComponent<RectMask2D>();
                tile.Crop.enabled = true;
            }
            if (!IsLive)
            {
                var icon = SampleIcon(p);
                if (icon != null)
                {
                    SetIcon(tile,icon,false,p,sampleIcon:true);
                    if (w>1 && h>1) tile.Label.text = p.Name;
                }
            }
            else
            {
                var sprite = live.Icon(p.Id,ref budget,out var waiting);
                if (sprite != null) SetIcon(tile,sprite,c.Vertical,p);
                else if (waiting) loading.Add((tile,p,c.Vertical));
            }
        }
    }
}
