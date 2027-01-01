#nullable enable
using System;

namespace StashManagementHelper.Preview;

// EFT stores a horizontal free run per cell. Zero means occupied, -1 is unbounded.
// Keep the span local to the synchronous search. No native calls while scanning.
internal readonly ref struct Placement(ReadOnlySpan<int> buffer, int width, int height,
    int skipRows, bool flip, bool rotate, bool stretchX = false, bool stretchY = false)
{
    private readonly ReadOnlySpan<int> runs = buffer;

    internal Cell? Find(int w, int h, Cell? original = null)
    {
        if (w <= 0 || h <= 0 || width < 0 || height < 0 || checked(width * height) > runs.Length)
            throw new ArgumentException("Invalid grid or item dimensions.");
        int skip = Math.Clamp(skipRows, 0, height / 2);
        int left = -1, right = -1, top = -1, bottom = -1;
        if (original is { } own)
        {
            left = own.X;
            top = own.Y;
            right = checked(left + (own.Vertical ? h : w));
            bottom = checked(top + (own.Vertical ? w : h));
            if (left < 0 || top < 0 || right > width || bottom > height)
                throw new ArgumentException("Item footprint outside the grid.");
        }
        var best = Scan(w, h, false, skip, left, right, top, bottom);
        if (w != h && (rotate || best == null))
        {
            var other = Scan(h, w, true, skip, left, right, top, bottom);
            // Preserve the preview policy even in reverse. Horizontal wins ties.
            if (best == null || other?.Y < best.Value.Y) best = other;
        }
        return best;
    }

    private Cell? Scan(int w, int h, bool vertical, int skip, int left, int right, int top, int bottom)
    {
        int lastX = width - w, lastY = height - h;
        for (int row = skip; row <= lastY; row++)
        {
            int y = flip ? lastY - row : row;
            for (int col = 0; col <= lastX; col++)
            {
                int x = flip ? lastX - col : col;
                int j = y;
                for (; j < y + h; j++)
                {
                    int start = j * width;
                    int run = runs[start + x];
                    if (run == -1 || run >= w) continue;
                    if (j < top || j >= bottom || x >= right || x + run < left) break;
                    // Ignore only this item's original cells. A short free run may
                    // continue beyond its old footprint on the same row.
                    if (x + w > right)
                    {
                        var tail = runs[start + right];
                        if (tail != -1 && tail < x + w - right) break;
                    }
                }
                if (j == y + h) return new(x, y, vertical);
            }
        }

        // Grow only at the far edge. Horizontal growth still respects skipped rows.
        bool extendRight = stretchX && h <= height - skip;
        if (extendRight && (!stretchY || height - width >= w))
            return new(width, flip ? lastY - skip : skip, vertical);
        if (stretchY && (stretchX || w <= width) && (!flip || skip == 0))
            return new(0, height, vertical);
        return null;
    }
}
