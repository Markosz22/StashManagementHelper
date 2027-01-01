using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using StashManagementHelper.Configuration;
using StashManagementHelper.SortingStrategy;
using UnityEngine;
using UnityEngine.UI;

namespace StashManagementHelper.Editor;

internal static partial class RuleWindow
{
    private const int CategoryHeight = 38, PriorityHeight = 64;
    private static readonly Color Ink = Rgb(227,234,232), Muted = Rgb(166,184,190), Gold = Rgb(240,198,120),
        Panel = Rgb(24,35,43), Row = Rgb(33,47,56), Focus = Rgb(43,72,81), Accent = Rgb(34,108,102),
        Control = Rgb(49,67,78), Dark = Rgb(13,21,28);
    private static Color Rgb(byte r, byte g, byte b) => new Color32(r,g,b,255);
    private static GameObject canvas;
    private static Font font;
    private static float scale;
    private static Vector2 origin;
    private static readonly List<Tile> pool = [];
    private static int used;

    // Pool the visible rows. Rebinding a tile changes its action without adding listeners.
    private sealed class Tile
    {
        public readonly GameObject Obj;
        public readonly RectTransform Rect;
        public readonly Image Background;
        public readonly Text Label;
        public readonly Button Button;
        public Image Icon;
        public Image[] Arrow;
        public (bool,int,int,int,int,int,bool,float,float,float)? ArrowKey;
        public RectMask2D Crop;
        public float FullHeight, ClipTop;
        public Action Click;

        public Tile()
        {
            Obj = new GameObject("Rule control");
            Obj.layer = 5;
            Rect = Obj.AddComponent<RectTransform>();
            Rect.SetParent(canvas.transform, false);
            Rect.anchorMin = Rect.anchorMax = Rect.pivot = new Vector2(0, 1);
            Background = Obj.AddComponent<Image>();
            Button = Obj.AddComponent<Button>();
            Button.targetGraphic = Background;
            Button.navigation = new Navigation { mode = Navigation.Mode.None };
            Button.onClick.AddListener(() => Click?.Invoke());
            var text = new GameObject("Text");
            text.layer = 5;
            var rt = text.AddComponent<RectTransform>();
            rt.SetParent(Rect, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(4,0);
            rt.offsetMax = new Vector2(-4,0);
            Label = text.AddComponent<Text>();
            Label.font = font;
            Label.supportRichText = false;
            Label.raycastTarget = false;
        }
    }

    private static void CreateCanvas()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        canvas = new GameObject("SMH Sorting Rules");
        var overlay = canvas.AddComponent<Canvas>();
        overlay.renderMode = RenderMode.ScreenSpaceOverlay;
        overlay.sortingOrder = 31000;
        canvas.AddComponent<GraphicRaycaster>();
        var shield = new GameObject("Block stash input");
        shield.layer = 5;
        var rt = shield.AddComponent<RectTransform>();
        rt.SetParent(canvas.transform, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        shield.AddComponent<Image>().color = new Color(.015f,.03f,.05f,.84f);
    }

    private static void DestroyCanvas()
    {
        pool.Clear();
        if (canvas != null) UnityEngine.Object.Destroy(canvas);
        canvas = null;
    }

    private static void Box(float x, float y, float w, float h, string text, Color bg, Color color,
        int size = 16, Action click = null, bool left = false, bool bold = false)
    {
        if (used == pool.Count) pool.Add(new Tile());
        var tile = pool[used++];
        tile.ArrowKey = null;
        if (!tile.Obj.activeSelf) tile.Obj.SetActive(true);
        if (tile.Arrow != null) foreach(var stroke in tile.Arrow) stroke.enabled = false;
        if (tile.Crop != null) tile.Crop.enabled = false;
        if (tile.Icon != null) tile.Icon.enabled = false;
        tile.Rect.anchoredPosition = new Vector2(origin.x + x * scale, -origin.y - y * scale);
        tile.Rect.sizeDelta = new Vector2(w * scale, h * scale);
        tile.Click = click;
        tile.Button.enabled = click != null;
        tile.Background.raycastTarget = click != null;
        tile.Background.color = bg;
        tile.Label.color = color;
        tile.Label.text = text;
        tile.Label.fontSize = Mathf.RoundToInt(size * scale);
        tile.Label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        tile.Label.alignment = left ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
    }

    private static void Label(float x, float y, float w, float h, string text, Color color, int size = 16, bool bold = false)
        => Box(x,y,w,h,text,Color.clear,color,size,null,true,bold);

