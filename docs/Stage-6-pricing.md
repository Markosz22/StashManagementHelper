# Stage 6 verification

## Pricing and fallback

A panel request freezes the configured order and conversion tables before processing movable items. A RUB offer uses its face value. No offers produce zero. A missing or invalid conversion for a positive offer removes Value for the entire request, including items already priced. Without another rule the panel releases progress before preparing or submitting inventory work. The live command reuses quotes until a stack changes or an item is folded.

Supply requests are owned by the active session and polled on the main thread. A change to the session identity discards pending work. The editor checks quote revisions on its existing five-second timer. A refreshed preview never queues a sort.

## Paired performance comparison

Use SDK 10.0.201 on Windows. Build the [benchmark](../benchmarks/Program.cs) against both the Stage 5 managed sources at commit 7369e9c and the Stage 6 sources. To reproduce, copy only the Stage 6 benchmark Program.cs into a separate checkout of that commit. Build both benchmark projects in Release and run each DLL with DOTNET_TieredCompilation=0. Alternate which version runs first in each of five pairs with the game closed.

Each process runs 128 warmups and 11 batches of 256 operations per case. The table shows the median of five process medians, in microseconds and managed bytes per operation. The workload uses 720 one-cell items and deterministic synthetic quotes.

| Workload | Stage 5 µs | Stage 6 µs | Stage 5 bytes | Stage 6 bytes | Quote reads |
| --- | ---: | ---: | ---: | ---: | ---: |
| Rule edit | 124.288 | 125.446 | 332,552 | 332,560 | 0 |
| Value disabled, cache setup only | 0.020 | 0.020 | 184 | 184 | 0 |
| Fresh price cache | 17.926 | 14.292 | 154,040 | 119,872 | 720 |
| Cached Value edit | 127.026 | 127.525 | 329,608 | 329,616 | 0 |

Fresh price cache construction took 20.3% less time and allocated 22.2% fewer bytes. Both edit cases gained eight bytes and their timing ranges overlapped. These figures exclude IL2CPP, rendering and server waits. They do not measure end-to-end live sort speed.

## Regression checks

Windows and Linux locked builds passed all four suites and single-DLL archive validation. Strict analysis reported 84 warnings, down from 87, with no new findings. Controlled tests cover late responses across session changes, changed exchange tables, resized stacks and avoiding duplicate lookups. The rebuilt Windows diagnostic DLL matched the deployed test binary.

On SPT 5.0.1 e29211, EFT 1.3.5.1.48982, use the Stage 5 disposable profile. The diagnostic build recognizes an empty file named `customSortConfig.json.test-no-rates` beside the rules to withhold foreign conversions. This switch is absent from Release. Verify persisted inventory using [Compare-Stage1Inventory.ps1](../tools/Compare-Stage1Inventory.ps1).

1. With only Value enabled, missing USD conversion canceled both the normal sort and quick Value. One warning per request, zero submissions, all 438 records unchanged on autosave.
2. F12 in the main menu showed Sample. F12 with the stash loaded captured 194 items before opening the quick menu. Removing the marker updated the open preview from unavailable to priced without replaying either action. During the initial fixture run Compare explained that Weight decided after skipping Value.
3. Normal sorting with Value off submitted one merge, one fold and one placement. All 437 resulting records matched Stage 5. Saving a reversed ContainerSize rule matched both Stage 5 output files and both expected backup hashes.
4. With rates withheld again and reverse placement enabled, Value followed by descending Weight moved 191 records. The result matched both the Stage 5 Weight save and the subsequent Stage 6 quick Weight save exactly.
5. Restoring rates and running quick Value priced 182 of 191 movable items above zero. It moved 190 items and matched Stage 5 exactly. One diagnostic sample measured 9.139 ms and 367,344 bytes in preflight plus 0.620 ms and 37,512 bytes in key extraction. Stage 5 combined pricing with key extraction. Different warmup histories prevent drawing a live speedup conclusion.
6. Simulated interruption after publishing the backups and CFG restored all four previous generations byte for byte before patch activation. The journal cleared.
7. With ten reserved rows, folding and combining disabled, five fits failed in 309 placement calls. Local rejection submitted nothing. All 607 records matched the pre-sort autosave and the Stage 5 rejected save. Unequip subsequently moved only the headset into stash cell (0, 0). This checked native free-space placement. Direct dragging remains unverified.
8. Restored the six original files, including the development profile and UIFixes settings, with matching hashes. The temporary marker, journal and JSON backup were absent. All 438 inventory records matched after the server restarted on port 6969.
