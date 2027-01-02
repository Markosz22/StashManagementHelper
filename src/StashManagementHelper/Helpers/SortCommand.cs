#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using StashManagementHelper.Patches;
using Diz.LanguageExtensions;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using SPTushonka.Reflection.Utils;
using StashManagementHelper.Configuration;
using GameTask = Il2CppSystem.Threading.Tasks.Task<Comfort.Common.IResult>;

namespace StashManagementHelper.Helpers;

internal enum Outcome { LocalRejection, Pending, Success, Failure, Canceled, Fault, Unknown }

// Single writer on Unity's main thread. No callback captures an item wrapper.
// A fresh grid scan must witness the expected change before another submission.
internal sealed class SortCommand(GridSortPanel panel, CompoundItem container,
    InventoryController controller, nint session, SortMode mode)
{
    private static SortCommand? active;
    private static nint uncertainSession;
    internal static bool Busy => active != null;
    private static nint CurrentSession => ClientAppUtils.GetMainApp()?.GetClientBackEndSession()?.Pointer ?? 0;
    private readonly bool merge = Settings.MergeItems.Value, fold = Settings.FoldItems.Value;
    private GameTask? task;
    private long submitted;
    private bool abandoned, placing;
#if SMH_DIAGNOSTICS
    private bool observedPending;
#endif
    private int steps;
    private SortRequest? request;
    private string? sourceId, targetId;
    private int remaining, expected;
    private nint gridPointer;
    private (string, bool, bool, bool) identity;
    private readonly Dictionary<(string, bool, bool, bool), Item> stacks = [];

    internal static void Start(GridSortPanel panel, SortMode mode)
    {
        if (Busy || panel == null || !panel.isActiveAndEnabled || panel._inProgress || panel._item == null || panel._controller == null) return;
        var current = CurrentSession;
        if (current == 0 || current == uncertainSession)
        {
            ItemManager.Logger.LogError("Reload the profile before sorting. Inventory state is uncertain.");
            return;
        }
        active = new(panel, panel._item, panel._controller, current, mode);
        try { panel.ChangeProgress(true); }
        catch (Exception e) { active.Stop(Outcome.LocalRejection, e); }
    }

    private bool Valid() => session != 0 && CurrentSession == session && panel != null &&
        panel.isActiveAndEnabled && panel._item?.Pointer == container.Pointer &&
        panel._controller?.Pointer == controller.Pointer && container.Owner?.Pointer == controller.Pointer;

    internal static void Tick()
    {
        if (active is not { } command) return;
        try { command.Advance(); }
        catch (Exception e) { command.Stop(Outcome.Unknown, e); }
    }

    internal static Outcome Inspect(GameTask? pending)
    {
        if (pending == null) return Outcome.Unknown;
        if (!pending.IsCompleted) return Outcome.Pending;
        if (pending.IsCanceled) return Outcome.Canceled;
        if (pending.IsFaulted)
        {
            _ = pending.Exception;
            return Outcome.Fault;
        }
        var result = pending.Result;
        return result == null ? Outcome.Unknown : result.Failed ? Outcome.Failure : Outcome.Success;
    }

    private void Advance()
    {
        if (session != CurrentSession) { Stop(Outcome.Canceled); return; }
        if (!abandoned && !Valid()) abandoned = true;
        if (task != null)
        {
            var result = Inspect(task);
#if SMH_DIAGNOSTICS
            if (result != Outcome.Pending || !observedPending)
                SortTrace.Event($"transaction {result} ticks={Stopwatch.GetTimestamp() - submitted}");
            observedPending = result == Outcome.Pending;
#endif
            if (result == Outcome.Pending)
            {
                if (!abandoned && Stopwatch.GetElapsedTime(submitted).TotalSeconds >= 30)
                {
                    abandoned = true;
                    ItemManager.Logger.LogError("Sort timed out. Waiting for settlement or a new session.");
                }
                return;
            }
            if (result == Outcome.Canceled) uncertainSession = session;
            task = null;
            if (result != Outcome.Success || placing) { Stop(result); return; }
            if (!abandoned && !Confirmed()) { Stop(Outcome.Unknown); return; }
            if (!abandoned) request?.Invalidate(sourceId, targetId!);
        }
        if (abandoned || ++steps > 4096) { Stop(Outcome.Canceled); return; }
        if (steps == 1)
        {
            try { request = SortRequest.Prepare(container, mode); }
            catch (Exception ex) { Stop(Outcome.LocalRejection, ex); return; }
            if (request is { Blocked: true }) { Stop(Outcome.LocalRejection, warned: true); return; }
        }
        if (merge && TryMerge()) return;
        if (fold && TryFold()) return;

        placing = true;
#if SMH_DIAGNOSTICS
        SortTrace.Event($"panel placement mode={mode}");
#endif
        var operation = SortScope.Place(container, controller, mode, request);
        if (request is { Blocked: true }) { Stop(Outcome.LocalRejection, warned: true); return; }
        Submit(operation);
    }

    private bool Eligible(Item item) =>
        item.Owner?.Pointer == controller.Pointer && ItemManager.IsFreeToManipulate(item);

    private static (string, bool, bool, bool) Identity(Item item, bool origin) =>
        (item.StringTemplateId, item.SpawnedInSession, item.MarkedAsSpawnedInSession,
            origin);

    private bool TryMerge()
    {
        foreach (var grid in container.Grids)
        {
            stacks.Clear();
            foreach (var item in grid.Items)
            {
                var count = item.StackObjectsCount;
                if (count <= 0 || count >= item.StackMaxSize || !Eligible(item)) continue;
                if (StackOriginPatch.Read(item) is not bool origin)
                {
#if SMH_DIAGNOSTICS
                    SortTrace.Event($"unknown origin count={count}");
#endif
                    continue;
                }
                identity = Identity(item, origin);
#if SMH_DIAGNOSTICS
                SortTrace.Event($"partial count={count} fir={identity.Item2}/{identity.Item3}/{identity.Item4}");
#endif
                if (stacks.TryAdd(identity, item)) continue;
                var other = stacks[identity];
                // Keep EFT grid order. The first compatible stack wins equal counts.
                int otherCount = other.StackObjectsCount;
                var (source, target) = count <= otherCount ? (item, other) : (other, item);
                int sourceCount = Math.Min(count, otherCount), targetCount = Math.Max(count, otherCount);
                sourceId = source.Id;
                targetId = target.Id;
                gridPointer = grid.Pointer;
                var amount = Math.Min(sourceCount, target.StackMaxSize - targetCount);
                remaining = sourceCount - amount;
                expected = targetCount + amount;
                stacks.Clear();
                if (sourceId == targetId || amount <= 0) Stop(Outcome.LocalRejection);
                else Submit(ItemManipulator.TransferOrMerge(source, target, controller, true));
                return true;
            }
        }
        stacks.Clear();
        return false;
    }

    private bool TryFold()
    {
        foreach (var grid in container.Grids)
        foreach (var item in grid.Items)
        {
            if (!Eligible(item) || !ItemManager.TryGetFoldCandidate(item, out var component)) continue;
            gridPointer = grid.Pointer;
            sourceId = null;
            targetId = item.Id;
            expected = item.StackObjectsCount;
            identity = Identity(item, StackOriginPatch.Read(item) ?? false);
            Submit(ItemManipulator.Fold(component, true, true));
            return true;
        }
        return false;
    }

    private bool Confirmed()
    {
        bool targetFound = false, sourceFound = false;
        foreach (var grid in container.Grids)
        foreach (var item in grid.Items)
        {
            var id = item.Id;
            if (id != targetId && id != sourceId) continue;
            var origin = StackOriginPatch.Read(item);
            if (sourceId != null && origin == null) return false;
            if (grid.Pointer != gridPointer || !Eligible(item) || Identity(item, origin ?? false) != identity) return false;
            if (id == targetId)
            {
                if (targetFound || item.StackObjectsCount != expected) return false;
                if (sourceId == null && (!ItemManipulator.CanFold(item, out var component) ||
                    component == null || !component.Folded)) return false;
                targetFound = true;
            }
            else
            {
                if (sourceFound || remaining <= 0 || item.StackObjectsCount != remaining) return false;
                sourceFound = true;
            }
        }
        return targetFound && (sourceId == null || sourceFound == (remaining > 0));
    }

    private void Submit(OperationResult operation)
    {
        if (operation.Failed) { Stop(Outcome.LocalRejection); return; }
        submitted = Stopwatch.GetTimestamp();
#if SMH_DIAGNOSTICS
        SortTrace.Event(placing ? "submit placement" : sourceId == null ? "submit fold" : $"submit merge expected={expected}");
#endif
        task = controller.TryRunNetworkTransaction(operation);
        if (task == null) Stop(Outcome.Unknown);
    }

    private void Stop(Outcome result, Exception? error = null, bool warned = false)
    {
#if SMH_DIAGNOSTICS
        SortTrace.Event($"panel end result={result} placing={placing}");
#endif
        if (result is Outcome.Unknown or Outcome.Fault || (result == Outcome.Canceled && task != null)) uncertainSession = session;
        if (!warned && result != Outcome.Success)
            ItemManager.Logger.LogError($"Sort stopped ({result}). Check inventory before sorting again. {error}");
        try
        {
            if (panel != null && panel._item?.Pointer == container.Pointer) panel.ChangeProgress(false);
        }
        catch (Exception e) { ItemManager.Logger.LogError(e.ToString()); }
        finally { active = null; }
    }
}
