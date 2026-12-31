using System.Collections.Generic;
using BepInEx.Configuration;
using StashManagementHelper.Helpers;
using StashManagementHelper.SortingStrategy;

namespace StashManagementHelper.Configuration;

public static class Settings
{
    private const string SortingSection = "(1) Options";

    private const string SortingStrategySection = "(2) Custom sorting strategy";

    public static bool Sorting = false;

    private static Dictionary<string, SortOptions> _backup;

    public static ConfigEntry<SortEnum> SortingStrategy { get; set; }
    public static ConfigEntry<bool> FoldItems { get; set; }
    public static ConfigEntry<bool> FoldItemsWithContents { get; set; }
    public static ConfigEntry<bool> MergeItems { get; set; }
    public static ConfigEntry<bool> RotateItems { get; set; }
    public static ConfigEntry<bool> FlipSortDirection { get; set; }
    public static ConfigEntry<bool> SortTraders { get; set; }
    public static ConfigEntry<bool> SortOtherContainers { get; set; }
    public static ConfigEntry<int> SkipRows { get; set; }

    public static ConfigEntry<SortOptions> ContainerSize { get; set; }
    public static ConfigEntry<bool> CountSingleUseCapacity { get; set; }
    public static ConfigEntry<SortOptions> CellSize { get; set; }
    public static ConfigEntry<SortOptions> ItemType { get; set; }
    public static ConfigEntry<SortOptions> Weight { get; set; }
    public static ConfigEntry<SortOptions> TraderValue { get; set; }

    public static void BackupSortOptions()
    {
        _backup = new Dictionary<string, SortOptions>
        {
            { "ContainerSize", ContainerSize.Value },
            { "CellSize", CellSize.Value },
            { "ItemType", ItemType.Value },
            { "Weight", Weight.Value },
            { "Value", TraderValue.Value },
        };
    }

    public static void RestoreSortOptions()
    {
        if (_backup == null)
        {
            return;
        }

        ContainerSize.Value = _backup["ContainerSize"];
        CellSize.Value = _backup["CellSize"];
        ItemType.Value = _backup["ItemType"];
        Weight.Value = _backup["Weight"];
        TraderValue.Value = _backup["Value"];
        _backup = null;
    }

    public static void BindSettings(ConfigFile config)
    {
        // Overall
        SortingStrategy = config.Bind(SortingSection, "Sorting strategy", SortEnum.Custom,
            new ConfigDescription("Changes how items are ordered during sorting.", null, new ConfigurationManagerAttributes { Order = 100 }));

        SortTraders = config.Bind(SortingSection, "Sort traders", false,
            new ConfigDescription("Apply sorting strategy to trader window.", null, new ConfigurationManagerAttributes { Order = 99 }));

        SortOtherContainers = config.Bind(SortingSection, "Sort other containers", false,
            new ConfigDescription(
                "Also apply fold, merge, and custom order to containers outside the stash (equipped gear, inventory, etc.). " +
                "Containers inside the stash are always sorted.",
                null,
                new ConfigurationManagerAttributes { Order = 98, DispName = "Sort containers outside stash" }));

        FoldItems = config.Bind(SortingSection, "Fold items", true,
            new ConfigDescription("Fold items to save space.", null, new ConfigurationManagerAttributes { Order = 97 }));

        // Only show if Foldables mod is detected
        if (FoldablesCompatibility.IsFoldablesInstalled)
        {
            FoldItemsWithContents = config.Bind(SortingSection, "Fold containers with items inside", false,
                new ConfigDescription(
                    "When enabled, containers (backpacks, rigs) that have items inside them will be folded. " +
                    "Disabled by default. (Foldables mod compatibility)",
                    null,
                    new ConfigurationManagerAttributes { Order = 96 }));
        }

        MergeItems = config.Bind(SortingSection, "Merge items", true,
            new ConfigDescription("Merge stacking items to save space.", null, new ConfigurationManagerAttributes { Order = 95 }));

        RotateItems = config.Bind(SortingSection, "Rotate items", true,
            new ConfigDescription("Rotate items for best fit.", null, new ConfigurationManagerAttributes { Order = 94 }));

        FlipSortDirection = config.Bind(SortingSection, "Flip sort direction", false,
            new ConfigDescription("Start sorting from bottom up.", null, new ConfigurationManagerAttributes { Order = 93 }));

        SkipRows = config.Bind(SortingSection, "Skip rows", 0,
            new ConfigDescription("Skips the first # rows in stash.", new AcceptableValueRange<int>(0, 10), new ConfigurationManagerAttributes { Order = 92 }));

        // Sorting strategy
        ContainerSize = config.Bind(SortingStrategySection, "Sort by container size", SortOptions.Enabled | SortOptions.Descending,
            new ConfigDescription("Edit priority, directions and categories. Saving does not move inventory.", null,
                new ConfigurationManagerAttributes { Order = 51, DispName = "Sorting rules", HideDefaultButton = true,
                    CustomDrawer = Editor.RuleWindow.DrawLauncher }));

        CountSingleUseCapacity = config.Bind(SortingStrategySection, "Count storage space in single-use containers", false,
            new ConfigDescription("When sorting by container size, include the capacity EFT reports for gifts and sealed crates. " +
                "This does not change their physical size.", null, new ConfigurationManagerAttributes { Browsable = false }));

        CellSize = config.Bind(SortingStrategySection, "Sort by item size", SortOptions.Enabled | SortOptions.Descending,
            new ConfigDescription("Sort by item size", null, new ConfigurationManagerAttributes { Browsable = false }));

        ItemType = config.Bind(SortingStrategySection, "Sort by item type", SortOptions.None,
            new ConfigDescription("Sort by item type", null, new ConfigurationManagerAttributes { Browsable = false }));

        Weight = config.Bind(SortingStrategySection, "Sort by item weight", SortOptions.None,
            new ConfigDescription("Sort by item weight", null, new ConfigurationManagerAttributes { Browsable = false }));

        TraderValue = config.Bind(SortingStrategySection, "Sort by item trader value", SortOptions.None,
            new ConfigDescription("Sort by trader value", null, new ConfigurationManagerAttributes { Browsable = false }));
    }

    public static SortOptions GetSortOption(string typeName)
    {
        return typeName switch
        {
            "ContainerSize" => ContainerSize.Value,
            "CellSize" => CellSize.Value,
            "ItemType" => ItemType.Value,
            "Weight" => Weight.Value,
            "Value" => TraderValue.Value,
            _ => SortOptions.None
        };
    }
}