    private static void ButtonAt(float x, float y, float w, string text, Action action, bool active = false, bool enabled = true)
        => Box(x,y,w,34,text,enabled ? active ? Accent : Control : Row,enabled ? Ink : Muted,15,
            enabled ? action : null,false,active);

    private static void Render()
    {
#if SMH_DIAGNOSTICS
        using var phase = new SortTrace.Phase("render-inclusive");
#endif
        redraw = false;
        used = 0;
        hints.Clear();
        categoryTrack = default;
        scale = Math.Min(1.6f, Math.Min(Screen.height / 924f, Screen.width / 970f));
        var w = Math.Min(1660, (int)(Screen.width / scale) - 48);
        var h = Math.Min(960, (int)(Screen.height / scale) - 40);
        origin = new Vector2((Screen.width - w * scale) / 2, (Screen.height - h * scale) / 2);
        var wasCompact = compact;
        compact = w < 1360;
        EvaluatePreview();
        var top = compact ? 132 : 90;
        visible = Math.Clamp((h - top - 220) / CategoryHeight, 5, Current.Categories.Length);
        offset = Math.Clamp(offset, 0, Current.Categories.Length - visible);
        if (wasCompact != compact && categories) Select(true, selected);
        priorityArea = categoryArea = default;
        Box(0,0,w,h,"",Dark,Ink);
        Label(24,12,350,40,"Sorting rules",Ink,27,true);
        Label(26,52,425,24,Draft.Dirty ? "Unsaved changes" : "Saved settings", Draft.Dirty ? Gold : Muted,15);
        ButtonAt(w-372,22,146,"Default EFT",() => Edit(Current with { Mode = SortEnum.Default }),Current.Mode == SortEnum.Default);
        ButtonAt(w-222,22,128,"Custom",() => Edit(Current with { Mode = SortEnum.Custom }),Current.Mode == SortEnum.Custom);
        ButtonAt(w-76,22,50,"X",Cancel);

        var right = compact ? Math.Min(510,w-536) : Math.Min(520,w-940);
        var left = w - right - 54;
        if (compact)
        {
            ButtonAt(20,88,170,"Priority",() => Select(false,0),!categories);
            ButtonAt(194,88,170,"Categories",() => Select(true,offset),categories);
        }
        var pw = compact ? left : 480;
        if (!compact || !categories) Priority(20,top,pw,h-top-106);
        if (!compact || categories) Categories(compact ? 20 : 20+pw+14,top,compact ? left : left-pw-14,h-top-106);
        DrawPreview(w-right-20,90,right,h-196);
        if (Current.Mode == SortEnum.Default)
            Label(300,15,w-700,55,"Custom preview inactive until you switch to Custom",Gold,15);
        else if (compact)
            Label(255,15,w-635,55,string.Join(" > ", Current.Priority.Where(r=>r.Enabled).Select(r=>r.Name)),Muted,15);
        if (message != null) Label(22,h-100,w-44,48,message,Gold,15);
        else Label(22,h-100,w-44,48,"Drag to reorder   /   Click an item to select its category",Muted,15);
        Hint(new Rect(22,h-100,w-44,48),"Tab switches lists. Arrow keys select. Ctrl + arrows moves a row.");
        ButtonAt(22,h-50,80,"Undo",() => History(false),false,Draft.CanUndo);
        ButtonAt(108,h-50,80,"Redo",() => History(true),false,Draft.CanRedo);
        ButtonAt(198,h-50,143,"Reset rules",() => Edit(Rules.Defaults));
        ButtonAt(w-285,h-50,110,Draft.Dirty ? "Cancel" : "Close",Cancel);
        ButtonAt(w-168,h-50,146,"Save rules",Save,true,Draft.Dirty);
        DrawTip(w,h);
        if (confirming)
        {
            Box(0,0,w,h,"",new Color(0,0,0,.8f),Ink,16,() => {});
            var x = (w-450)/2;
            var y = (h-160)/2;
            Box(x,y,450,160,"",Panel,Ink);
            Label(x+24,y+18,400,54,"Discard unsaved changes?",Ink,22,true);
            ButtonAt(x+24,y+94,190,"Keep editing",Cancel,true);
            ButtonAt(x+232,y+94,190,"Discard",Close);
        }
        for (int i = used; i < pool.Count; i++) pool[i].Obj.SetActive(false);
    }

