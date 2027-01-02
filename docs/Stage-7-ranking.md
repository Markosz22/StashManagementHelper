# Stage 7 ranking and stack work

## Decisions

The command snapshots the JSON order once, compiles rule names and directions, and builds category ranks only when requested. A failed conversion rebuilds the plan without Value. The default live path reads only container and cell size. The editor still needs the other fields for inspection and draft edits, so it reuses the measured footprint. Placement reads current dimensions after EFT takes control.

Multiple rules sort indices over managed keys, always breaking ties by ascending input ordinal. A single rule uses stable LINQ over indices. Dispatching the comparator for every Weight comparison cost 26.7 microseconds at 720 items in the initial trial.

Stage 6 already used a two-ended preview selector. Stage 7 groups indices lazily, sorts by descending count then ascending input ordinal and works on the prediction's private copy. Live preparation instead takes the first compatible pair in grid order and rechecks the inventory after each transaction. For counts 4, 5 and 7 with a limit of 100, putting 4 into 5 first leaves a different survivor than always filling the largest. Live selection therefore keeps the original order, reads origin once per check and reuses counts within a scan. Preview transfers remain estimates.

## Paired benchmarks

Use the same [harness](../benchmarks/Program.cs) on Stage 6 (`4f63a2d`) and Stage 7. Build both with `dotnet build benchmarks -c Release`, then run each output with `--ranking` and `DOTNET_TieredCompilation=0`. Windows, .NET 10 SDK 10.0.201. Five process pairs alternating which ran first. Each process warmed up 128 times and measured 11 batches of 256 calls. Entries are medians of process medians, in microseconds and managed bytes per call.

| Workload | Stage 6 µs | Stage 7 µs | Stage 6 B | Stage 7 B |
|---|---:|---:|---:|---:|
| Default 191 | 10.666 | 6.955 | 11,472 | 1,752 |
| Mixed 191 | 11.554 | 7.180 | 16,920 | 1,776 |
| Ties 191 | 21.260 | 13.180 | 16,920 | 1,776 |
| Weight 191 | 3.857 | 4.209 | 9,656 | 4,456 |
| Default 720 | 46.954 | 38.818 | 41,088 | 5,976 |
| Mixed 720 | 69.057 | 45.613 | 59,232 | 6,000 |
| Ties 720 | 96.485 | 61.855 | 59,232 | 6,000 |
| Weight 720 | 15.715 | 14.539 | 35,040 | 15,024 |
| Stack prediction 720 | 125.852 | 100.943 | 368,512 | 306,200 |

Ranking uses seeded managed keys and materializes integer IDs. The stack case includes prediction and placement for 80 groups. At 720 items mixed ranking took 34% less time and allocated 90% fewer bytes. Weight at 191 items cost 0.352 µs more while saving 5,200 bytes. These measurements exclude native reads, rendering and network waits.

## Validation

Windows and clean Linux validation passed all four suites and archive checks with 84 existing analysis warnings. The 300 seeded cases compare ordering and inspector decisions with stable LINQ and compare detached stack survivors and counts with a repeated-sort reference. Trace tests cover metric reads, first-pair selection and ties.

### Live checks

Repeated the [Stage 6 procedure](Stage-6-pricing.md) on SPT 5.0.1 e29211 and EFT 1.3.5.1.48982. Compared saved inventories with [Compare-Stage1Inventory.ps1](../tools/Compare-Stage1Inventory.ps1).

- F12 showed Sample at the main menu and captured 194 stash items in inventory. The open preview recovered from missing rates. Both Value-only commands canceled before submission. All 438 records were unchanged.
- Default sorting submitted one merge to 75 units, one fold and one placement. Only ContainerSize and CellSize were active for 191 items. All 437 resulting records matched Stage 6. Reversing ContainerSize and saving reproduced the previous CFG, JSON and both expected backups.
- With Value unavailable, the inspector explained why Weight ranked Junk (15 kg) above Fuel (5.6 kg). Reverse placement moved 191 items and matched Stage 6. With rates restored and the mixed settings still loaded, quick Weight made no changes. Quick Value priced 182 of 191 items above zero and moved 190. Both quick saves matched Stage 6.
- Individual diagnostic samples varied. Default rank and export dropped from 18,576 to 2,576 managed bytes, while native key extraction rose from 1,608 to 27,792. Quick Weight extraction fell from 1,320 to zero and Value extraction from 37,512 to 14,840. Wrapper lifetimes and warmup differ between sessions. These single observations cannot establish an overall live speedup.
- Restart recovered all four interrupted-save files before activation and cleared the journal. With UIFixes combining temporarily off, five of 309 placement calls failed. Rejection submitted nothing and all 607 records were unchanged. Native Unequip then moved only the headset to (0, 0), matching Stage 6. Direct dragging was not tested.
- All six originals matched their backup hashes after restoration. The temporary marker, journal and generated JSON backup were absent. All 438 original records matched after the server restarted on port 6969.
