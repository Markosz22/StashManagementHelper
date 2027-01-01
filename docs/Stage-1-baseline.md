# Stage 1 baseline

The minimum supported client is SPT 5.0.1. The offline checks below passed.
Stage 1 reproduced a **release-blocking inventory failure** on the development
fixture. A simulated sort submitted real merges and the server received
a sort referencing an item it had already consumed. Avoid automatic sorting
with partial stacks on valued profiles until this is addressed. The baseline
records existing behavior and does not change it.

## Reproduce the offline run

From the repository root with PowerShell 7.2+ and the .NET 10 SDK, run
`./tools/Baseline.ps1`. Use `-NoRestore` only with current restore assets
for the plugin, ItemChecks and TraceChecks. Output goes to a new directory
under `artifacts/stage1`. The script clears PluginsPath for the run, restores
the caller's setting on exit and never installs a DLL.

The output contains the SDK and package manifest, runtime list, hierarchy,
test and build logs, separate Release, diagnostic and strict analysis builds,
and a ZIP checked against the Release DLL. Only the normal Release DLL belongs
in the distribution. Save the working diff alongside the manifest for a dirty
checkout. Keep local logs private.

## Reference results

The original source was commit `37892e27f275356051fd512a0e6695155e8bbe30`,
tree `09702af935693b59101421a2784e3161b66ed304`. Two non-incremental
Release builds with SDK 10.0.201 and existing restore assets produced
the same SHA-256 digest.

- Original DLL — `415B67005B1E77D12B0CA9C83438CE048FF82CD6B3AB9CFA55EF1CE65688DB17`
- Item report — `1B4C65652BECFD5A1DC45A27E6721F437D0E12A3F370CF0D4BFA51CACA0AFE41`
- Normal build — 0 warnings and 0 errors.
- Nullable enabled with analysis level 10.0-recommended — 130 nullable warnings and 16 analyzer warnings, 0 errors.
- ItemChecks — 163 subclasses, 31 categories and 16 exclusions. Coverage and regression checks passed.
- Original 720-item smoke check — 1.10 and 1.14 ms per evaluation, 332,922 allocated bytes per evaluation in both runs. Each run averaged 32 edits.
- Instrumented source with diagnostics disabled — 1.09 ms and 332,922 bytes per evaluation. The diagnostic build compiled cleanly and detached observer checks passed.

The smoke check uses identical one-cell items and measures the calling
thread. It excludes live capture, game placement, UI and transaction waits.
The timing differences do not establish an improvement. The first restore
of the modified project reported NU1900 when the package feeds were
unreachable. A forced restore with feed access succeeded.

## Live baseline on 2027-01-01

Run `live-01` used SPT 5.0.1 e29211 PvE, EFT 1.3.5.1.48982, Windows 11
x64, Unity 6000.5.7f1, .NET 10.0.16 and BepInXDX 6.0.0-be.106 at
2560 × 1440. BetterBepInEx 2.0.1 and Tyfon.UIFixes 7.0.2 were loaded.
No Foldables load was observed. All five patches enabled. A second
FindFreeSpacePatch appeared in the log, so these results include other
mods. The clock ran at 10,000,000 ticks/s.

The stash had 194 direct children, including 14 already folded items.
Custom rules ranked larger containers first, then larger footprints.
Rotation, folding and merging were enabled. Placement ran top down with
three rows skipped. Trader and outside-stash sorting were disabled.

| Editor phase | ms | Managed bytes |
| --- | ---: | ---: |
| First stash-menu capture | 9.5308 | 332,000 |
| First evaluation | 3.2666 | 124,992 |
| First inclusive render | 29.9706 | 870,232 |
| Draft evaluation with container size disabled | 0.3747 | 97,552 |
| Second capture via F12 | 1.4806 | 232,880 |
| Second open evaluation | 0.3164 | 99,096 |
| Second open inclusive render | 16.3919 | 778,232 |

