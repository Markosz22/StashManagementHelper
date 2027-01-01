# Stage 5 verification

## Project boundaries

The .NET 10 solution contains six projects. The plugin compiles its own wrappers and the BCL sources from [Managed.projitems](../src/Managed/Managed.projitems) directly into one DLL. The public plugin namespace and setting types are unchanged. Only the settings checks require BepInEx at test time. The coverage tool reads game metadata through Roslyn. The transaction harness links the actual transaction sources against doubles.

See [contributor commands](../CONTRIBUTING.md) for SDK selection, updating lock files, deployment, independent checks and the benchmark.

## Offline results

- Exported the staged files without local build products. Locked restore, solution build, coverage, managed checks, settings checks, trace checks and archive verification passed on Windows and in the Linux SDK 10.0.201 container. Both ZIPs contained just the expected DLL and matched their respective builds. Cross-platform DLL hashes differed.
- Windows validation and a separate coverage run succeeded from outside the checkout. The report contained 163 subclasses, 31 categories and 16 exclusions.
- Standard Release and diagnostic builds passed with warnings treated as errors. Full nullable and recommended analysis went from 115 to 87 warnings. The remaining warnings concern settings and the editor. Removing one entry from a disposable baseline caused validation to fail as expected.
- An isolated deployment probe copied only the explicitly opted-in Release build. Providing a destination alone and opting in with diagnostics both left the destination empty.
- A Windows Release run of the detached preview measured 0.470 ms and 332,696 thread-allocated bytes per evaluation over 256 edits of 720 items after 32 warmups. This single sample excludes Unity and inventory capture. It establishes no speedup.

## Live checks on SPT 5.0.1 build 48982

Used the clean Windows diagnostic build and the Stage 4 fixtures. Compare persisted saves with the [inventory comparison script](../tools/Compare-Stage1Inventory.ps1). Keep fixtures and logs private.

1. All eight patches activated. Normal sorting submitted one merge, one fold and one placement. The 60 and 15 stacks became 75, the rifle folded, and pinned, locked and found-in-raid stacks were preserved. All 437 resulting records matched Stage 4.
2. Reversing ContainerSize in the editor produced identical CFG and JSON to Stage 4, with both backups matching the input bytes. Saving submitted no inventory operation. The editor reopened after an external reverse-placement change.
3. Weight moved 191 items relative to normal. Value moved 190 relative to Weight and priced 182 of 191 items above zero. Both persisted inventories matched the corresponding Stage 4 saves exactly. Neither changed protected items or quantity groups.
4. The second launch used an interrupted save with both backups and the CFG published before the JSON. Recovery ran before patch activation. All four files matched the previous generations byte for byte and the journal cleared.
5. With folding, merging and UIFixes combining off and ten reserved rows, the pre-sort autosave matched the 607-record crowded input. It differed from Stage 4’s pre-sort save by the 175 item positions noted in that run. Compare each rejection against its own starting save. The same five failed fits in 309 calls led to local rejection with no submission. All 607 records were unchanged on the next autosave.
6. Using Unequip moved the headset from Earpiece to stash cell (0, 0). That was the only changed record. This tested native free-space placement after rejection. Direct dragging remains unverified.
7. After logout the original profile, plugin, CFG, JSON, UIFixes settings and existing CFG backup matched all six backup hashes. The temporary JSON backup and journal were absent. All 438 original inventory records matched after the server restarted on port 6969.
