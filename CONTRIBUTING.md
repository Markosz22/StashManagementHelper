# Contributing to Stash Management Helper

For installation and player settings, see the [README](README.md). For a sorting bug, include the SPT and plugin versions, enabled criteria, category order, and expected and actual placement. A screenshot and a short log excerpt are usually enough.

## Build and test

For reproducible Release and diagnostic builds, see the [Stage 1 baseline](docs/Stage-1-baseline.md).

Run these commands from the repository root with the .NET 10 SDK. No game installation or player profile is required.

```sh
dotnet restore StashManagementHelper.csproj --configfile NuGet.Config
dotnet build StashManagementHelper.csproj -c Release --no-restore
dotnet run --project tools/ItemChecks -c Release
```

The development tool uses Roslyn to read the ordered `is` and `or` patterns in [ItemTypes.cs](SortingStrategy/ItemTypes.cs) against the game's compile references. Unsupported conditions fail validation. It also checks the [default order](SortingStrategy/ItemTypes.Order.cs) and runs regression tests for sorting and configuration upgrades in a temporary directory.

## Review item coverage after an SPT update

Update the game and SPT package references in [StashManagementHelper.csproj](StashManagementHelper.csproj) and run the checks above. A difference from the reviewed list will fail validation until reviewed.

1. Compare [reviewed.txt](tools/ItemChecks/reviewed.txt) with `tools/ItemChecks/obj/current.txt`. Each row shows the full class name, direct parent, matches in priority order and the winning category or exclusion reason. Even a new subclass covered by an existing rule needs review.
2. Check unexpected matches against the game hierarchy and, when available, SPT's `database/templates/items.json`. Place specific matches before their parent classes. For an item that cannot be sorted, document the exact class and reason in [Program.cs](tools/ItemChecks/Program.cs). Exclusions never extend to descendants.
3. Rerun the tool and review every difference. Only after review, update the affected rows in `reviewed.txt` from the generated report. Commit the reviewed list with the code. The tool never updates it automatically.
4. Rerun the checks. The pull request and release workflows run them too. Packaging stops on failure. The installation ZIP still contains only the plugin DLL.

For an in-game check, put `SingleUseContainers` between two categories in a test stash. Verify gifts and Wooden gear crates follow that order with only item type enabled, then reverse it. Compare both capacity settings with container size first. Check physical size separately. A crate's template grid alone does not establish the capacity EFT reports at runtime.

## Validate the sorting editor

The editor keeps a draft in memory. `StashCapture` reads native order on a separate list. `PreviewSource` maps the draft to detached items, then `Simulation` predicts placement. Keep game calls on the Unity thread. Never invoke a real inventory operation to generate a preview.

ItemChecks compares each predicted placement against a full first-fit scan across 128 seeded layouts. The cursor optimization is valid only while occupied cells stay occupied within one prediction. Other tests cover the backpack priority example, legacy descending categories, fresh settings, conflicts, failed writes, folding, stack transfers, fixed items and scrolling. Compare the 720-item benchmark across several Release runs on the same machine. It excludes Unity rendering and snapshot capture.

### In-game release checks

Use a disposable SPT 5 profile. Run each combination on a clean install and with a reordered 0.4.1 JSON and its matching BepInEx configuration. Record the game build, plugin versions, resolution and result. Test each manager separately so one cannot hide a failure in the other.

| F12 manager | Foldables off | Foldables on |
| --- | --- | --- |
| Configuration Manager | Fresh and upgrade | Fresh and upgrade |
| BetterBepInEx | Fresh and upgrade | Fresh and upgrade |

1. Open from F12 and the stash Sort menu. Check the compact and wide layouts, arrow icons on first draw, both scrollbars, keyboard focus, escape and return to the original window.
2. Check both preview sources. Reorder, reverse, undo, redo, reset and discard. Verify stash positions, folds, stack counts and saved rules are unchanged. Reopen and check the original settings.
3. Put Backpacks last with Item size first. Compare a large pack with ammo. Move Item type above size and verify the deciding rule changes. Save, reopen after restart and check the same preview. Confirm inventory only moves on Sort.
4. Capture the preview, sort with the same stash and compare positions, rotations, pinned items and stack totals. Repeat with bottom-up placement, skipped rows, split ammo and unfolded weapons. Check UIFixes stack combining on and off. Verify estimates are labeled and explain any differences.
5. Check the log for exceptions. Verify both editor backups after an upgrade. Block release on inventory side effects, lost settings or an unexplained mismatch in a prediction presented without an estimate warning.

## Submit a pull request

Describe the player-visible change and the checks you ran. For changes to category names or defaults, test a new configuration and an upgrade from a reordered file. Confirm the backup matches the original and a second load makes no further changes. Update the [player instructions](README.md) with the same names players see in game.

## Publishing a release

1. Make sure `master` contains the desired `<Version>` in `StashManagementHelper.csproj` and that the corresponding tag is unused.
2. Open [Release plugin](https://github.com/Markosz22/StashManagementHelper/actions/workflows/release.yml), select **Run workflow**, and leave the branch on `master`.
3. Keep **Publish a GitHub release** checked to create the version tag, generate release notes and attach the verified ZIP. Uncheck it for a test build with a downloadable ZIP only.
