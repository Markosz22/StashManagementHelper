# Stage 4 — Recoverable settings and read-only placement

## Settings

The editor stages CFG bytes from bound BepInEx values, retaining unbound lines. It validates both live files and their backups before publication. A flushed journal at `customSortConfig.json.editor.pending` records four pairs of byte arrays. In order they represent JSON backup, CFG backup, CFG and JSON. Each Before and After value is base64, with null for absence.

Startup checks the journal before binding settings. Reopening checks it before reading a snapshot. A fully published generation is accepted. An incomplete one rolls back only matching outputs. A locked file or foreign generation leaves recovery data and an error. When resolving a conflict, close the game, preserve the current files, journal and any .displaced files, then reconcile the external edits with a consistent pair. After unlocking a file, retry recovery by reopening or restarting. Keep recovery data until you have verified both files.

This is crash recovery across separate files. Readers outside the plugin can still observe individual replacements. A simultaneous replacement at the final filesystem boundary can leave the other writer's bytes in a .displaced file.

## Placement

The patch reads the horizontal free runs directly through an IL2CPP array span. No item removal, buffer writes or native restoration are needed. The search ignores an existing item's own rectangle, clamps skipped rows to half the grid, and mirrors both axes for reverse placement. Like the preview, it chooses the smaller Y across orientations and breaks ties horizontally. With rotation disabled it still tries vertical when horizontal fails. Stretch is considered after in-grid search for each orientation.

## Verification

Run `./tools/Baseline.ps1 -NoRestore` after restoring packages. Both suites passed. Release and diagnostic builds produced zero warnings, strict analysis reported 115 warnings and zero errors, and the release ZIP passed validation.

- The original code accepted a foreign CFG and failed the same-process migration retry. The new checks cover edits, deletion, failed staging, locked rollback, interrupted publication, complete publication and retry. Interruptions were simulated on disk.
- 128 seeded layouts with 60 movable pieces each compared the live search and preview to an independent scan. Additional cases exercise stretch, self overlap, rotation fallback, invalid dimensions and full grids.

### Live checks on SPT 5.0.1 e29211

1. Use the Stage 3 development fixture, a partial order with ContainerSize and CellSize, three skipped rows and UIFixes combining on. Normal sorting submitted one merge, one fold and one placement. All 437 resulting records matched the prior stage exactly. The 60 and 15 stacks became 75, the pinned and locked stacks stayed put and the five found-in-raid rounds stayed separate.
2. Reverse ContainerSize in the editor and save. Both backups matched their input bytes, the CFG direction changed, the JSON contained the expanded order and no pending journal remained. No inventory operation was submitted by saving.
3. Externally enable reverse placement and reopen the editor. Weight moved 191 items relative to normal, Value moved 190 relative to Weight and 182 of 191 items had positive prices. Neither changed protected items, quantity groups or any non-position data.
4. Stage a journal with published backups and CFG and an unpublished JSON. The next launch logged recovery before activating all eight patches. All four files matched the intended old generations byte for byte and the journal cleared.
5. Disable folding, merging and UIFixes combining on a crowded 10×72 fixture with ten reserved rows. During the usage pause, 175 identical-template items had changed positions before the test. The cause was not established. Use the actual loaded save immediately before sorting as the baseline. EFT rejected the sort locally after 309 placement calls. The trace showed five unsuccessful fits and no submission. All 607 inventory records matched on the next autosave.
6. Two simulated magazine drags did not move the item. Using EFT's Unequip action placed the headset at (0, 0) in the reserved area. The only difference from the rejected save was the headset moving from Earpiece to the stash. This verifies native free-space placement after rejection. Direct drag-and-drop remains unconfirmed.
7. Restore the original profile, DLL, CFG, JSON, UIFixes configuration and existing CFG backup. All six hashes matched. The test JSON backup and pending journal were absent. All 438 original inventory records matched after the server restarted on port 6969.

The live sort traces did not show a contained item during search. Self masking, exceptional inputs and stretch are covered by managed tests. No live client crash or forced native exception was induced. Private test artifacts remain outside version control.
