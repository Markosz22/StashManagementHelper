using Microsoft.CodeAnalysis.CSharp;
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
}
