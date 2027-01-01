#nullable enable
using System;

namespace StashManagementHelper.Editor;

// Units are rows for content and logical UI pixels for the thumb.
internal readonly record struct ScrollRange(float Total,float Page,float Track)
{
    public float Limit => Math.Max(0, Total - Page);
    public float Thumb => Total <= Page ? Track : Math.Clamp(Track*Page/Total, Math.Min(24,Track), Track);
    public float Top(float row) => Limit == 0 ? 0 : (Track-Thumb)*Math.Clamp(row/Limit,0,1);
    public float Row(float top) => Track<=Thumb ? 0 : Limit*Math.Clamp(top/(Track-Thumb),0,1);
    public float Reveal(float row, int start, int height)
    {
        if (start < row || start+height > row+Page) row = start+(height-Page)/2;
        return Math.Clamp(row,0,Limit);
    }
}
