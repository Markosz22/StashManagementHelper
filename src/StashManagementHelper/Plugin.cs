#nullable enable
using System;
using System.Collections.Generic;
using SPTushonka.Reflection.Patching;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using StashManagementHelper.Configuration;
using StashManagementHelper.Helpers;
using StashManagementHelper.Patches;

namespace StashManagementHelper;

[BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
[BepInDependency("com.sptushonka.core", "5.0.1")]
[BepInDependency("com.tyfon.uifixes", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("com.ozen.foldables", BepInDependency.DependencyFlags.SoftDependency)]
public class Plugin : BasePlugin
{
    private readonly List<ModulePatch> patches = [];

    private void Enable(ModulePatch patch)
    {
        patches.Add(patch);
        patch.Enable();
        Log.LogInfo($"Active patch {patch.GetType().Name}");
    }

    private bool Activate(string feature, Action install)
    {
        var start = patches.Count;
        try { install(); return true; }
        catch (Exception e)
        {
            Log.LogError($"Disabling {feature} after patch activation failed. {e}");
            for (int i = patches.Count - 1; i >= start; i--)
            {
                try { patches[i].Disable(); }
                catch (Exception error) { Log.LogError(error); }
                patches.RemoveAt(i);
            }
            return false;
        }
    }

    public override void Load()
    {
        ItemManager.Logger = Log;
#if SMH_DIAGNOSTICS
        SortTrace.Initialize();
#endif

        // Initialize Foldables mod compatibility detection
        FoldablesCompatibility.Initialize(Log);

        try
        {
            if (Editor.RuleFiles.Recover(SortingStrategy.SortingStrategy.RulesPath, Config.ConfigFilePath))
            {
                Config.Reload();
                Log.LogInfo("Recovered an interrupted settings save.");
            }
        }
        catch (Exception e)
        {
            Log.LogError($"Settings recovery failed. Leaving files and inventory untouched. {e}");
            return;
        }
        Settings.BindSettings(Config);
        AddComponent<Editor.EditorDriver>();
#if SMH_DIAGNOSTICS
        Config.SettingChanged += (_, _) => SortTrace.Event("config changed");
#endif
        if (!Activate("sorting", () =>
        {
            Enable(new FindFreeSpacePatch());
            Enable(new ItemListSortPatch());
            Enable(new SortPatch());
            Enable(new StackOriginPatch());
            PanelSort.Install(Enable);
        })) return;

        Editor.RuleWindow.Available = Activate("editor", () =>
        {
            Enable(new EditorInputPatch());
            Editor.EditorSession.Initialize(Config);
        });
        Activate("sort menu", () => Enable(new GridSortPanelContextPatch()));
        Log.LogInfo($"Plugin {PluginInfo.PLUGIN_GUID} loaded with {patches.Count} active patches.");
    }
}
