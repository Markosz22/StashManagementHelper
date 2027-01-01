using System.Text;
using System.Text.Json;
using StashManagementHelper.SortingStrategy;
using StashManagementHelper.Preview;
using StashManagementHelper.Editor;
using static StashManagementHelper.SortingStrategy.ItemTypes;

namespace SettingsChecks;

internal static class RegressionTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    public static void Main()
    {
        var directory = Directory.CreateTempSubdirectory("SettingsChecks-");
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
        Console.WriteLine("SettingsChecks passed.");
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
}
