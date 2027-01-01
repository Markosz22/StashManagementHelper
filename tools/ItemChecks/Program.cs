using ItemChecks;

try
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory != null && !File.Exists(Path.Combine(directory.FullName, "StashManagementHelper.slnx")))
        directory = directory.Parent;
    if (directory == null) throw new DirectoryNotFoundException("Run the coverage tool from its checkout.");
    Directory.SetCurrentDirectory(directory.FullName);
    var (classes, rules, categories) = GameModel.Read(GameModel.Load());
    // Exclusions apply only to the exact class. A new descendant must be reviewed separately.
    var exclusions = new Dictionary<string, string>
    {
        ["EFT.InventoryLogic.CollectiveItem"] = "Virtual grouping of other items",
        ["EFT.InventoryLogic.CompoundItem"] = "Common base of unrelated equipment and containers",
        ["EFT.InventoryLogic.ContainerCollection"] = "Common base of grid and ammo containers",
        ["EFT.InventoryLogic.EmptyHands"] = "Unequipped hands placeholder",
        ["EFT.InventoryLogic.Equipment"] = "Shared base of worn equipment",
        ["EFT.InventoryLogic.FoodDrink"] = "Shared base of separate food and drink groups",
        ["EFT.InventoryLogic.HideoutAreaContainer"] = "Hideout storage root",
        ["EFT.InventoryLogic.InventoryEquipment"] = "Character inventory root",
        ["EFT.InventoryLogic.LootContainer"] = "World loot object",
        ["EFT.InventoryLogic.Pockets"] = "Character pocket slots",
        ["EFT.InventoryLogic.SearchableItem"] = "Shared base of wearable and world containers",
        ["EFT.InventoryLogic.SortingTable"] = "Temporary sorting grid",
        ["EFT.InventoryLogic.StackableItem"] = "Common base of money, ammo and documents",
        ["EFT.InventoryLogic.Stash"] = "Stash root",
        ["EFT.InventoryLogic.StationaryContainer"] = "Fixed world storage",
        ["EFT.InventoryLogic.UnknownItem"] = "EFT placeholder uses the unknown-last fallback"
    };
    var coverage = new Coverage(classes, rules, categories, exclusions);
    const string baseline = "tools/ItemChecks/reviewed.txt";
    const string report = "tools/ItemChecks/obj/current.txt";
    File.WriteAllLines(report, coverage.Rows.Values);
    if (File.Exists(baseline))
        coverage.Compare(File.ReadAllLines(baseline));
    else
        coverage.Errors.Add($"Missing reviewed list: {baseline}");
    Console.WriteLine($"{classes.Count} item subclasses, {categories.Length} categories, {exclusions.Count} exclusions. Report: {report}");
    foreach (var error in coverage.Errors)
        Console.Error.WriteLine(error);
    if (coverage.Errors.Count != 0)
        return 1;
    RegressionTests.Run(categories);
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}
