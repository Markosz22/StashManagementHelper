#nullable enable
using System;
using System.Reflection;
using StashManagementHelper.SortingStrategy;
using Items = Il2CppSystem.Collections.Generic.List<EFT.InventoryLogic.Item>;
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

    private delegate void Rank(ref Items list, ref bool run);
    private static void CheckRanking(GridSortPanel panel)
    {
        var rank = typeof(ItemListSortPatch).GetMethod("PatchPostfix", BindingFlags.NonPublic |
            BindingFlags.Static)!.CreateDelegate<Rank>();
        var original = new Items { new(), new() };
        var result = original;
        bool run = true, skip = false;
        rank(ref result, ref run);
        Check(result == original, "Unrelated list changed");
        using (new SortScope(panel._item, panel._controller, false, true))
        {
            rank(ref result, ref skip);
            Check(result == original, "Vetoed list changed");
            Ranking.Fail = true;
            rank(ref result, ref run);
            Ranking.Fail = false;
            Check(result == original, "Extraction failure lost original");
            original[0].Owner.OwnerType = EOwnerType.Trader;
            Settings.SortTraders = new(true);
            rank(ref result, ref run);
            Check(result == original, "Nested trader inherited scope");
        }
        rank(ref result, ref run);
        Check(result != original, "Standalone trader ignored opt-in");
        Settings.SortTraders = new(false);
    }

    public static void Run()
    {
        var target = new Item { StackObjectsCount = 60 };
        var source = new Item { StackObjectsCount = 15 };
        var rifle = new Item { Foldable = new() };
        var panel = new GridSortPanel();
        var controller = panel._controller;
        CheckRanking(panel);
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
        SortPatch.SortItem(panel._item, controller, true, ref run, out var outer);
        Check(SortScope.Active && SortScope.Mode == SortMode.Normal, "Simulation ranking scope");
        SortPatch.SortItem(panel._item, controller, false, ref skip, out var inner);
        Check(!SortScope.Active && SortScope.Inside, "Veto leaked outer state");
        SortPatch.Restore(new Exception(), inner);
        Check(SortScope.Active, "Nested cleanup lost outer state");
        SortPatch.Restore(null!, outer);
        Check(!SortScope.Active && controller.Calls.Count == 0 && !SortCommand.Busy, "Simulation submitted work");
        SortPatch.Restore(null, outer);
        Check(!SortScope.Inside, "Repeated finalizer");
        var nested = new CompoundItem { Parents = [panel._item] };
        ItemManipulator.DuringSort = () =>
        {
            bool yes = true;
            SortPatch.SortItem(panel._item, controller, false, ref yes, out var first);
            Check(SortScope.Mode == SortMode.Weight && SortScope.Owns(grid), "Quick scope missing");
            SortPatch.SortItem(nested, controller, false, ref yes, out var second);
            Check(SortScope.Active && SortScope.Mode == SortMode.Normal && !SortScope.Owns(grid),
                "Nested request inherited quick order or stash placement");
            SortPatch.Restore(null, second);
            SortPatch.Restore(null, second);
            Check(SortScope.Mode == SortMode.Weight, "Outer mode lost");
            SortPatch.Restore(new InvalidOperationException(), first);
        };
        SortScope.Place(panel._item, controller, SortMode.Weight);
        ItemManipulator.DuringSort = () => throw new InvalidOperationException("test");
        try { SortScope.Place(panel._item, controller, SortMode.Value); }
        catch (InvalidOperationException e) when (e.Message == "test") { }
        ItemManipulator.DuringSort = null;
        SortScope.Place(panel._item, controller, SortMode.Weight);
        using (new SortScope(panel._item, controller, false, true))
            Check(SortScope.Mode == SortMode.Normal, "Throw or no-sort leaked mode");
        using (new SortScope(new CompoundItem(), controller, false, true))
            Check(!SortScope.Active, "Outside container opted in");
        using (new SortScope(new Stash { Owner = new() { OwnerType = EOwnerType.Trader } }, controller, false, true))
            Check(!SortScope.Active, "Trader inherited stash ranking");
        panel._inProgress = true;
        SortCommand.Start(panel, SortMode.Weight);
        Check(!SortCommand.Busy, "Busy panel accepted");
        panel._inProgress = false;

        PricingChecks.Run(panel);
        foreach (var mode in new[] { SortMode.Value, SortMode.Normal })
        {
            SortCommand.Start(panel, mode);
            SortCommand.Tick();
            Check(!SortCommand.Busy && !panel.Progress && controller.Calls.Count == 0,
                "Missing price allowed preparation or placement");
        }
        SortingStrategy.Normal = [];

        void Begin(GameTask? task)
        {
            ClientAppUtils.Session++;
            controller.Calls.Clear();
            controller.Reply = task;
            SortCommand.Start(panel, SortMode.Weight);
            SortCommand.Tick();
        }

        foreach (var second in new[] { 2, 3 })
        {
            var a = new Item { StackObjectsCount = 2 };
            var b = new Item { StackObjectsCount = second };
            grid.Items = [a, b, new() { StackObjectsCount = 7 }];
            Begin(new() { IsCompleted = true, Value = new(false) });
            Check(controller.Calls.Count == 1 && controller.Calls[0].Target == (second == 2 ? a : b)
                && controller.Calls[0].Source == (second == 2 ? b : a), "Changed first pair or tie survivor");
            SortCommand.Tick();
        }
        grid.Items = [.. fixture, source];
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
        SortCommand.Start(panel, SortMode.Normal);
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
        SortCommand.Start(panel, SortMode.Normal);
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
            !SortCommand.Busy && !panel.Progress && !SortScope.Active && SortScope.Mode == SortMode.Normal,
            "Placement repeated or leaked state");
        Console.WriteLine("Passed simulation, veto, nested cleanup, protected stacks, pending, stale, failure and placement checks.");
    }
}
