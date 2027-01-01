using System.Reflection;
using EFT.InputSystem;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using StashManagementHelper.Editor;

namespace StashManagementHelper.Patches;

// The Canvas catches UI raycasts. Suppress EFT shortcuts (Tab, Escape, R, etc.)
// while editing, including the frame that dismissed the editor.
public class EditorInputPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(InputNode), nameof(InputNode.TranslateInput));

    [PatchPrefix]
    private static bool Prefix()
    {
        var captured = RuleWindow.CapturesInput;
#if SMH_DIAGNOSTICS
        if (captured != lastCapture)
        {
            lastCapture = captured;
            SortTrace.Event($"EditorInput captured={captured}");
        }
#endif
        return !captured;
    }

#if SMH_DIAGNOSTICS
    private static bool lastCapture;
#endif
}
