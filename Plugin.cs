using BepInEx;
using BepInEx.Unity.IL2CPP;
using StashManagementHelper.Configuration;
using StashManagementHelper.Helpers;
using StashManagementHelper.Patches;

namespace StashManagementHelper;

[BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
[BepInDependency("com.tyfon.uifixes", BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency("com.ozen.foldables", BepInDependency.DependencyFlags.SoftDependency)]
public class Plugin : BasePlugin
{
    public override void Load()
    {
        ItemManager.Logger = Log;
#if SMH_DIAGNOSTICS
        SortTrace.Initialize();
#endif

        // Initialize Foldables mod compatibility detection
        FoldablesCompatibility.Initialize(Log);

        Settings.BindSettings(Config);
        Editor.EditorSession.Initialize(Config);
        AddComponent<Editor.EditorDriver>();

        new FindFreeSpacePatch().Enable();
        new ItemListSortPatch().Enable();
        new SortPatch().Enable();
        new StackOriginPatch().Enable();
        PanelSort.Install();
        new GridSortPanelContextPatch().Enable();
        new EditorInputPatch().Enable();

        Log.LogInfo($"Plugin {PluginInfo.PLUGIN_GUID} is loaded!");
    }
}
