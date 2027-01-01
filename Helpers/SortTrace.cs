#if SMH_DIAGNOSTICS
#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using StashManagementHelper.Helpers;
using EFT.InventoryLogic;
using GameTask = Il2CppSystem.Threading.Tasks.Task<Comfort.Common.IResult>;

namespace StashManagementHelper;

// Diagnostic build only. Never wait for, cancel or resubmit an observed task.
internal static class SortTrace
{
    private static long sequence;
    private static int mainThread;
    internal static void Initialize()
    {
        mainThread = Environment.CurrentManagedThreadId;
        Event($"diagnostic build frequency={Stopwatch.Frequency}");
    }
    [ThreadStatic] private static Call? current;
    private sealed class Call(long id, Call? parent)
    {
        internal readonly long Id = id;
        internal readonly Call? Parent = parent;
        internal readonly long Start = Stopwatch.GetTimestamp();
        internal int Placements;
        internal long PlacementTicks;
    }

    private static long CallId => current?.Id ?? 0;
    internal static void Event(string detail) => Write(CallId, detail);

    internal static void Merged(Item source, Item target)
    {
        // A consumed source wrapper may already be invalid.
        try { Event($"merge.accepted source={source.StackObjectsCount} target={target.StackObjectsCount}"); }
        catch (Exception) { Event("merge.accepted counts-unavailable"); }
    }

    private static void Write(long call, string detail)
    {
        try
        {
            ItemManager.Logger.LogInfo($"[SMH trace] t={Stopwatch.GetTimestamp()} thread={Environment.CurrentManagedThreadId} sort={call} {detail}");
        }
        catch (Exception) { /* A logging failure must never change a patch result. */ }
    }

    internal static void Begin(bool simulate, bool runOriginal, bool sorting)
    {
        current = new Call(Interlocked.Increment(ref sequence), current);
        Event($"Sort.begin parent={current.Parent?.Id ?? 0} simulate={simulate} runOriginal={runOriginal} sorting={sorting}");
    }

    internal static void End(Exception? error, bool sorting)
    {
        if (current is not { } call) return;
        current = call.Parent;
        Write(call.Id, $"Sort.end error={error?.GetType().Name ?? "none"} sorting={sorting} placements={call.Placements} placementTicks={call.PlacementTicks} elapsedTicks={Stopwatch.GetTimestamp() - call.Start}");
    }

    internal readonly struct Phase(string name) : IDisposable
    {
        private readonly long start = Stopwatch.GetTimestamp();
        private readonly long bytes = GC.GetAllocatedBytesForCurrentThread();

        public void Dispose()
        {
            var elapsed = Stopwatch.GetTimestamp() - start;
            if (name == "FindFreeSpace" && current is { } call)
            {
                call.Placements++;
                call.PlacementTicks += elapsed;
                if (call.Placements == 1) Event("FindFreeSpace.first");
                return;
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
            Event($"{name} ticks={elapsed} bytes={allocated}");
        }
    }

    private readonly record struct Pending(long Sort, long Op, long Start, GameTask Task);
    private static readonly List<Pending> pending = new(32);

    internal static long Submitting()
    {
        long op = Interlocked.Increment(ref sequence);
        Event($"op={op} submit");
        return op;
    }

    internal static void Observe(long op, long start, GameTask task, bool complete)
    {
        var entry = new Pending(CallId, op, start, task);
        if (complete) { Completed(entry); return; }
        if (Environment.CurrentManagedThreadId != mainThread)
        {
            Event($"op={op} pending off-thread");
            return;
        }
        if (pending.Count == pending.Capacity)
        {
            Event($"op={op} pending observer-full");
            return;
        }
        pending.Add(entry);
        Event($"op={op} pending");
    }

    // Only the Unity driver polls incomplete tasks. Drop references after 30 seconds.
    internal static void Poll()
    {
        for (int i = pending.Count - 1; i >= 0; i--)
            if (Completed(pending[i])) pending.RemoveAt(i);
    }

    private static bool Completed(Pending entry)
    {
        string state;
        try
        {
            var task = entry.Task;
            if (!task.IsCompleted)
            {
                if (Stopwatch.GetElapsedTime(entry.Start).TotalSeconds < 30) return false;
                state = "observation-expired";
            }
            else if (task.IsCanceled) state = "canceled";
            else if (task.IsFaulted) state = "faulted";
            else
            {
                var result = task.Result;
                state = result == null ? "null-result" : result.Failed ? "rejected" : "success";
            }
        }
        catch (Exception) { state = "observation-failed"; }
        Write(entry.Sort, $"op={entry.Op} {state} observedTicks={Stopwatch.GetTimestamp() - entry.Start}");
        return true;
    }
}
#endif
