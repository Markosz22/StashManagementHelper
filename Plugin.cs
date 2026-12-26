using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using StashManagementHelper.Configuration;
using StashManagementHelper.Helpers;
using StashManagementHelper.Patches;

namespace StashManagementHelper;

[BepInPlugin("com.markosz.stashmanagementhelper", "Markosz-StashManagementHelper", "2.0.0")]
[BepInDependency("com.ozen.foldables", BepInDependency.DependencyFlags.SoftDependency)]
public class Plugin : BasePlugin
{
    public override void Load()
    {
        ItemManager.Logger = Log;

        // Initialize Foldables mod compatibility detection
        FoldablesCompatibility.Initialize(Log);

        Settings.BindSettings(Config);

        new FindFreeSpacePatch().Enable();
        new ItemListSortPatch().Enable();
        new SortPatch().Enable();
        new GridSortPanelContextPatch().Enable();

        Log.LogInfo("Plugin com.markosz.stashmanagementhelper is loaded!");
    }
}