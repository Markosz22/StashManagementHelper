# Stash Management Helper

[![Latest release](https://img.shields.io/github/v/release/Markosz22/StashManagementHelper)](https://github.com/Markosz22/StashManagementHelper/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/Markosz22/StashManagementHelper/total)](https://github.com/Markosz22/StashManagementHelper/releases)
[![License](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

Group ammo, weapons and meds, put your most valuable loot first, or leave empty rows for your next raid. Stash Management Helper can fold weapons, merge stacks and rotate items whenever you sort.

**Compatibility** · Version 0.5.1 targets SPT 5.0.

**[Foldables](https://github.com/ozen-m/SPT-Foldables) supported** · Sorting in 0.4.1 was tested with Foldables 2.0.1 on SPT 5.0.1. With Foldables installed, Stash Management Helper can also fold eligible backpacks and rigs during sorting. Containers with items inside stay unfolded by default.

[Install](#installation) · [Quick start](#quick-start) · [Preview](#preview-your-sort) · [Examples](#sorting-examples) · [Troubleshooting](#troubleshooting)

## Installation

1. Close the game. Download the `StashManagementHelper.<version>.zip` asset for your SPT version from [Releases](https://github.com/Markosz22/StashManagementHelper/releases). Skip GitHub’s source code archives.
2. Extract the `BepInEx` folder into the SPT folder that contains `EscapeFromTarkov.exe`. Merge the folders if prompted.
3. Check that the DLL is at `BepInEx/plugins/StashManagementHelper/StashManagementHelper.dll`. Start the game.

Already installed? Replace the old DLL in the same folder and keep your settings. See [Upgrading](#upgrading) for how custom orders migrate.

## Quick start

**For a space-saving sort**, left-click the stash **Sort** button. By default, larger storage capacity comes first, then larger physical items. Folding, merging and rotation are on.

**To group items and put backpacks last**

1. Right-click **Sort** in your stash and choose **Edit sorting rules**. You can also open **F12**, find Stash Management Helper and click **Edit sorting rules**.
2. Select **Custom**. In **Priority**, turn **Item type** on and move it to the top. Leave **Item size** below it to sort by size within each category.
3. In **Categories**, move **Backpacks** to the bottom using the arrow with a bar. Drag rows or use the single arrows for smaller adjustments.
4. Check the preview and click **Save rules**. Close the editor and left-click **Sort** to move items.

**The first enabled rule wins.** If **Item size** comes first, a large backpack can come before smaller items in other categories. Later rules only break ties. Moving a category never enables or promotes **Item type**.

## Preview your sort

![Stash preview with container size first and item size second](docs/sorting-rules1.jpg)

![Item type first, with item size breaking the tie between the SVDS and SR-2M](docs/sorting-rules2.jpg)

- **My stash** uses a snapshot of your items. **Sample** uses illustrative sizes, weights and prices and works when your stash is unavailable.
- Click an item to select its category. Choose **Compare**, then click a second item to see which rule decides their order. The numbers show placement order. Smaller items can fill gaps above items placed earlier.
- **Estimate** flags possible differences from folding, stack transfers, trader prices or limited space. With all rules off, EFT determines the order. Under **Default EFT**, the custom preview shows what you could use by switching to **Custom**.
- **Reverse order** flips the category list. **Flip sort direction** in F12 changes which end of the grid fills first.
- **Undo**, **Redo** and **Reset rules** affect your draft. **Cancel** lets you discard it. Saving changes settings only. Your stash stays put until you sort.

On narrower screens, switch between the **Priority** and **Categories** tabs. Scroll the preview with the wheel or drag its scrollbar.

<details>
<summary>Keyboard shortcuts</summary>

| Keys | Action |
| --- | --- |
| Tab | Switch lists |
| ↑ / ↓ or Home / End | Select a row |
| Ctrl + ↑ / ↓ or Ctrl + Home / End | Move the selected row |
| Space | Toggle a priority rule |
| R | Change direction or reverse the category list |
| Ctrl + Z / Y / S | Undo, redo or save |
| Esc | Close or review unsaved changes |

</details>

**For a one-time sort**, right-click **Sort** while using the custom strategy. Choose **Sort by Trader Value** or **Sort by Item Weight**. Both put the highest values first. Your next normal sort uses your saved settings.

If a trader offer needs an unavailable exchange rate, the entire sort skips **Trader value** and follows the other enabled rules. If Value is the only rule, including the one-time Trader Value action, the sort stops before merging, folding or moving items. The stash preview checks for updated quotes while the editor is open. Once prices return, start a new sort when ready. The plugin never repeats a canceled sort automatically.

## Settings

Choose **Default EFT sorting** to keep the game’s item order while using general options like folding and merging. Choose **Custom sorting strategy** to use the criteria below.

| Custom criterion | JSON name | What it compares | Default |
| --- | --- | --- | --- |
| Sort by container size | `ContainerSize` | Total slots across all internal storage grids, including occupied slots | Largest first |
| Sort by item size | `CellSize` | Stash cells occupied (width × height) | Largest first |
| Sort by item type | `ItemType` | Position in your category list | Off |
| Sort by item weight | `Weight` | Total weight, including contents | Off |
| Sort by item trader value | `Value` | Best available trader offer in roubles, independent of flea prices | Off |

Use the **On** or **Off** button beside each rule and click its direction to change the order. The first category in the list sorts first.

**Count crate and gift capacity** is off by default. Gifts and sealed crates then sort like items without storage when comparing capacity. Turn it on to count any capacity EFT reports. A 5 × 3 Wooden gear crate still occupies 15 cells either way.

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

## Sorting examples

Choose **Custom**, enable the rules shown in order and turn the others off.

| Goal | First rule | Tie-breaker |
| --- | --- | --- |
| Pack large items first (default) | Container size, largest first | Item size, largest first |
| Group categories | Item type | Item size, largest first |
| Compare trader offers | Trader value, highest first | Item type |
| Find heavy gear | Weight, heaviest first | Item type |
| Group items with equal storage capacity | Container size, largest first | Item type |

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

Keep both your BepInEx settings and `customSortConfig.json`. The editor reads your previous priorities and shows the effective category order, including any previous **Descending** setting. F12 still has the strategy selector and general options. Individual rules now live in the editor.

Saving in the editor keeps the previous copy of each existing settings file beside it with the suffix `.editor.bak`. To undo a save after closing, exit the game and restore both matching backups. If another program changes a file while you edit, reopen the editor before saving.

On the first custom sort after an upgrade, the plugin adds missing categories beside their default neighbors. Your existing groups keep their relative order. In 0.4.1, `SecureContainers` and `SingleUseContainers` follow `Containers`, while `Maps` and `Posters` follow `Info`.

Before writing changes, the plugin saves `customSortConfig.json.bak` alongside your file. Later backups use numbered suffixes. An up-to-date file needs no rewrite. If saving fails, the plugin logs a warning and uses the order in memory.

To restore a backup, close the game, keep a copy of the current file and copy your chosen backup to `customSortConfig.json`. The next custom sort will add any missing categories again.

## Troubleshooting

**Why are containers still first after I moved ammo to the top?** Turn on **Item type** and move it above **Container size** and **Item size**. Use **Compare** to check which rule wins.

**Why are other items mixed into a group?** The game can fill gaps between large items with smaller ones. Unknown types come last when comparing categories in either direction. A higher-priority rule can still put a large unknown item first.

**Where are my settings?** Check `BepInEx/config/com.markosz.stashmanagementhelper.cfg` for the F12 options. The separate JSON file appears beside the DLL after saving rules or running a custom sort. If neither appears, check the installation path for an extra `BepInEx` folder.

**How do I reset my custom order?** Choose **Reset rules** and **Save rules** to restore the default custom strategy. Invalid files stay untouched, so check the log for JSON errors if edits have no effect.

**Still stuck?** [Report a problem](https://github.com/Markosz22/StashManagementHelper/issues) with your SPT and plugin versions, active sort settings, expected order and a screenshot. Search `BepInEx/LogOutput.log` for `StashManagementHelper` and include relevant lines. Remove personal information before posting.

## Uninstallation

Close the game and remove `StashManagementHelper.dll` from its plugin folder. Keep the JSON and BepInEx settings for a future reinstall or remove them too. Uninstalling leaves your stash in its current arrangement.

[Contributing, testing and publishing releases](CONTRIBUTING.md) · [MIT license](LICENSE)
