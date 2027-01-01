# Stage 2 inventory transactions

Tested on SPT 5.0.1 e29211, EFT 1.3.5.1.48982 and UIFixes 7.0.2. See [Stage 1](Stage-1-baseline.md) for the original failure. The old characterization tests now assert safe behavior.

## Ownership and ordering

- A confirmed GridSortPanel.Sort starts one command. The UI driver polls it on Unity's main thread. The active command blocks another panel request. Quick actions carry a request-local criterion through the delay without writing BepInEx options.
- The UIFixes compatibility patch skips its StackFirst prefix on SMH-controlled sorts. SMH's merge setting therefore controls stacking there, even when the UIFixes option differs. Outside SMH's scope its original prefix remains available. Unknown panel or ItemManipulator.Sort prefixes disable SMH preparation. Normal requests then use the other patches and native path, and quick requests stop.
- ItemManipulator.Sort returns a typed operation to its caller. The patch only scopes ranking and placement and restores the previous flag in its finalizer. Direct calls, including simulation, cannot start SMH transactions. Detached preview never starts a command.
- Each merge or fold builds a candidate with the game's simulation argument set to true. Only the confirmed command submits that candidate. It checks the completed task and reads the grid again before advancing. Placement uses one non-simulated sort and one submission. Completion is polled without waiting on the Unity thread.
- Rejection, cancellation, fault, a changed session or target, or a mismatch in count, identity, grid, ownership, lock or fold state stops dependent work. A timed-out command stops advancing after 30 seconds and continues observing until settlement or a session change. No automatic replay occurs. Unknown results, reconciliation failures and faulted or canceled tasks prevent another command in the same session. Earlier accepted mutations can persist if a later step fails.
- The future exchange-rate preflight belongs at panel acceptance before SortCommand.Start, with StackFirst already guarded. A Value-only refusal there can prevent all preparation and placement. This stage does not implement rate fallback.

## Stack origin

An initial test preserved locks but combined the free stacks into 80. The client reported false for SpawnedInSession, MarkedAsSpawnedInSession and the base backing field on the five rounds whose save flag was true. Ammo and Money override the property. StackOriginPatch captures the serialized flag at ItemDeserializer.CreateItem and checks both pointer and ID. Missing cache entries prevent auto-merging these types, including in preview. The cache clears every 16,384 captures. New or evicted stacks may remain separate until reload. The patch does not change item properties.

## Live comparisons

Use the Stage 1 temporary fixture with 438 inventory records and the same five ammo stacks. Also unfold the AK-105 and place it horizontally at (0, 0) in the empty reserved rows. Compare saves after server persistence or client logout with tools/Compare-Stage1Inventory.ps1. Check the actual consumed ID, surviving stack counts, fold state and all surviving records separately.

| Action | Observed result |
| --- | --- |
| Cancel normal confirmation | No sort or submission in the trace. All 438 saved records unchanged. |
| Confirm with UIFixes stacking enabled | One merge, one fold, one placement. 437 unique IDs remained. |
| Confirm on fresh fixture with stacking disabled | Same 437 records, including positions. Placement pending then successful after about 429 ms including polling. |
| Restart server and reload client | All 437 records matched. No replay or missing-item reload warning. |
| One-time Weight after reload | One placement, 190 position changes and no other inventory changes. |
| Normal after Weight | One placement. All 437 records matched the pre-Weight save again. |

Both normal fixture runs consumed only the 15-round ID and increased 60 to 75. The pinned 8 at (2, 44), locked 7 at (3, 44) and five found-in-raid rounds retained their IDs and counts. The rifle folded. Exactly 100 positions changed and no quantity group changed. The disabled run also included the additional check for other ItemManipulator.Sort prefixes and task timing. The reload and quick checks used the final diagnostic build.

The original profile, DLL, SMH CFG, JSON and UIFixes CFG matched backup hashes before the normal server restart. All 438 original inventory records matched after restart. Private logs and saves are in ignored artifacts/stage2/live-01.

## Verification limits

Run ./tools/Baseline.ps1 -NoRestore with restored dependencies. Release and diagnostic builds had zero warnings and errors. The opt-in nullable and recommended analyzer pass reported 140 warnings. Both regression suites and release ZIP verification passed.

Delayed and failed preparation, cancellation, stale ownership, session changes, nested calls and simulated sort entry were exercised with controlled doubles in tools/TraceChecks. No live server failure was induced. Direct nested-container calls and arbitrary third-party vetoes were not exercised in-game. Recheck the UIFixes signature and item deserialization on newer builds. No performance gain is inferred from these diagnostic runs.
