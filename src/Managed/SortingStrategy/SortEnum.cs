#nullable enable
using System.ComponentModel;

namespace StashManagementHelper.SortingStrategy;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1711",
    Justification = "Preserve the public configuration type used by existing plugins.")]
public enum SortEnum
{
    [Description("Default EFT sorting")]
    Default,

    [Description("Custom sorting strategy")]
    Custom
}