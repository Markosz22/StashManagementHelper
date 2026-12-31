using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace StashManagementHelper.Editor;

internal static partial class RuleWindow
{
    private static readonly List<(Rect Area,string Text)> hints = [];
    private static string tip;
    private static string pendingTip;
    private static float tipAt;
    private static Vector2 tipPoint;
    private static Rect categoryTrack, gridTrack;
    private static int grab;
    private static float grip;

    private static void Hint(Rect area, string text) => hints.Add((area,text));

    private static void HoverTip(Vector2 mouse)
    {
        var next = drag >= 0 || grab != 0 || Input.GetMouseButton(0) ? null : hints.Find(t => t.Area.Contains(mouse)).Text;
        if (pendingTip != next)
        {
            pendingTip = next;
            tipAt = Time.unscaledTime + .42f;
            if (tip != null) redraw = true;
            tip = null;
        }
        if (next != null && tip == null && Time.unscaledTime >= tipAt)
        {
            tip = next;
            tipPoint = mouse;
            redraw = true;
        }
    }

    private static void DrawTip(int w,int h)
    {
        if (tip == null || confirming) return;
        var width = Math.Clamp(tip.Length*8+24,130,390);
        var height = tip.Length > 43 ? 58 : 34;
        Box(Math.Clamp(tipPoint.x+12,0,w-width), tipPoint.y > h-height-28 ?
            tipPoint.y-height-12 : tipPoint.y+22,width,height,tip,Rgb(54,80,89),Ink,14);
    }

    // Use simple geometry so the arrows are independent of installed font coverage.
    private static void Arrow(bool types,int index,int x,int y,int count,int direction,bool end)
    {
        int to = end ? direction<0 ? 0 : count-1 : index+direction;
        bool enabled = to>=0 && to<count && to!=index;
        Hint(new Rect(x,y,32,32),end ? direction<0 ? "Move first  ·  Ctrl + Home" : "Move last  ·  Ctrl + End" :
            direction<0 ? "Move up  ·  Ctrl + Up" : "Move down  ·  Ctrl + Down");
        // Grid scrolling should not rebuild the strokes of every category button.
        var key = (types,index,to,x,y,direction,end,scale,origin.x,origin.y);
        if (used < pool.Count && pool[used].ArrowKey?.Equals(key) == true)
        {
            var existing = pool[used++];
            if (!existing.Obj.activeSelf) existing.Obj.SetActive(true);
            return;
        }
        Box(x,y,32,32,"",enabled ? Control : Row,Ink,14,enabled ? () => Move(types,index,to) : null);
        var tile = pool[used-1];
        if (tile.Arrow == null)
        {
            tile.Arrow = new Image[4];
            for (int i=0;i<4;i++)
            {
                var obj = new GameObject("Arrow stroke");
                obj.layer = 5;
                obj.AddComponent<RectTransform>().SetParent(tile.Rect,false);
                var stroke = obj.AddComponent<Image>();
                // Ordinary arrows only use three strokes. Never display an
                // unused Image at Unity's default 100x100 size.
                stroke.enabled = false;
                stroke.raycastTarget = false;
                tile.Arrow[i] = stroke;
            }
        }
        void Stroke(int i,float dx,float dy,float width,float height,float angle)
        {
            var stroke = tile.Arrow[i];
            stroke.color = enabled ? Ink : Rgb(82,102,112);
            var rt = stroke.rectTransform;
            rt.sizeDelta = new Vector2(width*scale,height*scale);
            rt.anchoredPosition = new Vector2(dx*scale,-direction*dy*scale);
            rt.localRotation = Quaternion.Euler(0,0,-direction*angle);
            stroke.enabled = true;
        }
        var shift = end ? -2 : 0;
        Stroke(0,0,shift,1.8f,13,0);
        Stroke(1,-3,shift+4,9,1.8f,45);
        Stroke(2,3,shift+4,9,1.8f,-45);
        if (end) Stroke(3,0,9,15,1.8f,0);
        else tile.Arrow[3].enabled = false;
        tile.ArrowKey = key;
    }

    private static void Insertion(bool types, Rect area,int step)
    {
        if (drag < 0 || categories != types || drag==target) return;
        int line = target - (types ? offset : 0) + (target>drag ? 1 : 0);
        Box(area.x,Math.Clamp(area.y+line*step-3,area.y,area.yMax-3),area.width,3,"",Gold,Ink);
    }

    private static Rect Thumb(Rect track,float position,float visibleRows,int total)
    {
        var range = new ScrollRange(total,visibleRows,track.height);
        return new Rect(track.x+4,track.y+range.Top(position),6,range.Thumb);
    }

    private static void Rail(Rect track,float position,float visibleRows,int total)
    {
        if (total<=visibleRows) return;
        var knob = Thumb(track,position,visibleRows,total);
        Box(track.x+4,track.y,6,track.height,"",Dark,Muted);
        Box(knob.x,knob.y,knob.width,knob.height,"",Muted,Ink);
    }

    private static bool ScrollPointer(Vector2 mouse)
    {
        if (drag>=0) return false;
        bool list = grab==1 || grab==0 && categoryTrack.Contains(mouse);
        var track = list ? categoryTrack : gridTrack;
        if (grab==0 && !track.Contains(mouse)) return false;
        float page = list ? visible : rows;
        int total = list ? Current.Categories.Length : source.Layout.Height;
        if (page>=total || track.height<24) { grab=0; return false; }
        var thumb = Thumb(track,list ? offset : firstRow,page,total);
        if (Input.GetMouseButtonDown(0))
        {
            grab = list ? 1 : 2;
            grip = mouse.y>=thumb.y && mouse.y<=thumb.yMax ? mouse.y-thumb.y : thumb.height/2;
        }
        if (grab==0) return false;
        if (!Input.GetMouseButton(0)) { grab=0; return true; }
        var value = new ScrollRange(total,page,track.height).Row(mouse.y-track.y-grip);
        if (list) offset = Mathf.RoundToInt(value);
        else firstRow = scrollGoal = value;
        hovered = null;
        UpdateHighlight();
        redraw = true;
        return true;
    }
}
