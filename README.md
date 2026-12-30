# Stash Management Helper

[![Latest release](https://img.shields.io/github/v/release/Markosz22/StashManagementHelper)](https://github.com/Markosz22/StashManagementHelper/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/Markosz22/StashManagementHelper/total)](https://github.com/Markosz22/StashManagementHelper/releases)
[![License](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

Group ammo, weapons and meds, put your most valuable loot first, or leave empty rows for your next raid. Stash Management Helper can fold weapons, merge stacks and rotate items whenever you sort.

**Compatibility** · Version 0.4.1 targets SPT 5.0. The sorting changes were tested on SPT 5.0.1.

**[Foldables](https://github.com/ozen-m/SPT-Foldables) support** · Tested in-game with Foldables 2.0.1 on SPT 5.0.1. Stash Management Helper works on its own. With Foldables installed, it can also fold eligible backpacks and rigs during sorting. Containers with items inside stay unfolded by default.

[Install](#installation) · [Quick start](#quick-start) · [Sorting presets](#sorting-presets) · [Troubleshooting](#troubleshooting)

## Installation

1. Close the game. Download the `StashManagementHelper.<version>.zip` asset for your SPT version from [Releases](https://github.com/Markosz22/StashManagementHelper/releases). Skip GitHub’s source code archives.
2. Extract the `BepInEx` folder into the SPT folder that contains `EscapeFromTarkov.exe`. Merge the folders if prompted.
3. Check that the DLL is at `BepInEx/plugins/StashManagementHelper/StashManagementHelper.dll`. Start the game.

Already installed? Replace the old DLL in the same folder and keep your settings. See [Upgrading](#upgrading) for how custom orders migrate.

## Quick start

**For a space-saving sort**, left-click the stash **Sort** button. By default, larger storage capacity comes first, then larger physical items. Folding, merging and rotation are on.

**To group items by category** without editing a file, try this first.

1. Open the BepInEx configuration manager (usually **F12**) and search for `StashManagementHelper`.
2. Under **(1) Options**, set **Sorting strategy** to **Custom sorting strategy**.
3. Under **(2) Custom sorting strategy**, select **Enabled** for **Sort by item type**. Clear **Enabled** for container size, item size, weight and trader value.
4. Close the menu and left-click **Sort**. Ammo comes first in the default category list. Select **Descending** as well to reverse it.

**For a one-time sort**, right-click **Sort** while using the custom strategy. Choose **Sort by Trader Value** or **Sort by Item Weight**. Both put the highest values first. Your next normal sort uses your saved settings.

## Settings

Choose **Default EFT sorting** to keep the game’s item order while using general options like folding and merging. Choose **Custom sorting strategy** to use the criteria below.

| Custom criterion | JSON name | What it compares | Default |
| --- | --- | --- | --- |
| Sort by container size | `ContainerSize` | Internal storage capacity reported by EFT | Largest first |
| Sort by item size | `CellSize` | Stash cells occupied (width × height) | Largest first |
| Sort by item type | `ItemType` | Position in your category list | Off |
| Sort by item weight | `Weight` | Total weight, including contents | Off |
| Sort by item trader value | `Value` | Best available trader offer in roubles, independent of flea prices | Off |

**Enabled** sorts ascending. **Enabled + Descending** reverses that criterion. **None** and **Descending** alone both leave it off.

**Count storage space in single-use containers** is off by default. Gifts and sealed crates then sort like items without storage when comparing capacity. Turn it on to count any capacity EFT reports. A 5 × 3 Wooden gear crate still occupies 15 cells either way.

<details>
<summary>General options, trader sorting and Foldables</summary>

| Option | Default | Effect |
| --- | --- | --- |
| Fold items | On | Folds eligible items before sorting. |
| Merge items | On | Combines compatible stacks in the same grid. Found-in-raid and other stacks stay separate. |
| Rotate items | On | Tries alternate orientations to fit items in the stash. |
| Flip sort direction | Off | Starts placing items at the bottom of the stash. Category order stays the same. |
| Skip rows | 0 | Leaves room at the starting edge of the stash. Choose 0–10 rows, capped at half the grid height. |
| Sort traders | Off | Applies custom ordering to trader inventories. |
| Sort containers outside stash | Off | Extends sorting, folding and merging to equipped gear and other containers outside the stash. |
| Fold containers with items inside | Off | Appears when Foldables is loaded. Allows folding non-empty containers when folding is enabled. |

You can sort a backpack or rig inside the stash without enabling **Sort containers outside stash**. Folding and merging skip pinned or locked items.

</details>

## Sorting presets

Run a custom sort once to create `BepInEx/plugins/StashManagementHelper/customSortConfig.json`. Open it in a text editor. Save your changes and sort again to reload them without restarting.

- `sortOrder` sets priority. The first enabled rule wins. Later rules break ties.
- `itemTypeOrder` sets the category sequence when **Sort by item type** is enabled.

For each preset, enable only the two criteria shown in F12. Replace the array after `"sortOrder":` with the one in the last column. Keep the comma between the two JSON fields.

| Goal | First | Tie-breaker | `sortOrder` array |
| --- | --- | --- | --- |
| Pack large items first (default) | Capacity ↓ | Size ↓ | `["ContainerSize","CellSize","ItemType","Weight","Value"]` |
| Group categories, largest items first | Type ↑ | Size ↓ | `["ItemType","CellSize","ContainerSize","Weight","Value"]` |
| Compare trader offers | Value ↓ | Type ↑ | `["Value","ItemType","ContainerSize","CellSize","Weight"]` |
| Find heavy gear | Weight ↓ | Type ↑ | `["Weight","ItemType","ContainerSize","CellSize","Value"]` |
| Group items with equal storage capacity | Capacity ↓ | Type ↑ | `["ContainerSize","ItemType","CellSize","Weight","Value"]` |

↑ means **Enabled**. ↓ means **Enabled + Descending**.

<details>
<summary>Copy a complete configuration with all 31 categories</summary>

This example uses the **Group categories** preset. Enable item type ascending and item size descending in F12. Move names within `itemTypeOrder` to change the groups. For example, move `"SingleUseContainers"` above `"Ammo"` to put gifts and reward crates first.

```json
{
  "sortOrder": ["ItemType", "CellSize", "ContainerSize", "Weight", "Value"],
  "itemTypeOrder": [
    "Ammo", "Grenades", "Magazines", "Weapons",
    "Headgear", "HeadgearArmor", "Facecovers", "Rigs",
    "NightAndThermalVision", "Eyewear", "Melee", "Meds",
    "Food", "Drink", "Mods", "RepairKits", "SpecialEquipment",
    "Barter", "Keys", "Money", "Armor", "Info", "Maps", "Posters",
    "Backpacks", "Headsets", "Containers", "SecureContainers",
    "SingleUseContainers", "BallisticPlates", "Armband"
  ]
}
```

Use the exact spelling and capitalization shown. Keep both lists free of duplicates and blank names. The plugin adds missing categories back on the next custom sort.

</details>

<details>
<summary>Which category does my item belong to?</summary>

| Category in `itemTypeOrder` | Items |
| --- | --- |
| `Ammo` | Cartridges and ammunition boxes |
| `Grenades` | Hand grenades and other throwables |
| `Magazines` | Weapon magazines and cylinders |
| `Weapons` | Firearms |
| `Headgear` | Hats and helmets |
| `HeadgearArmor` | Helmet attachments, covers and face shields |
| `Facecovers` | Face covers, gas masks and ballistic masks |
| `Rigs` | Tactical rigs and plate carriers |
| `NightAndThermalVision` | Night vision devices and thermal scopes |
| `Eyewear` | Glasses and goggles |
| `Melee` | Knives and other melee weapons |
| `Meds` | Medical kits, medicine and stimulants |
| `Food` | Food |
| `Drink` | Drinks |
| `Mods` | Weapon parts and attachments |
| `RepairKits` | Weapon and armor repair kits |
| `SpecialEquipment` | Special tools, the Sacred Amulet and chemical lights |
| `Barter` | Barter goods and dog tags |
| `Keys` | Mechanical keys and keycards |
| `Money` | Currency |
| `Armor` | Body armor |
| `Info` | Information items, notes, tapes, quest documents and extraction codes |
| `Maps` | Map items |
| `Posters` | Hideout posters |
| `Backpacks` | Backpacks |
| `Headsets` | Headsets |
| `Containers` | Ordinary storage cases and lockable containers |
| `SecureContainers` | Secure containers such as Gamma |
| `SingleUseContainers` | Gifts, Wooden gear crates, Arena crates, sealed event cases and promo boxes |
| `BallisticPlates` | Armor plates and inserts |
| `Armband` | Armbands |

</details>

## Upgrading

On the first custom sort after an upgrade, the plugin adds missing categories beside their default neighbors. Your existing groups keep their relative order. In 0.4.1, `SecureContainers` and `SingleUseContainers` follow `Containers`, while `Maps` and `Posters` follow `Info`.

Before writing changes, the plugin saves `customSortConfig.json.bak` alongside your file. Later backups use numbered suffixes. An up-to-date file needs no rewrite. If saving fails, the plugin logs a warning and uses the order in memory.

To restore a backup, close the game, keep a copy of the current file and copy your chosen backup to `customSortConfig.json`. The next custom sort will add any missing categories again.

## Troubleshooting

**Why are containers still first after I moved ammo to the top?** Check that item type is enabled, **Descending** is clear and `ItemType` comes before any enabled size criteria. Use the [category quick start](#quick-start) to isolate type sorting.

**Why are other items mixed into a group?** The game can fill gaps between large items with smaller ones. Unknown types come last when comparing categories in either direction. A higher-priority rule can still put a large unknown item first.

**Where are my settings?** Check `BepInEx/config/com.markosz.stashmanagementhelper.cfg` for the F12 options. The separate JSON file appears beside the DLL after the first custom sort. If neither appears, check the installation path for an extra `BepInEx` folder.

**How do I reset my custom order?** Close the game and move `customSortConfig.json` out of the plugin folder. Run a custom sort to generate fresh defaults. Invalid files stay untouched, so check the log for JSON errors if edits have no effect.

**Still stuck?** [Report a problem](https://github.com/Markosz22/StashManagementHelper/issues) with your SPT and plugin versions, active sort settings, expected order and a screenshot. Search `BepInEx/LogOutput.log` for `StashManagementHelper` and include relevant lines. Remove personal information before posting.

## Uninstallation

Close the game and remove `StashManagementHelper.dll` from its plugin folder. Keep the JSON and BepInEx settings for a future reinstall or remove them too. Uninstalling leaves your stash in its current arrangement.

[Contributing, testing and publishing releases](CONTRIBUTING.md) · [MIT license](LICENSE)
