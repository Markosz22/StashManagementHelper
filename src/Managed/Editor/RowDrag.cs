#nullable enable
namespace StashManagementHelper.Editor;

internal struct RowDrag(float x, float y)
{
    private bool moved;

    // Measure in editor coordinates so the threshold follows UI scaling.
    public bool Started(float currentX, float currentY)
    {
        float dx = currentX - x, dy = currentY - y;
        return moved |= dx * dx + dy * dy >= 25;
    }
}
