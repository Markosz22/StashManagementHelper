# Stage 3 — Sort isolation and patch lifetime

## Behavior

- SPT core 5.0.1 is required. UIFixes and Foldables remain optional. Each feature group checks method signatures and logs patch activation. An installation failure triggers reverse-order cleanup of that group. Editor entry points require the input patch.
- The panel command keeps the requested mode across asynchronous preparation. Only the matching synchronous EFT sort can consume it. A thread-local scope tracks the current target and restores its parent in the Harmony finalizer. A skipped sort masks its parent. An exception leaves the original error intact.
- Grid placement checks target membership. Failed ranking keeps EFT's list. The menu owns its buttons, validates the panel, item and controller again at click time and detaches callbacks on dismissal or rebinding.
- Keep the early trader supply request on panel display. A changed layout alone cannot demonstrate that Value had any prices. Diagnostic builds report positive price counts.

## Verification

Run `./tools/Baseline.ps1 -NoRestore` after restoring dependencies. Both suites passed and Release and diagnostic builds produced zero warnings. The separate strict analysis reported 124 warnings and zero errors. The release archive passed validation.

TraceChecks exercises skipped and nested scopes, repeated cleanup, exceptions, requests with no invocation, busy commands, trader boundaries and failed ranking using game doubles. These failure paths were not forced in the live client.

### SPT 5.0.1 e29211, EFT 1.3.5.1.48982

Use a disposable copy of the Stage 2 fixture. Set Custom with only ContainerSize and CellSize in sortOrder. Record config change events and compare CFG and JSON hashes and last-write times after startup and after actions.

1. With UIFixes combining enabled, run Weight, cancel a normal sort, run Value and confirm a normal sort. The first diagnostic build submitted three placements. Weight and the final normal layout matched the respective Stage 2 saves exactly. Cancellation submitted nothing. The initial Value layout prompted a follow-up check because it did not establish that prices were available.
2. With the early supply request restored and UIFixes combining disabled, run Value first on a fresh fixture. The final diagnostic build reported 182 positive prices among 191 items, maximum 619787. It submitted one merge, one fold and one placement. The resulting layout differed from the initial Value run in 191 positions. Neither Custom session recorded config events or changes to file contents or write times during the actions.
3. Check the saved profile. The 60 and 15 stacks became 75. The pinned 8 and locked 7 stayed in place, the found-in-raid 5 remained separate and the rifle folded. The save contained 437 unique records, 187 moved and no unexpected changes. Quantity groups were unchanged.
4. Restore UIFixes and restart with Default EFT on the saved fixture. All eight patches activated. Right-click showed “Quick sorts require Custom mode”. The editor captured 193 items, acquired input and released it on Escape. No sort was submitted. Comparing the saves before restart and after exit showed zero changes to all 437 records.
5. Restore the original development profile, plugin, rules, plugin config and UIFixes config. All five hashes matched before server restart. The restored server listened on port 6969 and the original 438 inventory records compared unchanged.
