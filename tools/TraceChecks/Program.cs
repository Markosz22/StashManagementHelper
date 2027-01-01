#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using StashManagementHelper;
using StashManagementHelper.Helpers;
using GameTask = Il2CppSystem.Threading.Tasks.Task<Comfort.Common.IResult>;

// Detached observer checks. No EFT or Unity binaries are loaded.
static void Once(string fragment)
{
    if (ItemManager.Logger.Messages.Count(m => m.Contains(fragment, StringComparison.Ordinal)) != 1)
        throw new InvalidOperationException(fragment);
}

ItemManager.Logger = new();
SortTrace.Initialize();
SortTrace.Begin(true, true, false);
SortTrace.Begin(false, false, true);
SortTrace.End(new InvalidOperationException(), true);
Once("sort=2 Sort.begin parent=1");
Once("sort=2 Sort.end error=InvalidOperationException");
using (new SortTrace.Phase("FindFreeSpace")) { }
var task = new GameTask();
var op = SortTrace.Submitting();
SortTrace.Observe(op, Stopwatch.GetTimestamp(), task, false);
SortTrace.End(null, false);
Once("sort=1 Sort.end error=none sorting=False placements=1");
SortTrace.Poll();
if (task.Reads != 0) throw new Exception("Read an incomplete task");
task.IsCompleted = true;
task.Value = new(false);
SortTrace.Poll();
SortTrace.Poll();
Once($"sort=1 op={op} success");

foreach (string status in new[] { "faulted", "canceled", "rejected", "null-result", "observation-expired" })
{
    var expired = status == "observation-expired";
    var sample = new GameTask
    {
        IsCompleted = !expired, IsCanceled = status == "canceled", IsFaulted = status == "faulted",
        Value = status == "rejected" ? new(true) : null
    };
    op = SortTrace.Submitting();
    SortTrace.Observe(op, Stopwatch.GetTimestamp() - 31 * Stopwatch.Frequency, sample, !expired);
    SortTrace.Poll();
    Once($"op={op} {status}");
    if ((expired || sample.IsCanceled || sample.IsFaulted) && sample.Reads != 0)
        throw new Exception("Read an unavailable result");
}
Console.WriteLine("Passed nested trace, placement and transaction observer checks.");

InventoryChecks.Run();

namespace Comfort.Common { public sealed record IResult(bool Failed, string Error = "test"); }
namespace Il2CppSystem.Threading.Tasks
{
    public sealed class Task<T>
    {
        public bool IsCompleted, IsCanceled, IsFaulted;
        public Exception? Exception;
        public T? Value;
        public int Reads;
        public T? Result { get { Reads++; return Value; } }
    }
}
