using StashManagementHelper.SortingStrategy;
using StashManagementHelper.Preview;
using StashManagementHelper.Editor;
using static StashManagementHelper.SortingStrategy.ItemTypes;

namespace ManagedChecks;

internal static class RegressionTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    public static void Main()
    {
        Sorting();
        DifferentialChecks();
        PlacementChecks();
        Preview();
        InteractivePreview();
        PointerAndPrices();
        Console.WriteLine("ManagedChecks passed.");
    }

    private static void DifferentialChecks()
    {
        var random = new Random(737);
        string[] names = ["ContainerSize", "CellSize", "ItemType", "Weight", "Value", "Future"];
        for (int run = 0; run < 300; run++)
        {
            var input = Enumerable.Range(0, run % 93).Select(i => (Item: i, Key: new SortKey(
                random.Next(-1, 3), random.Next(-1, 5), random.Next(1, 4),
                i % 11 == 0 ? float.NaN : random.Next(3), i % 7 == 0 ? double.PositiveInfinity : random.Next(5)))).ToArray();
            var copy = input.ToArray();
            var rules = Enumerable.Range(0, run % 8).Select(_ =>
                (Type: names[random.Next(names.Length)], Descending: random.Next(2) == 1)).ToList();
            static double Read(SortKey k, string name, bool desc) => name switch
            {
                "ContainerSize" => k.ContainerSize,
                "CellSize" => k.CellSize,
                "ItemType" => k.ItemType < 0 && !desc ? int.MaxValue : k.ItemType,
                "Weight" => k.Weight,
                "Value" => k.Value,
                _ => 0
            };
            var expected = input.OrderBy(_ => 0);
            foreach (var (name, desc) in rules)
                expected = desc ? expected.ThenByDescending(p => Read(p.Key, name, desc))
                    : expected.ThenBy(p => Read(p.Key, name, desc));
            var actual = SortKey.Order(input, rules);
            Check(input.SequenceEqual(copy) && actual.SequenceEqual(expected.Select(p => p.Item)), $"Order {run}");
            for (int i = 1; i < actual.Length; i++)
            {
                var a = input[actual[i - 1]].Key;
                var b = input[actual[i]].Key;
                var first = rules.FirstOrDefault(r => !Read(a, r.Type, r.Descending).Equals(Read(b, r.Type, r.Descending)));
                Check(a.DecidingRule(b, rules) == (first.Type ?? "Tie"), $"Inspector {run}");
            }

            var pieces = input.Select(p => new Piece(p.Item.ToString(), "stack", p.Key, 1, 1,
                new Cell(p.Item, 0, false), p.Item % 13 == 0, random.Next(1, 11), 10,
                p.Item % 2 == 0 ? "raid" : "other")).ToArray();
            var counts = pieces.Select(p => p.Count).ToArray();
            var original = counts.ToArray();
            foreach (var group in Enumerable.Range(0, pieces.Length).Where(i => !pieces[i].Fixed)
                .GroupBy(i => pieces[i].MergeGroup))
            {
                while (true)
                {
                    var partial = group.Where(i => counts[i] is > 0 and < 10)
                        .OrderByDescending(i => counts[i]).ToArray();
                    if (partial.Length < 2) break;
                    int amount = Math.Min(10 - counts[partial[0]], counts[partial[^1]]);
                    counts[partial[0]] += amount;
                    counts[partial[^1]] -= amount;
                }
            }
            var result = Simulation.Predict(new(100, 1, 0, false, false), pieces, [("CellSize", true)]);
            var survivors = result.Items.ToDictionary(p => p.Id, p => p.Count);
            Check(survivors.Values.Sum() == original.Sum() &&
                pieces.Select(p => p.Count).SequenceEqual(original) &&
                pieces.Select(p => survivors.GetValueOrDefault(p.Id)).SequenceEqual(counts), $"Stacks {run}");
        }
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
        for (int i=0;i<32;i++)
        {
            var simulation = stress.Evaluate(i%2==0 ? first : rules);
            Check(simulation.After!.Items.Last().Position == new Cell(9,71,false), "Full stash lost a cell.");
        }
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
        var paused = source.Evaluate(byValue);
        Check(paused.ValueOmitted && paused.After == null && paused.Criteria.Count == 0,
            "Value-only preview predicted an unavailable sort.");
        var weight = byValue with { Priority = [new("Weight", SortOptions.Enabled | SortOptions.Descending)] };
        var mixed = byValue with { Priority = [.. byValue.Priority, .. weight.Priority] };
        var fallback = source.Evaluate(mixed);
        Check(fallback.ValueOmitted && fallback.Criteria.SequenceEqual(weight.Priority.Select(r => (r.Id, r.Descending))) &&
              fallback.After!.Items.SequenceEqual(source.Evaluate(weight).After!.Items) &&
              fallback.Decision(fallback.Before[0], fallback.Before[1]) != "Value",
            "Fallback changed weight order or comparison.");
        var fixedSource = source with
        {
            Items = source.Items.Select((p, i) => p with { Fixed = i == 1 }).ToArray()
        };
        missing.Invalidate();
        Check(missing.ForRules(fixedSource, byValue).PricesAvailable, "A fixed item disabled movable quotes.");

        double? price = null;
        var retry = new PreviewPrices(_ => price);
        Check(!retry.ForRules(source, byValue).PricesAvailable, "Failed lookup produced a price.");
        price = 250;
        retry.Invalidate();
        Check(retry.ForRules(source, byValue).PricesAvailable, "Recovery did not retry failed prices.");
        price = 400;
        retry.Invalidate();
        Check(retry.Price(source.Items[0].Id) == 400, "A stale success survived a revision.");

        var best = new BestOffer();
        Dictionary<string, double> rates = new() { ["USD"] = 95, ["EUR"] = 110 };
        Check(best.Value == 0 && best.Include(0, null, rates) &&
              best.Include(100, BestOffer.Roubles, rates) && best.Value == 100 &&
              best.Include(2, "USD", rates) && best.Include(1, "EUR", rates) && best.Value == 190,
            "Offer conversion or no-offer handling failed.");
        Check(!best.Include(1, "absent", rates) && !best.Include(1, null, rates),
            "A missing conversion defaulted to RUB.");
        foreach (var rate in new[] { -1d, 0, double.NaN, double.PositiveInfinity })
            Check(!best.Include(1, "bad", new() { ["bad"] = rate }), "Invalid rate accepted.");
    }
}
