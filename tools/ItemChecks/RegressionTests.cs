using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp;
using StashManagementHelper.SortingStrategy;
using StashManagementHelper.Preview;
using StashManagementHelper.Editor;
using static StashManagementHelper.SortingStrategy.ItemTypes;

namespace ItemChecks;

internal static class RegressionTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    public static void Run(string[] categories)
    {
        Check(DefaultOrder.Length == categories.Length &&
              DefaultOrder.Select(t => t.ToString()).ToHashSet().SetEquals(categories),
            "Default order must include each matcher category exactly once.");
        CoverageChanges();
        Sorting();
        PlacementChecks();
        Preview();
        InteractivePreview();
        PointerAndPrices();
        var directory = Directory.CreateTempSubdirectory("ItemChecks-");
        try
        {
            Configuration(directory.FullName);
            Conflicts(directory.FullName);
            Editing(directory.FullName);
            Recovery(directory.FullName);
            ExternalSettings(directory.FullName);
            BackpackPriority(directory.FullName);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
        Console.WriteLine("Passed coverage, sorting, preview, configuration and editor regression tests.");
    }

    private static void PlacementChecks()
    {
        int[] full = new int[12];
        var search = new Placement(full, 4, 3, 0, false, false);
        Check(search.Find(2, 1) == null, "Full grid accepted an item.");
        Check(search.Find(2, 1, new(1, 0, true)) == new Cell(1, 0, true), "Rotated self mask failed.");
        int[] adjacent = [1, 0, 0, 1, 0, 0, 0, 0];
        Check(new Placement(adjacent, 4, 2, 0, false, false).Find(2, 1, new(1, 0, false)) ==
            new Cell(0, 0, false), "Failed to span free and self cells.");
        Check(new Placement(full, 4, 3, 1, false, false, true).Find(2, 1) == new Cell(4, 1, false) &&
            new Placement(full, 4, 3, 1, false, false, false, true).Find(2, 1) == new Cell(0, 3, false) &&
            new Placement(full, 4, 3, 1, true, false, false, true).Find(2, 1) == null,
            "Stretch entered reserved rows.");
        try { search.Find(1, 1, new(4, 0, false)); throw new Exception("Invalid footprint accepted."); }
        catch (ArgumentException) { }
        Check(full.All(x => x == 0) && adjacent.SequenceEqual(new[] {1,0,0,1,0,0,0,0}),
            "Search mutated the input buffer.");
    }

    private static void PointerAndPrices()
    {
        foreach (var y in new[] { 3, 567 })
        {
            var drag = new RowDrag(20, y);
            Check(!drag.Started(20, y) && !drag.Started(22, y + 2), "Click or jitter started edge scrolling.");
            Check(drag.Started(20, y + 6) && drag.Started(20, y), "Real drag did not stay active.");
        }

        var source = PreviewSource.Sample(false, true, 0) with { PricesAvailable = false };
        var sample = PreviewSource.Sample(false, true, 0);
        Check(ReferenceEquals(PreviewSource.AfterRefresh(sample, sample, null), sample) &&
            ReferenceEquals(PreviewSource.AfterRefresh(sample, sample, source), sample),
            "Stash retry replaced the active sample during comparison.");
        Check(ReferenceEquals(PreviewSource.AfterRefresh(null, sample, source), source) &&
            ReferenceEquals(PreviewSource.AfterRefresh(source, sample, null), sample),
            "Initial stash or fallback selection failed.");
        int calls = 0;
        var prices = new PreviewPrices(id => { calls++; return id == source.Items[0].Id ? 500 : 100; });
        var rules = Rules.Defaults;
        var byValue = rules with { Priority = [new("Value", SortOptions.Enabled | SortOptions.Descending)] };
        Check(ReferenceEquals(prices.ForRules(source, rules), source) && calls == 0, "Default preview fetched prices.");
        Check(prices.Price(source.Items[0].Id) == 500 && prices.Price(source.Items[0].Id) == 500 && calls == 1,
            "Inspector did not cache the requested item.");
        var priced = prices.ForRules(source, byValue);
        Check(priced.PricesAvailable && priced.Evaluate(byValue).After!.Items[0].Id == source.Items[0].Id &&
            calls == source.Items.Length, "Trader sort did not reuse the inspector price.");
        Check(ReferenceEquals(prices.ForRules(prices.ForRules(priced, rules), byValue), priced) &&
            calls == source.Items.Length, "Toggling value repriced the same stash.");
        var missing = new PreviewPrices(id => id == source.Items[1].Id ? null : 100);
        Check(ReferenceEquals(missing.ForRules(source, byValue), source), "Partial prices leaked into ranking.");
    }

    private static void Conflicts(string dir)
    {
        const string json = """{"sortOrder":["Weight"],"itemTypeOrder":["Ammo"]}""";
        foreach (var scenario in new[] { "success", "failure", "delete" })
        {
            var cfg = Path.Combine(dir, scenario + ".cfg");
            var path = cfg + ".json";
            File.WriteAllText(cfg, "original");
            File.WriteAllText(path, json);
            var files = new RuleFiles(new SortConfiguration(path).ReadSnapshot(_ => {}), cfg);
            try
            {
                files.Commit(Rules.Defaults, () =>
                {
                    if (scenario == "delete") File.Delete(cfg);
                    else File.WriteAllText(cfg, "foreign");
                    if (scenario == "failure") throw new IOException("injected");
                    return "staged"u8.ToArray();
                }, () => {});
                throw new Exception("Accepted a foreign CFG on " + scenario);
            }
            catch (IOException) { }
            Check((scenario == "delete" ? !File.Exists(cfg) : File.ReadAllText(cfg) == "foreign") &&
                  File.ReadAllText(path) == json, "Lost external edit on " + scenario);
        }
    }

    private static void Recovery(string dir)
    {
        var path = Path.Combine(dir, "crash.json");
        var cfg = path + ".cfg";
        var journal = RuleFiles.Journal(path);
        byte[] old = [1], staged = [2];
        RuleFiles.Generation[] changes = [new(null, old), new(null, old), new(old, staged), new(old, staged)];
        void Interrupt()
        {
            File.WriteAllBytes(path, old);
            File.WriteAllBytes(cfg, staged);
            File.WriteAllBytes(path + ".editor.bak", old);
            File.WriteAllBytes(cfg + ".editor.bak", old);
            File.WriteAllBytes(journal, JsonSerializer.SerializeToUtf8Bytes(changes));
        }
        void Blocked()
        {
            try { RuleFiles.Recover(path, cfg); throw new Exception("Recovery ignored conflict."); }
            catch (IOException) { Check(File.Exists(journal), "Lost recovery data."); }
        }
        Interrupt();
        using (File.Open(cfg, FileMode.Open, FileAccess.Read, FileShare.None)) Blocked();
        Check(RuleFiles.Recover(path, cfg) && File.ReadAllBytes(cfg).SequenceEqual(old) &&
            !File.Exists(journal) && !File.Exists(cfg + ".editor.bak"), "Rollback retry failed.");
        Interrupt();
        File.WriteAllBytes(cfg, [3]);
        Blocked();
        Check(File.ReadAllBytes(cfg)[0] == 3, "Foreign generation overwritten.");
        File.Delete(cfg);
        Blocked();
        Check(!File.Exists(cfg), "External deletion reverted.");
        Interrupt();
        File.WriteAllBytes(path, staged);
        Check(RuleFiles.Recover(path, cfg) && File.ReadAllBytes(cfg).SequenceEqual(staged) &&
            !File.Exists(journal), "Completed pair rolled back.");
    }

    private static void ExternalSettings(string dir)
    {
        var cfg = Path.Combine(dir, "external.cfg");
        var config = new BepInEx.Configuration.ConfigFile(cfg, false);
        var fold = config.Bind("Options", "Fold items", true, "Unrelated option");
        var weight = config.Bind("Rules", "Weight", false, "Editor option");
        config.Save();
        var sync = new ConfigSync(config);
        var snapshot = new SortConfiguration(Path.Combine(dir, "external.json")).ReadSnapshot(_ => {});
        var files = new RuleFiles(snapshot, cfg);
        var external = File.ReadAllText(cfg).Replace("Fold items = true", "Fold items = false");
        File.WriteAllText(cfg, external);
        try
        {
            files.Commit(Rules.Defaults, () => ConfigSync.Stage(config, files.ConfigBytes), () => {});
            throw new Exception("Stale session accepted an external edit.");
        }
        catch (IOException) { }
        var reopened = new RuleFiles(snapshot, cfg);
        sync.Refresh(reopened.ConfigBytes);
        Check(!fold.Value && config.SaveOnConfigSet && File.ReadAllText(cfg) == external,
            "Reopen did not load external values without writing.");
        config.SaveOnConfigSet = false;
        weight.Value = true;
        sync.Refresh(reopened.ConfigBytes);
        Check(weight.Value, "Reopen discarded unsaved manager settings.");
        sync.Accept(reopened.Commit(Rules.Defaults, () => ConfigSync.Stage(config, reopened.ConfigBytes), () => {}));
        sync.Refresh(File.ReadAllBytes(cfg));
        var saved = File.ReadAllText(cfg);
        File.Delete(cfg);
        try { sync.Refresh(null); throw new Exception("Reopened deleted settings."); }
        catch (IOException) { }
        Check(saved.Contains("Fold items = false") && saved.Contains("Weight = true"), "Save reverted an unrelated setting.");
    }

    private static void InteractivePreview()
    {
        foreach (var range in new[] { new ScrollRange(72,12.25f,528),new ScrollRange(31,15,570),
                     new ScrollRange(32,12,516),new ScrollRange(1000,9,360),new ScrollRange(5,5,200) })
        {
            Check(range.Row(-1)==0 && range.Row(range.Track)==range.Limit, "Scrollbar endpoint mismatch.");
            for (float row=0; row<range.Limit; row+=.5f)
                Check(Math.Abs(range.Row(range.Top(row))-row)<.001f, "Scrollbar lost position.");
            Check(range.Reveal(0,1,2)==0 && range.Reveal(0,(int)range.Total-2,2)==range.Limit,
                "Visible selection jumped or bottom item hidden.");
        }
        var source = PreviewSource.Sample(true, true, 3);
        var original = source.Items.ToArray();
        Check(original.Select(source.CategoryOf).Distinct().Count() == DefaultOrder.Length &&
              original.All(p => p.Position != null), "Incomplete sample stash.");
        var rules = Rules.Defaults with { Priority =
            [new("ItemType",SortOptions.Enabled | SortOptions.Descending),
             new("CellSize",SortOptions.Enabled | SortOptions.Descending)] };
        var view = source.Evaluate(rules);
        var after = view.After!.Items;
        var bag = after.First(p => p.Name == "Day pack");
        var ammo = after.First(p => p.Name == "Rounds");
        Check(after.First() == ammo && view.Decision(bag,ammo) == "ItemType" &&
            after.All(p => p.Position is { Y: < 29 }), "Effective category order or flip was ignored.");
        var size = source.Evaluate(rules.Move(false,0,1));
        Check(size.Decision(bag,ammo) == "CellSize" && size.After!.Items[0].Name == "Hiking pack",
            "Inspector and size priority disagree.");
        var first = rules.Move(true,Array.IndexOf(rules.Categories,ItemType.Backpacks),0);
        Check(source.Evaluate(first).After!.Items[0].Name == "Hiking pack", "Moving backpacks first failed.");
        Check(source.Evaluate(first.Reverse()).After!.Items.Last().Id == bag.Id,
            "Reverse lost the selected backpack.");
        var off = rules.Toggle(0,SortOptions.Enabled).Toggle(1,SortOptions.Enabled);
        Check(source.Evaluate(off).After == null, "Invented a native placement with no active criteria.");
        Check(source.Evaluate(rules with { Mode = SortEnum.Default }).After!.Items.SequenceEqual(after),
            "Inactive custom preview changed.");
        Check(after.Single(p => p.Name=="Gear crate").Key.ContainerSize == -1 &&
            source.Evaluate(rules with { CountCrates=true }).Before.Single(p=>p.Name=="Gear crate").Key.ContainerSize == 35,
            "Capacity draft flag ignored.");
        Check(source.Items.SequenceEqual(original), "Preview changed source data.");
        var stacks = source with { Merge = true, Native = ["a","b"], Items =
            [ammo with { Id = "a", Count = 2, Limit = 10, MergeGroup = "test" },
             ammo with { Id = "b", Count = 7, Limit = 10, MergeGroup = "test" }] };
        var combined = stacks.Evaluate(rules);
        Check(combined.After!.Merged && combined.Survivor("a") is { Id: "b", Count: 9 } &&
              combined.Survivor("b") == null, "Merged stack selection lost.");
        var full = Enumerable.Range(0,720).Select(i=>ammo with { Id = i.ToString(),
            Position = new Cell(i%10,i/10,false) }).ToArray();
        var stress = source with { Layout = new(10,72,0,false,true), Items = full,
            Native = full.Select(p=>p.Id).ToArray() };
        var start = System.Diagnostics.Stopwatch.StartNew();
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0;i<32;i++)
        {
            var simulation = stress.Evaluate(i%2==0 ? first : rules);
            Check(simulation.After!.Items.Last().Position == new Cell(9,71,false), "Full stash lost a cell.");
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Console.WriteLine($"720 items / 32 edits: {start.Elapsed.TotalMilliseconds/32:F2} ms, {allocated/32:N0} allocated bytes per evaluation (no Unity rendering).");
    }

    private static void BackpackPriority(string dir)
    {
        var path = Path.Combine(dir, "backpacks.json");
        var cfg = Path.Combine(dir, "backpacks.cfg");
        var sample = PreviewSource.Sample(false, true, 0);
        foreach (var upgrade in new[] { false, true })
        {
            var snapshot = new SortConfiguration(path).ReadSnapshot(_ => {});
            var rules = Rules.Read(snapshot, SortEnum.Custom, id => id switch
            {
                "CellSize" => SortOptions.Enabled | SortOptions.Descending,
                "ItemType" => upgrade ? SortOptions.Enabled | SortOptions.Descending : SortOptions.Enabled,
                _ => SortOptions.None
            }, false);
            int Index(string id) => Array.FindIndex(rules.Priority, r => r.Id == id);
            rules = rules.Move(false, Index("CellSize"), 0);
            rules = rules.Move(true, Array.IndexOf(rules.Categories, ItemType.Backpacks), rules.Categories.Length - 1);
            var view = sample.Evaluate(rules);
            var pack = view.After!.Items.First(p => p.Name == "Hiking pack");
            var ammo = view.After.Items.First(p => p.Name == "Rounds");
            Check(view.Decision(pack, ammo) == "CellSize", "Category change silently promoted item type.");
            rules = rules.Move(false, Index("ItemType"), 0);
            var expected = sample.Evaluate(rules);
            Check(expected.Decision(pack, ammo) == "ItemType" &&
                expected.After!.Items.TakeLast(2).All(p => p.Key.ItemType == rules.Categories.Length - 1),
                "Item type should put both packs last in the processing order.");
            new RuleFiles(snapshot, cfg).Commit(rules, () => "saved"u8.ToArray(), () => {});
            var reopened = Rules.Read(snapshot.ReadSnapshot(_ => {}), rules.Mode,
                id => rules.Priority.Single(r => r.Id == id).Flags, false);
            Check(reopened.Same(rules) && sample.Evaluate(reopened).After!.Items.SequenceEqual(expected.After!.Items),
                "Saved backpack priority changed after reopening.");
            Check(File.Exists(path + ".editor.bak") == upgrade && File.Exists(cfg + ".editor.bak") == upgrade,
                "Expected backups only when replacing existing settings.");
        }
    }

    private static void Editing(string dir)
    {
        var path = Path.Combine(dir, "editor.json");
        var cfg = Path.Combine(dir, "editor.cfg");
        File.WriteAllText(cfg, "original");
        const string json = """{"sortOrder":["Value","ItemType","Future"],"itemTypeOrder":["Ammo","FutureType","Backpacks"],"extra":42}""";
        File.WriteAllText(path, json);
        foreach (var direction in new[] { SortOptions.Descending, SortOptions.None })
        {
            File.WriteAllText(path, json);
            var snapshot = new SortConfiguration(path).ReadSnapshot(_ => {});
            var saved = Rules.Read(snapshot, SortEnum.Default, _ => direction | SortOptions.Enabled, true);
            var draft = new Draft(saved);
            Check(saved.Priority.Length == 5 && !saved.Priority[2].Enabled, "Omitted rule silently activated.");
            draft.Change(saved.Reverse());
            draft.Change(draft.Current.Reverse());
            Check(!draft.Dirty && draft.Current.Mode == SortEnum.Default, "Reverse twice changed state.");
            draft.Change(saved.Move(true, 1, 4));
            Check(saved.Priority.SequenceEqual(draft.Current.Priority), "Category edit changed priority.");
            draft.Change(draft.Current.Move(false, 1, 0).Toggle(0, SortOptions.Enabled));
            var edited = draft.Current;
            draft.Change(Rules.Defaults);
            draft.Undo();
            Check(draft.Current.Same(edited) && draft.CanRedo, "Reset undo failed.");
            draft.Redo();
            draft.Undo();
            Check(File.ReadAllText(path) == json && File.ReadAllText(cfg) == "original", "Draft leaked to disk.");
            var files = new RuleFiles(snapshot, cfg);
            var oldJson = path + ".editor.bak";
            var oldCfg = cfg + ".editor.bak";
            File.WriteAllText(oldJson, "previous JSON");
            File.WriteAllText(oldCfg, "previous config");
            void CheckBackups() => Check(File.ReadAllText(oldJson) == "previous JSON" &&
                File.ReadAllText(oldCfg) == "previous config", "Failed save overwrote the previous backup pair.");
            // Block only the second backup. The first must roll back before any live write.
            File.SetAttributes(oldCfg, FileAttributes.ReadOnly);
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    try
                    {
                        files.Commit(edited, () => throw new Exception("Wrote settings after a backup failure."), () => {});
                        throw new Exception("Replaced a read-only backup.");
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                    CheckBackups();
                }
            }
            finally { File.SetAttributes(oldCfg, FileAttributes.Normal); }
            var restored = false;
            try
            {
                files.Commit(edited, () => { throw new IOException("test"); },
                    () => restored = true);
            }
            catch (IOException e) when (e.Message == "test") { }
            Check(restored && File.ReadAllText(cfg) == "original" && File.ReadAllText(path) == json,
                "Failed save should restore both settings and disk.");
            CheckBackups();
            File.WriteAllText(cfg, "external");
            try { files.Commit(edited, () => "original"u8.ToArray(), () => {}); throw new Exception("Stale settings overwritten."); }
            catch (IOException) { }
            File.WriteAllText(cfg, "original");
            try
            {
                files.Commit(edited, () =>
                {
                    File.WriteAllText(path, "concurrent edit");
                    return "new"u8.ToArray();
                }, () => {});
                throw new Exception("Stale JSON overwritten.");
            }
            catch (IOException) { }
            Check(File.ReadAllText(path) == "concurrent edit" && File.ReadAllText(cfg) == "original",
                "Concurrent JSON edit lost or BepInEx change was not rolled back.");
            CheckBackups();
            File.WriteAllText(path, json);
            files.Commit(edited, () => "original"u8.ToArray(), () => {});
            var reopened = Rules.Read(snapshot.ReadSnapshot(_ => {}), edited.Mode,
                id => edited.Priority.Single(r => r.Id == id).Flags, true);
            Check(reopened.Same(edited) && File.ReadAllText(path + ".editor.bak") == json &&
                File.ReadAllText(path).Contains("FutureType") && File.ReadAllText(path).Contains("42"),
                "Direction, backup or extension data lost on round-trip.");
        }
    }

    private static void CoverageChanges()
    {
        List<ItemClass> classes = [new("Gear", "Item"), new("Mask", "Gear"), new("GasMask", "Mask")];
        List<Rule> rules = [new("Mask", "Facecovers"), new("Gear", "Armor")];
        string[] categories = ["Armor", "Facecovers"];
        var baseline = new Coverage(classes, rules, categories, new Dictionary<string, string>());
        Check(baseline.Errors.Count == 0 && baseline.Rows["GasMask"].EndsWith("| Facecovers"),
            "A specific match must beat its parent.");

        void Reject(List<ItemClass> changed, List<Rule> matchers, string reason)
        {
            var current = new Coverage(changed, matchers, categories, new Dictionary<string, string>());
            current.Compare(baseline.Rows.Values);
            Check(current.Errors.Any(e => e.StartsWith(reason)), $"Coverage failed to detect {reason}");
        }

        Reject([.. classes, new("NewMask", "Mask")], rules, "+ NewMask");
        Reject([.. classes, new("NewItem", "Item")], rules, "Unmatched");
        Reject(classes[..2], rules, "- GasMask");
        Reject([.. classes[..2], new("GasMask", "Gear")], rules, "+ GasMask");
        Reject(classes, [rules[1], rules[0]], "Unreachable");
        var stale = new Coverage(classes, rules, categories, new Dictionary<string, string> { ["Gone"] = "Old root" });
        Check(stale.Errors.Any(e => e.StartsWith("Stale exclusion")), "Stale exclusion accepted.");
        try
        {
            GameModel.Read(CSharpCompilation.Create("MissingReferences"));
            throw new InvalidOperationException("Missing game assembly accepted.");
        }
        catch (InvalidDataException ex) when (ex.Message.Contains("EFT.InventoryLogic.Item")) { }
    }

    private static void Sorting()
    {
        (string, SortKey)[] items =
        [
            ("unknown", new(-1, -1, 1, 1, 10)),
            ("ammo", new(-1, 0, 1, 2, 20)),
            ("gift", new(-1, 1, 1, 3, 30)),
            ("large unknown", new(-1, -1, 4, 4, 40))
        ];
        void Expect(string expected, params (string, bool)[] criteria)
        {
            var actual = string.Join(", ", SortKey.Order(items, [.. criteria]));
            Check(actual == expected, $"Expected {expected}, got {actual}");
        }

        Expect("ammo, gift, unknown, large unknown", ("ItemType", false));
        Expect("gift, ammo, large unknown, unknown", ("ItemType", true), ("Weight", true));
        Expect("large unknown, gift, ammo, unknown", ("CellSize", true), ("ItemType", true));
        Expect("unknown, ammo, gift, large unknown", ("Value", false));
        Expect("unknown, ammo, gift, large unknown");

        var junk = new SortKey(SortKey.GridCapacity([(14, 14)]), 26, 16, 15, 0);
        var ammo = new SortKey(SortKey.GridCapacity([]), 0, 1, 1, 0);
        Check(junk.ContainerSize == 196 && ammo.ContainerSize == -1, "Junk box and ammo must differ in capacity.");
        items =
        [
            ("ammo", ammo),
            ("junk", junk),
            ("ammo case", new(SortKey.GridCapacity([(7, 7)]), 26, 4, 0, 0)),
            ("pack", new(SortKey.GridCapacity([(4, 5)]), 24, 20, 0, 0)),
            ("rig", new(SortKey.GridCapacity([(2, 2), (1, 2), (0, 0)]), 7, 9, 0, 0))
        ];
        Expect("junk, ammo case, pack, rig, ammo", ("ContainerSize", true));
        Expect("ammo, rig, pack, ammo case, junk", ("ContainerSize", false));
        Check(junk.DecidingRule(ammo, [("ContainerSize", true), ("ItemType", false)]) == "ContainerSize",
            "The inspector incorrectly used category to decide Junk box vs ammo.");

        items =
        [
            ("crate", new(SortKey.Capacity(288, true, false), 1, 15, 0, 0)),
            ("case", new(SortKey.Capacity(64, false, false), 2, 4, 0, 0)),
            ("ammo", new(-1, 0, 1, 0, 0))
        ];
        Expect("case, ammo, crate", ("ContainerSize", true), ("ItemType", false));
        Expect("crate, case, ammo", ("CellSize", true), ("ContainerSize", true));
        items[0] = ("crate", new(SortKey.Capacity(288, true, true), 1, 15, 0, 0));
        Expect("crate, case, ammo", ("ContainerSize", true), ("ItemType", false));
        Expect("ammo, crate, case", ("ItemType", false));
        Check(SortKey.Capacity(null, true, true) == -1, "Missing capacity must stay absent.");
    }

    private static void Preview()
    {
        Piece bag = new("bag", "Backpack", new(-1, 23, 6, 1, 1), 3, 2, new(0, 0, false));
        Piece ammo = new("ammo", "<ammo>", new(-1, 0, 1, 2, 1), 1, 1, new(3, 0, false));
        Layout grid = new(4, 4, 0, false, false);
        List<(string, bool)> rules = [("CellSize", true), ("ItemType", false)];
        Piece[] source = [ammo, bag];
        var first = Simulation.Predict(grid, source, rules);
        Check(first.Items[0] == bag && bag.Key.DecidingRule(ammo.Key, rules) == "CellSize", "Size must win.");
        rules.Reverse();
        var second = Simulation.Predict(grid, source, rules);
        Check(second.Items[0].Id == "ammo" && second.Items[1].Position == new Cell(1, 0, false) &&
              bag.Key.DecidingRule(ammo.Key, rules) == "ItemType", "Category must win when promoted.");
        Check(Simulation.Predict(grid, source, [("ItemType", false)]).Items.SequenceEqual(second.Items),
            "Disabling size changed category order.");
        Check(Simulation.Predict(grid, source, [("ItemType", true)]).Items[0] == bag, "Reverse category order failed.");
        Check(Simulation.Predict(grid, [bag, ammo with { Key = new(-1, 0, 6, 2, 1) }],
            [("CellSize", true), ("ItemType", false)]).Items[0].Id == "ammo", "Size tie did not use category.");
        var pin = ammo with { Fixed = true, Position = new(2, 0, false) };
        // The checkpoint report had Mechanism first in grid order but last among
        // backpacks in EFT order. Type priority must still outrank native order.
        var small = bag with { Id = "small", Width = 2, Height = 2, Key = new(-1, 23, 4, 1, 1) };
        var other = small with { Id = "other" };
        Piece[] stash = [bag, small, other, ammo, pin with { Id = "pinned" }];
        string[] native = ["small", "other", "bag", "ammo"];
        var stashGrid = new Layout(10, 10, 0, false, true);
        var byType = Simulation.Predict(stashGrid, stash, [("ItemType", true)], native);
        Check(byType.Items.Select(p => p.Id).SequenceEqual(["pinned", "small", "other", "bag", "ammo"]) &&
              byType.Warnings.Length == 0, "Type ties must follow EFT order, excluding pins.");
        var bySize = Simulation.Predict(stashGrid, stash, [("CellSize", true)], native);
        Check(bySize.Items[1].Id == "bag", "Native order overrode custom priority.");
        var ascending = Simulation.Predict(stashGrid, stash, [("ItemType", false)], native);
        Check(ascending.Items[1].Id == "ammo" && ascending.Items[2].Id == "small",
            "Ascending category order must preserve native ties.");
        try
        {
            Simulation.Predict(grid, stash, rules, ["small", "small", "bag", "ammo"]);
            throw new InvalidOperationException("Accepted duplicate IDs from native sort.");
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("movable items")) { }
        var rotated = Simulation.Predict(grid with { Rotate = true }, [bag, pin], rules);
        Check(rotated.Items[0] == pin && rotated.Items[1].Position == new Cell(0, 0, true), "Pin or rotation ignored.");
        Check(Simulation.Predict(grid with { Skip = 1 }, [bag], rules).Items[0].Position == new Cell(0, 1, false),
            "Top skip rows ignored.");
        Check(Simulation.Predict(grid with { Skip = 1, Flip = true }, [bag], rules).Items[0].Position == new Cell(1, 1, false),
            "Bottom skip rows ignored.");
        var full = Simulation.Predict(new(3, 2, 0, false, false), [bag, pin], rules);
        Check(full.Items[1].Position == null && full.Warnings.Length > 0, "Failed fit was hidden.");
        var stack = ammo with { Count = 8, Limit = 10, MergeGroup = "rounds" };
        var combined = Simulation.Predict(grid, [stack, stack with { Id = "b", Count = 2 }, bag],
            rules, ["b", "bag", "ammo"]);
        Check(combined.Items.Length == 2 && combined.Items[0].Id == "ammo" && combined.Items[0].Count == 10,
            "Native order restored a merged stack or changed merge selection.");
        var folded = Simulation.Predict(grid, [bag with { FoldedSize = (2, 2) }], rules);
        Check(folded.Items[0].Width == 2 && folded.Items[0].Key.CellSize == 4 && folded.Warnings.Length > 0,
            "Fold estimate must update both footprint and sort key.");
        var merged = Simulation.Predict(grid, [stack, stack with { Id = "b", Count = 4 },
            stack with { Id = "c", Count = 1 }, stack with { Id = "d", MergeGroup = "fir" }], rules);
        Check(merged.Items.Select(p => p.Count).SequenceEqual([10, 3, 8]) && stack.Count == 8,
            "Stack simulation lost units, crossed groups or mutated source.");
        // The UIFixes panel prefix combines stacks before our live sort begins.
        Piece[] Split(string type, int limit, int firstId, params int[] counts) =>
            counts.Select((count, i) => ammo with
            {
                Id = (firstId + i).ToString(), Count = count, Limit = limit, MergeGroup = type
            }).ToArray();
        Piece[] split =
        [
            .. Split("buck", 25, 170, 25, 10, 12), .. Split("pst", 100, 173, 40, 70, 100, 100, 100),
            .. Split("bt", 80, 180, 40, 7), .. Split("bt", 80, 189, 20, 20, 3),
            .. Split("buck", 25, 192, 13), .. Split("pst", 100, 193, 30, 60)
        ];
        var after = Simulation.StackBeforeSort(split);
        Check(string.Join(",", after.Select(p => $"{p.Id}:{p.Count}")) ==
            "170:25,171:25,172:10,173:100,174:100,175:100,176:100,177:100,180:80,189:10",
            "UIFixes survivor IDs or counts differ from the observed stash.");
        Check(Simulation.MatchesStart(split, after, true) && !Simulation.MatchesStart(split, after, false) &&
            !Simulation.MatchesStart(split, [after[0] with { Count = 24 }, .. after.Skip(1)], true) &&
            !Simulation.MatchesStart(split, [after[0] with { Position = new(0, 3, false) }, .. after.Skip(1)], true),
            "Pre-sort validation confused an expected merge with a stale snapshot.");
        foreach (var mergeEnabled in new[] { true, false })
        {
            var replay = Simulation.Predict(stashGrid with { Flip = true, Skip = 3 }, split,
                [("ItemType", true)], split.Select(p => p.Id).ToArray(), true, mergeEnabled);
            Check(replay.Items.Select(p => (p.Id, p.Count)).SequenceEqual(after.Select(p => (p.Id, p.Count))),
                "A later merge changed the pre-sort result.");
        }
        Check(source[0] == ammo && source[1] == bag, "Preview modified the source.");

        var random = new Random(41);
        for (int trial = 0; trial < 128; trial++)
        {
            var layout = new Layout(10, 30, trial % 4, (trial & 4) != 0, (trial & 8) != 0);
            var pieces = Enumerable.Range(0, 60).Select(i => ammo with
            {
                Id = i.ToString(), Width = random.Next(1, 6), Height = random.Next(1, 5)
            }).Append(pin).ToArray();
            var result = Simulation.Predict(layout, pieces, rules);
            Check(result.Items.Select(p => p.Id).Distinct().Count() == pieces.Length, "Lost or duplicated item.");
            HashSet<(int, int)> taken = [];
            // Reference scan from the starting edge, independent of the preview's search cursors.
            Cell? Scan(int width, int height, bool vertical)
            {
                for (int row = layout.Skip; row + height <= layout.Height; row++)
                for (int col = 0; col + width <= layout.Width; col++)
                {
                    int x = layout.Flip ? layout.Width - width - col : col;
                    int y = layout.Flip ? layout.Height - height - row : row;
                    bool free = true;
                    for (int i = x; free && i < x + width; i++)
                    for (int j = y; j < y + height; j++)
                        if (taken.Contains((i, j))) { free = false; break; }
                    if (free) return new Cell(x, y, vertical);
                }
                return null;
            }

            foreach (var piece in result.Items)
            {
                if (!piece.Fixed)
                {
                    var expected = Scan(piece.Width, piece.Height, false);
                    if (piece.Width != piece.Height && (layout.Rotate || expected == null))
                    {
                        var alternate = Scan(piece.Height, piece.Width, true);
                        if (expected == null || alternate?.Y < expected.Value.Y) expected = alternate;
                    }
                    var runs = new int[layout.Width * layout.Height];
                    for (int y = 0; y < layout.Height; y++)
                    {
                        int free = 0;
                        for (int x = layout.Width - 1; x >= 0; x--)
                            runs[y * layout.Width + x] = free = taken.Contains((x, y)) ? 0 : free + 1;
                    }
                    var live = new Placement(runs, layout.Width, layout.Height, layout.Skip, layout.Flip, layout.Rotate);
                    Check(live.Find(piece.Width, piece.Height) == expected, $"Live mismatch trial {trial}, item {piece.Id}");
                    Check(piece.Position == expected, $"First-fit mismatch in trial {trial}, item {piece.Id}.");
                }
                if (piece.Position is not Cell cell) continue;
                var (w, h) = cell.Vertical ? (piece.Height, piece.Width) : (piece.Width, piece.Height);
                Check(cell.X >= 0 && cell.Y >= 0 && cell.X + w <= layout.Width && cell.Y + h <= layout.Height,
                    "Item outside the grid.");
                if (!piece.Fixed)
                    Check(layout.Flip ? cell.Y + h <= layout.Height - layout.Skip : cell.Y >= layout.Skip,
                        "Placed in skipped rows.");
                for (var x = cell.X; x < cell.X + w; x++)
                    for (var y = cell.Y; y < cell.Y + h; y++)
                        Check(taken.Add((x, y)), "Overlapping prediction.");
            }
        }
    }

    private static void Configuration(string directory)
    {
        var path = Path.Combine(directory, "customSortConfig.json");
        var config = new SortConfiguration(path);
        var warnings = new List<string>();
        void Load() => config.Load(_ => { }, warnings.Add);
        Check(config.ReadSnapshot(warnings.Add).Types.SequenceEqual(DefaultOrder) && !File.Exists(path),
            "Preview created a configuration file.");
        Load();
        Check(File.Exists(path) && !File.Exists(path + ".bak") && config.Types.SequenceEqual(DefaultOrder),
            "Fresh install should write the defaults without a backup.");

        // Start with a reordered legacy file containing a setting and a category from another version.
        var old = DefaultOrder.Except([ItemType.Maps, ItemType.Posters, ItemType.SingleUseContainers, ItemType.SecureContainers])
            .Reverse().Select(t => t.ToString()).Append("FutureCategory").ToList();
        string Json() => JsonSerializer.Serialize(new { sortOrder = new[] { "Weight", "ItemType" }, itemTypeOrder = old, extra = 42 });
        var original = Json();
        File.WriteAllText(path, original, Encoding.UTF8);
        var bytes = File.ReadAllBytes(path);
        var snapshot = config.ReadSnapshot(warnings.Add);
        Check(snapshot.Types.Count == DefaultOrder.Length && File.ReadAllBytes(path).SequenceEqual(bytes) &&
              !File.Exists(path + ".bak"), "Preview performed a migration.");
        Load();
        Check(snapshot.Types.SequenceEqual(config.Types), "Preview and live configuration disagree.");
        Check(File.ReadAllBytes(path + ".bak").SequenceEqual(bytes), "Backup must match the original including its BOM.");
        var upgraded = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(upgraded);
        var root = doc.RootElement;
        var names = root.GetProperty("itemTypeOrder").Deserialize<List<string>>()!;
        Check(names.Where(old.Contains).SequenceEqual(old) && names.Count == DefaultOrder.Length + 1 &&
              root.GetProperty("extra").GetInt32() == 42 && root.GetProperty("sortOrder").Deserialize<string[]>()!.SequenceEqual(config.Criteria) &&
              config.Criteria.SequenceEqual(["Weight", "ItemType"]), $"Upgrade lost user settings. {string.Join(" ", warnings)}");
        Check(names.Slice(names.IndexOf("Containers"), 3).SequenceEqual(["Containers", "SecureContainers", "SingleUseContainers"]) &&
              names.Slice(names.IndexOf("Info"), 3).SequenceEqual(["Info", "Maps", "Posters"]), "Unexpected default positions.");
        config = new SortConfiguration(path);
        Load();
        Check(File.ReadAllText(path) == upgraded && !File.Exists(path + ".bak.1"), "Upgrade repeated on restart.");

        old.Insert(0, "Maps");
        File.WriteAllText(path, Json());
        Load();
        Check(config.Types[0] == ItemType.Maps && config.Types.Count == DefaultOrder.Length &&
              File.ReadAllText(path + ".bak.1") == Json() && File.ReadAllBytes(path + ".bak").SequenceEqual(bytes),
            "Partially upgraded config lost a position or replaced its earlier backup.");

        var valid = config.Types;
        foreach (var invalid in new[] { "{", "{}", """{"sortOrder":[],"itemTypeOrder":[null]}""", """{"sortOrder":[],"itemTypeOrder":["Ammo","Ammo"]}""" })
        {
            File.WriteAllText(path, invalid);
            try
            {
                config.ReadSnapshot(_ => {});
                throw new InvalidOperationException("Editor accepted invalid settings.");
            }
            catch (JsonException) { }
            Load();
            Check(File.ReadAllText(path) == invalid && config.Types == valid, "Invalid file replaced the last good settings.");
        }
        try
        {
            config.Save([1], Encoding.UTF8.GetBytes(original));
            throw new InvalidOperationException("Concurrent edit was overwritten.");
        }
        catch (IOException ex) when (ex.Message.Contains("changed")) { }

        File.WriteAllText(path, original);
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            Load();
            Check(File.ReadAllText(path) == original && warnings.Last().Contains("read-only"), "Read-only file was changed.");
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
        Directory.CreateDirectory(path + ".bak.2");
        config = new SortConfiguration(path);
        Load();
        Check(File.ReadAllText(path) == original && warnings.Last().Contains("in-memory") &&
              config.Types.Count == DefaultOrder.Length && !Directory.EnumerateFiles(directory, "*.tmp").Any(),
            "Backup failure should keep the original file and apply the upgrade only in memory.");
        Directory.Delete(path + ".bak.2");
        Load();
        Check(File.ReadAllText(path) != original && File.ReadAllText(path + ".bak.2") == original,
            "Same-process migration retry failed.");
    }
}
