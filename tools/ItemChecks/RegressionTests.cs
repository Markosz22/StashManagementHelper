using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp;
using StashManagementHelper.SortingStrategy;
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
        var directory = Directory.CreateTempSubdirectory("ItemChecks-");
        try
        {
            Configuration(directory.FullName);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
        Console.WriteLine("Passed coverage, sort priority, capacity and configuration regression tests.");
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

    private static void Configuration(string directory)
    {
        var path = Path.Combine(directory, "customSortConfig.json");
        var config = new SortConfiguration(path);
        var warnings = new List<string>();
        void Load() => config.Load(_ => { }, warnings.Add);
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
        Load();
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
    }
}
