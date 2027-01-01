#nullable enable
using System;

namespace StashManagementHelper.SortingStrategy
{
    [Flags]
    public enum SortOptions
    {
        None = 0,
        Enabled = 1,
        Descending = 2
    }
}
