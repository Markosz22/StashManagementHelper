# StashManagementHelper

A Single Player Tushonka (SPT) plugin that enhances stash management with configurable sorting capabilities.

## Installation

Download the versioned `StashManagementHelper.*.zip` asset from [Releases](https://github.com/Markosz22/StashManagementHelper/releases). Extract its `BepInEx` folder into your SPT game folder next to `EscapeFromTarkov.exe`. The plugin DLL belongs in `BepInEx/plugins/StashManagementHelper/`. The ZIP leaves existing settings intact.

## Publishing a release

1. Make sure `master` contains the desired `<Version>` in `StashManagementHelper.csproj` and that the corresponding tag is unused.
2. Open [Release plugin](https://github.com/Markosz22/StashManagementHelper/actions/workflows/release.yml), select **Run workflow**, and leave the branch on `master`.
3. Keep **Publish a GitHub release** checked to create the version tag, generate release notes and attach the verified ZIP. Uncheck it for a test build with a downloadable ZIP only.

## Features

### Customizable Stash Sorting
- Create your own sorting strategy or enhance the default EFT sorting
- Automatically fold items to optimize space
- Merge identical item stacks
- Smart item rotation for optimal fit
- Configurable empty rows at the top for item dumping
- Bottom-up sorting option  

![{1D31F86E-3274-4D1D-B9E6-FB12E472A80E}](https://github.com/user-attachments/assets/f2339a85-65ef-4e22-9bdc-6d01b43a2270)

### Sorting Strategies
Configure sorting based on multiple criteria:
- Container size
- Item size
- Item type with a customizable category order
- Item weight
- Item value

![image](https://github.com/Markosz22/StashManagementHelper/assets/41615461/521ecce7-ceda-45cc-8ab2-7539cb11b550)

## Usage

1. Configure settings according to your preferences (default settings optimized for maximum space efficiency)
2. Press the sort button
3. Global options (1) apply to both default and custom sorting methods
4. Right-click the sort button to open a quick-action menu:
   - **Default Sort**: based on your configured sorting options.
   - **Sort by Value**: sorts items by descending value.
   - **Sort by Weight**: sorts items by descending weight.

### Custom Configuration
After first use, a `customSortConfig.json` file will be generated next to the plugin DLL. This file allows you to:
- Modify `sortOrder` to prioritize different sorting criteria
- Customize `itemTypeOrder` to define the sequence of item types when using type-based sorting

The first enabled criterion in `sortOrder` takes priority. Each later criterion breaks ties. To sort mainly by category, move `ItemType` to the front and enable **Sort by item type** in BepInEx. Ascending follows the file from top to bottom. Descending reverses the known categories. Unknown items come last **within each type comparison** in either direction. A higher-priority size rule can still put a large item first.

| Category in `itemTypeOrder` | Items |
| --- | --- |
| `Containers` | Ordinary storage cases and lockable containers |
| `SecureContainers` | Secure containers such as Gamma |
| `SingleUseContainers` | Gifts, Wooden gear crates, Arena crates, sealed event cases and promo boxes |
| `Info` | Information items, notes, tapes, quest documents and extraction codes |
| `Maps` | Map items |
| `Posters` | Hideout posters |
| `SpecialEquipment` | Special tools, the Sacred Amulet and chemical lights |
| `Facecovers` | Face covers, including gas masks and ballistic masks |

**Count storage space in single-use containers** is off by default. Gifts and sealed crates then count as items without storage when comparing container capacity. Turn it on to use the capacity reported by EFT, if available. **Sort by item size** always uses the physical stash footprint.

#### Upgrading a custom order

On the next custom sort, the plugin fills in missing categories beside their default neighbors without reordering your entries. It saves the original as `customSortConfig.json.bak` next to the file, using numbered backups if needed. You can move the new names anywhere in the list. An up-to-date file needs no rewrite.

Keep both `sortOrder` and `itemTypeOrder` as arrays of unique, nonblank names. Invalid files stay untouched. If a backup or write fails, the plugin logs a warning and uses the order in memory. To restore your settings, close the game, keep a copy of the current file, then copy your chosen backup to `customSortConfig.json`. Missing categories will be added again on the next custom sort.

## Checking item coverage after an SPT update

Run these commands from the repository root with the .NET 10 SDK. No game installation or player profile is required.

```sh
dotnet restore StashManagementHelper.csproj --configfile NuGet.Config
dotnet build StashManagementHelper.csproj -c Release --no-restore
dotnet run --project tools/ItemChecks -c Release
```

The development tool uses Roslyn to read the ordered `is` and `or` patterns in [ItemTypes.cs](SortingStrategy/ItemTypes.cs) against the game's compile references. Unsupported conditions fail validation. It also checks the [default order](SortingStrategy/ItemTypes.Order.cs) and runs regression tests for sorting and configuration upgrades in a temporary directory.

1. Compare [reviewed.txt](tools/ItemChecks/reviewed.txt) with `tools/ItemChecks/obj/current.txt`. Each row shows the full class name, direct parent, matches in priority order and the winning category or exclusion reason. Even a new subclass covered by an existing rule needs review.
2. Check unexpected matches against the game hierarchy and, when available, SPT's `database/templates/items.json`. Place specific matches before their parent classes. For an item that cannot be sorted, document the exact class and reason in [Program.cs](tools/ItemChecks/Program.cs). Exclusions never extend to descendants.
3. Rerun the tool and review every difference. Only after review, update the affected rows in `reviewed.txt` from the generated report. Commit the reviewed list with the code. The tool never updates it automatically.
4. Rerun the checks. The pull request and release workflows run them too. Packaging stops on failure. The installation ZIP still contains only the plugin DLL.

For an in-game check, put `SingleUseContainers` between two categories in a test stash. Verify gifts and Wooden gear crates follow that order with only item type enabled, then reverse it. Compare both capacity settings with container size first. Check physical size separately. A crate's template grid alone does not establish the capacity EFT reports at runtime.