    private static Color RowColor(bool types, int index) => categories != types ? Row :
        drag >= 0 && target == index ? Accent : selected == index ? Focus : Row;

    private static void Priority(int x, int y, int w, int h)
    {
        Box(x,y,w,h,"",Panel,Ink);
        Label(x+14,y+10,w-28,34,"Priority",Ink,21,true);
        Label(x+14,y+44,w-28,44,"First enabled rule wins. Later rules break ties.",Muted,15);
        priorityArea = new Rect(x+12,y+98,w-24,PriorityHeight*5);
        for (int i = 0; i < 5; i++)
        {
            int n = i, yy = y+98+i*PriorityHeight;
            var r = Current.Priority[i];
            Box(x+12,yy,w-24,58,"",RowColor(false,i),Ink);
            Label(x+18,yy,158,58,$"::  {i+1}   {r.Name}",r.Enabled ? Ink : Muted,15,true);
            ButtonAt(x+178,yy+12,56,r.Enabled ? "On" : "Off",() => { Select(false,n); Edit(Current.Toggle(n,SortOptions.Enabled)); },r.Enabled);
            ButtonAt(x+240,yy+12,w-346,r.Direction,() =>
            {
                if (r.Id == "ItemType") Select(true,offset);
                else { Select(false,n); Edit(Current.Toggle(n,SortOptions.Descending)); }
            });
            Arrows(false,n,x+w-91,yy+12,5);
        }
        ButtonAt(x+12,y+430,w-24, "Count crate and gift capacity   /   " + (Current.CountCrates ? "On" : "Off"),
            () => Edit(Current with { CountCrates = !Current.CountCrates }),Current.CountCrates);
        Insertion(false,priorityArea,PriorityHeight);
        Hint(priorityArea,"Space toggles a rule. R reverses its direction.");
        Hint(new Rect(x+12,y+430,w-24,34),"Include storage capacity reported for sealed crates and gifts.");
        Label(x+14,y+494,w-28,26,"Stash settings   /   F12",Ink,16,true);
        Label(x+14,y+524,w-28,64,$"{(Settings.FlipSortDirection.Value ? "Bottom up" : "Top down")}   /   Skip {Settings.SkipRows.Value} rows\nRotation {On(Settings.RotateItems.Value)}   /   Folding {On(Settings.FoldItems.Value)}   /   Merging {On(Settings.MergeItems.Value)}",Muted,15);
        static string On(bool value) => value ? "on" : "off";
    }

    private static void Arrows(bool types,int index,int x,int y,int count)
    {
        if (types) Arrow(true,index,x-36,y,count,-1,true);
        Arrow(types,index,x,y,count,-1,false);
        Arrow(types,index,x+36,y,count,1,false);
        if (types) Arrow(true,index,x+72,y,count,1,true);
    }

    private static void Categories(int x,int y,int w,int h)
    {
        Box(x,y,w,h,"",Panel,Ink);
        Label(x+14,y+10,w-176,34,"Categories",Ink,21,true);
        ButtonAt(x+w-156,y+12,142,"Reverse order",Reverse);
        var active = Current.Priority.Where(r => r.Enabled).ToArray();
        var index = Array.FindIndex(active,r => r.Id == "ItemType");
        var hint = index < 0 ? "Item type is off. Edit the list now or enable it in Priority." :
            index == 0 ? "Top category sorts first." : $"Breaks ties after {string.Join(", ",active.Take(index).Select(r=>r.Name))}.";
        Label(x+14,y+48,w-28,46,hint,index == 0 ? Muted : Gold,15);
        var count = Current.Categories.Length;
        categoryArea = new Rect(x+12,y+98,w-40,visible*CategoryHeight);
        for (int i=0; i<visible; i++)
        {
            int n = offset+i, yy = y+98+i*CategoryHeight;
            var name = Regex.Replace(Current.Categories[n].ToString(), "(?<=[a-z])([A-Z])", " $1");
            Box(x+12,yy,w-40,35,"",n == highlightedCategory && drag < 0 ? Accent : RowColor(true,n),Ink);
            Label(x+18,yy,w-194,35,$"::  {n+1,2}   {name}",Ink,15);
            Arrows(true,n,x+w-136,yy+1,count);
            Hint(new Rect(x+12,yy,w-188,35),"Find " + name + " in the preview");
        }
        categoryTrack = new Rect(x+w-24,categoryArea.y,14,categoryArea.height);
        Rail(categoryTrack,offset,visible,count);
        Insertion(true,categoryArea,CategoryHeight);
    }

}
