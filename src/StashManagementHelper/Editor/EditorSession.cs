#nullable enable
using System;
using System.Linq;
using BepInEx.Configuration;
using StashManagementHelper.Configuration;
using StashManagementHelper.SortingStrategy;
using Engine = StashManagementHelper.SortingStrategy.SortingStrategy;

namespace StashManagementHelper.Editor;

internal sealed class EditorSession
{
    private readonly RuleFiles files;
    private readonly Rules originalFlags;
    private static ConfigFile Config => Settings.SortingStrategy.ConfigFile;
    private static ConfigSync? sync;
    private static ConfigSync Sync => sync ?? throw new InvalidOperationException("Editor is not initialized.");
    internal static void Initialize(ConfigFile config) => sync = new ConfigSync(config);
    public Draft Draft { get; }

    private static ConfigEntry<SortOptions> Entry(string id) => id switch
    {
        "ContainerSize" => Settings.ContainerSize,
        "CellSize" => Settings.CellSize,
        "ItemType" => Settings.ItemType,
        "Weight" => Settings.Weight,
        "Value" => Settings.TraderValue,
        _ => throw new ArgumentException(id)
    };

    internal static Rules Read(SortConfiguration config) =>
        Rules.Read(config, Settings.SortingStrategy.Value, Settings.GetSortOption, Settings.CountSingleUseCapacity.Value);

    private static Rules Raw() => new(Settings.SortingStrategy.Value,
        SortConfiguration.DefaultCriteria.Select(id => new Rule(id, Entry(id).Value)).ToArray(),
        [], Settings.CountSingleUseCapacity.Value);

    public EditorSession()
    {
        RuleFiles.Recover(Engine.RulesPath, Config.ConfigFilePath);
        var snapshot = Engine.ReadSnapshot();
        files = new RuleFiles(snapshot, Config.ConfigFilePath);
        Sync.Refresh(files.ConfigBytes);
        files.ValidateSnapshot();
        originalFlags = Raw();
        Draft = new Draft(Read(snapshot));
    }

    private static void Apply(Rules rules)
    {
        foreach (var rule in rules.Priority) Entry(rule.Id).Value = rule.Flags;
        Settings.CountSingleUseCapacity.Value = rules.CountCrates;
        Settings.SortingStrategy.Value = rules.Mode;
    }

    public void Save()
    {
        if (!Draft.Dirty) return;
        if (!originalFlags.Same(Raw()) || Helpers.SortScope.Inside || Helpers.SortCommand.Busy)
            throw new InvalidOperationException("Settings changed or a sort is running. Reopen the editor to refresh.");
        var auto = Config.SaveOnConfigSet;
        try
        {
            Config.SaveOnConfigSet = false;
            var committed = files.Commit(Draft.Current, () =>
            {
                Apply(Draft.Current);
                return ConfigSync.Stage(Config, files.ConfigBytes);
            }, () => Apply(originalFlags));
            Sync.Accept(committed);
            Draft.MarkSaved();
        }
        finally { Config.SaveOnConfigSet = auto; }
    }
}
