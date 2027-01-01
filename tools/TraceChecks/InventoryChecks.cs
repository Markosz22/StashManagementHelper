#nullable enable
using System;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using SPTushonka.Reflection.Utils;
using StashManagementHelper.Configuration;
using StashManagementHelper.Helpers;
using StashManagementHelper.Patches;
using GameTask = Il2CppSystem.Threading.Tasks.Task<Comfort.Common.IResult>;

static class InventoryChecks
{
    static void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException(detail);
    }

    public static void Run()
    {
        var target = new Item { StackObjectsCount = 60 };
        var source = new Item { StackObjectsCount = 15 };
        var rifle = new Item { Foldable = new() };
        var panel = new GridSortPanel();
        var controller = panel._controller;
        var grid = new Grid();
        panel._item.Grids = [grid, new Grid { Pointer = 2, Items = [new() { StackObjectsCount = 2 }] }];
        Item[] fixture = [target, rifle,
            new() { StackObjectsCount = 8, PinLockState = EItemPinLockState.Pinned },
            new() { StackObjectsCount = 7, PinLockState = EItemPinLockState.Locked },
            new() { StackObjectsCount = 5, Origin = true },
            new() { StackObjectsCount = 4, Origin = null },
            new() { StackObjectsCount = 3, SpawnedInSession = true },
            new() { StackObjectsCount = 6, LockedContent = true },
            new() { StackObjectsCount = 9, Owner = new() { Pointer = 2 } }];
        grid.Items = [.. fixture, source];
        bool run = true, skip = false;
        SortPatch.SortItem(panel._item, true, ref run, out var outer);
        Check(Settings.Sorting && !outer, "Simulation ranking scope");
        SortPatch.SortItem(panel._item, false, ref skip, out var inner);
        Check(!Settings.Sorting && inner, "Veto leaked outer state");
        SortPatch.Restore(new Exception(), inner);
        Check(Settings.Sorting, "Nested cleanup lost outer state");
        SortPatch.Restore(null!, outer);
        Check(!Settings.Sorting && controller.Calls.Count == 0 && !SortCommand.Busy, "Simulation submitted work");
        void Begin(GameTask? task)
        {
            ClientAppUtils.Session++;
            controller.Calls.Clear();
            controller.Reply = task;
            SortCommand.Start(panel, "Weight");
            SortCommand.Tick();
        }

        ItemManipulator.Reject = true;
        Begin(new());
        Check(!SortCommand.Busy && controller.Calls.Count == 0, "Local rejection");
        ItemManipulator.Reject = false;
        foreach (var reply in new GameTask?[] { null, new() { IsCompleted = true },
            new() { IsCompleted = true, IsFaulted = true },
            new() { IsCompleted = true, IsCanceled = true },
            new() { IsCompleted = true, Value = new(true) },
            new() { IsCompleted = true, Value = new(false) } })
        {
            Begin(reply);
            SortCommand.Tick();
            Check(!SortCommand.Busy && controller.Calls.Count == 1, "Failed or unchanged result advanced");
        }
        SortCommand.Start(panel, null!);
        Check(!SortCommand.Busy, "Unreconciled session reused");

        foreach (var reason in new[] { "panel", "session", "rejection", "owner", "lock" })
        {
            var task = new GameTask();
            Begin(task);
            if (reason == "panel") panel.isActiveAndEnabled = false;
            if (reason == "session") ClientAppUtils.Session++;
            SortCommand.Tick();
            panel.isActiveAndEnabled = true;
            if (reason == "owner") target.Owner.Pointer++;
            if (reason == "lock") target.PinLockState = EItemPinLockState.Locked;
            task.IsCompleted = true;
            task.Value = new(reason == "rejection");
            grid.Items = fixture;
            target.StackObjectsCount = 75;
            SortCommand.Tick();
            Check(!SortCommand.Busy && controller.Calls.Count == 1, reason);
            target.StackObjectsCount = 60;
            target.Owner.Pointer = 1;
            target.PinLockState = EItemPinLockState.Free;
            grid.Items = [.. fixture, source];
        }

        var pending = new GameTask();
        Begin(pending);
        SortCommand.Start(panel, null!);
        for (int i = 0; i < 10; i++) SortCommand.Tick();
        Check(pending.Reads == 0 && controller.Calls.Count == 1 && controller.Calls[0].Source == source &&
            controller.Calls[0].Target == target, "Pending merge or wrong pair");
        grid.Items = fixture;
        target.StackObjectsCount = 75;
        pending.Value = new(false);
        pending.IsCompleted = true;
        var folding = controller.Reply = new();
        SortCommand.Tick();
        SortCommand.Tick();
        Check(controller.Calls.Count == 2 && controller.Calls[1].Simulate, "Fold not serialized");
        rifle.Foldable!.Folded = true;
        folding.Value = new(false);
        folding.IsCompleted = true;
        controller.Reply = new() { IsCompleted = true, Value = new(false) };
        SortCommand.Tick();
        SortCommand.Tick();
        Check(controller.Calls.Count == 3 && !controller.Calls[2].Simulate &&
            !SortCommand.Busy && !panel.Progress && !Settings.Sorting && Settings.QuickMode == null,
            "Placement repeated or leaked state");
        Console.WriteLine("Passed simulation, veto, nested cleanup, protected stacks, pending, stale, failure and placement checks.");
    }
}