Hover, scrolling, editing and discarding produced no inventory submissions.
The draft edit reused the capture. Both captures reached ItemListSort with
`sorting=False`. Preserve that distinction when changing the patch.
Across 38 mixed renders, the median was 0.1964 ms and 14,144 bytes.
An extended pause left the editor open for about four hours. The 2,890
change scans had a median of 0.3900 ms and p95 of 0.5192 ms, both with
2,144 bytes at those percentiles. Profile editor creation and first render
before optimizing idle scans. Inclusive render time overlaps nested work.

| Sort | Prepare ms | Native keys ms | Rank and export ms | Placement ms | Total ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1 · Saved rules | 3.3060 | 0.2906 | 0.3774 | 3.4233 | 12.0208 |
| 2 · One-time weight | 0.3744 | 0.2469 | 0.0692 | 0.5901 | 4.0258 |
| 3 · Saved rules with fold | 3.8523 | 0.2161 | 0.0433 | 0.6552 | 6.6935 |

Canceling confirmation produced no sort. All three accepted sorts ran on
managed thread 2 with parent 0, simulate=False and runOriginal=True.
Preparation preceded ItemListSort, key extraction, ranking, FindFreeSpace
and the sort postfix. Each finalizer recorded 194 placements, no exception
and sorting=False. These are individual samples with different workloads.
They cannot establish a speedup or a general synchronous completion contract.

The weight sort changed 193 locations and no other item fields. To stage a
fold, equip the AK-105 in the empty back slot, unfold and unequip it into
the free top rows. Sort 3 submitted one fold during preparation. The trace
observed success after 1.8862 ms before ItemListSort. No pending task was
observed. After normal client exit the complete saved PMC Inventory matched
the original parsed JSON, including all 438 records, positions and rotations.

The server and launcher were already running and remained open. The initial
backup used repeated hash checks with the client closed. Only the DLL was
replaced. The restored DLL, CFG and JSON matched their original hashes.
The live profile was left in place since non-inventory data changed during
the session. Private snapshots and trace are under ignored
`artifacts/stage1/live-01`. Verification used the server save on disk.

## Controlled merge and reload tests on 2027-01-01

Run `live-02` used the same host and diagnostic DLL. With the server
stopped, copy the development profile and set five existing top-level
9×19 Pst gzh stacks to 60 and 15 free, 8 pinned, 7 locked and 5 free
with `upd.SpawnedInSession=true`. Keep their original IDs. Use
`upd.PinLockState` values 1 and 2 for pinned and locked. The expected
result under the plugin's grouping rule is 75, 8, 7 and 5, with only
the 15-round source consumed. The original profile was backed up separately.

| Normal sort on identical fixture | UIFixes pre-sort stacking on | UIFixes pre-sort stacking off |
| --- | --- | --- |
| Surviving round counts | 88, 7 | 80, 8, 7 |
| Pinned stack | Consumed | Unchanged at (2, 44) |
| Locked stack | Unchanged at (3, 44) | Unchanged at (3, 44) |
| Five rounds marked found-in-raid | Merged into ordinary stack | Merged into ordinary stack |
| Inventory records before → after | 438 → 435 | 438 → 436 |
| Surviving stash locations changed | 0 | 98 |
| Plugin sort trace | No Sort.begin | One simulated sort on thread 2 |

Canceling the prompt produced no plugin sort event. With the original
UIFixes 7.0.2 setting, the server saved three consumed IDs without the
plugin logging a sort or submission. Inspection of the installed
`UIFixes.SortPatches.StackFirstPatch` showed that its GridSortPanel
prefix runs StackAll before calling ItemManipulator.Sort. The comparison
implicates that earlier path. The trace cannot attribute individual
transactions outside this plugin. Neither run lost rounds, but both
changed the totals by found-in-raid status. The runtime getter was not
traced, so the cause of the mismatch with the serialized flag is unresolved.

With only **Combine Stacks Before Sorting** disabled, the trace showed
the following sequence.

1. Sort 1 entered with parent 0, simulate=True and runOriginal=True.
   The plugin submitted 5 into 60. It observed success at 8.2873 ms and
   read back source 0 and target 65.
2. The plugin submitted 15 into 65. The task was pending. The merge loop
   treated that as failure and stopped the group. Sorting continued through
   ranking and 191 placement calls. Sort.end recorded no exception at
   34.4838 ms from entry.
3. The observer saw success 83.3027 ms after the second submission,
   about 62.81 ms after Sort.end. The server reported a missing item
   during auto-sort and required a reload. Its ID matched the 15-round
   source. Task success did not establish that the overall sort was valid.
4. No further sort was issued. A new server process and fresh game client
   opened the saved stash. All 436 records matched after reload. The
   diagnostic client was closed and the original profile, DLL, plugin CFG,
   JSON and UIFixes CFG were verified against backup hashes before the
   normal server restart. All 438 original records matched after restart.

The one-time weight case was covered in live-01. It was not repeated on
the failing fixture after unintended submissions. A live nested sort was
not observed. Do not retry an uncertain operation to obtain another sample.

### Repeatable checks

Run `dotnet run --project tools/TraceChecks -c Release`. The detached
harness links the actual ItemManager, SortPatch and SortTrace with controlled
game responses. It covers local and server rejection, delayed success and
rejection without replay, separate grids, protected items and differing
found-in-raid flags. It also reproduces simulation reaching the controller
for both merge and fold, and an inner postfix clearing the outer sorting
flag and invoking option restoration early. These assertions characterize
existing defects. Invert them when fixing the behavior.

Run `./tools/Compare-Stage1Inventory.ps1 -Before <initial.json> -After <saved.json>`
on private copies. It reports record changes, protected-item changes and
quantity differences by parent, slot, template and found-in-raid flag.
The ignored `artifacts/stage1/live-02` folder contains the fixture,
combined and isolated saves, closed and reload snapshots and local logs.
Keep profiles and raw logs private.

Before release, require zero network submissions in simulation, completion
or reconciliation before placement, correct restoration across nested calls,
and matching protected items and status totals with both UIFixes settings.

## Live trace procedure

Use an idle development installation and back up the profile, installed DLL,
JSON and CFG with the client and server closed. Record hashes and keep
the original log. The previously observed host used SPT 5.0.1, EFT
1.3.5.1.48982, Unity 6000.5.7f1, .NET 10.0.16, BepInXDX 6.0.0-be.106,
HarmonyX 2.16.1 and Il2CppInterop 1.6.30. Record the actual versions,
optional mods and settings for each new run.

1. Copy only the diagnostic DLL into the development plugin folder. Confirm
   the `[SMH trace]` frequency marker and all five patch enables. The
   diagnostic build has automatic deployment disabled.
2. Record the first editor open separately from subsequent opens. Test F12,
   the stash menu, idle change checks, hover, scroll, draft edits and discard.
   Expect no inventory submissions from preview. Record capture, change-scan,
   evaluate and render-inclusive separately. Rendering includes nested work.
3. Use a known stash with partial stacks, a foldable item and pinned items.
   Record positions, rotations, counts and fold state before the test.
   Begin with a normal sort. Correlate Sort.begin, preparation, submissions,
   ItemListSort, FindFreeSpace, postfix and Sort.end by sort ID. Check
   simulation flags, thread IDs and nested parent IDs. Stop on unintended
   submissions or unresolved operations. Never replay a pending transaction.
4. Compare the saved state after reload, accounting for consumed stack IDs
   and totals by grid, template and found-in-raid status. If safe, repeat
   with one-time sorting and cancellation from identical starting data.
5. Close the game and server, preserve the trace and restore the original
   DLL, settings and development profile. Confirm hashes.

Trace ticks use the startup Stopwatch frequency. Phase bytes are synchronous
managed allocations only. The driver polls up to 32 pending tasks on the
game thread. Completion times include polling delay. Expiry after 30 seconds,
an off-thread submission or an observer limit means the outcome is unknown.
Tracing adds work and captures the plugin's own patch sequence. Verify other
mods' ordering separately. The detached checks use stand-ins and do not
validate HarmonyX finalizer binding or real IL2CPP callbacks.
