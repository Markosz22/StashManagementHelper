#nullable enable
using System;
using System.Collections.Concurrent;
using System.Reflection;
using System.Threading;
using EFT;
using EFT.InventoryLogic;
using SPTushonka.Reflection.Patching;
using StashManagementHelper.Helpers;

namespace StashManagementHelper.Patches;

// Ammo and Money override SpawnedInSession. On 48982 an ammo stack with
// upd.SpawnedInSession=true reads false even through the base backing field.
// Keep only the origin bit, keyed to this exact deserialized object and ID.
internal sealed class StackOriginPatch : ModulePatch
{
    private static readonly ConcurrentDictionary<nint, (string Id, bool Raid)> Origins = new();

    private static int captures;

    protected override MethodBase GetTargetMethod() =>
        PatchTarget.Require(typeof(ItemDeserializer), nameof(ItemDeserializer.CreateItem), typeof(Item), typeof(Item), typeof(UnparsedData));

    [PatchPostfix]
    private static void Capture(Item __result, UnparsedData properties)
    {
        if (__result is not (Ammo or Money)) return;
        try
        {
            if ((Interlocked.Increment(ref captures) & 16383) == 0) Origins.Clear();
            Origins.TryRemove(__result.Pointer, out _);
            if (properties?.JToken is not Newtonsoft.Json.Linq.JObject data) return;
            var token = data["SpawnedInSession"];
            bool raid = false;
            if (token != null && !bool.TryParse(token.ToString(), out raid)) return;
            Origins[__result.Pointer] = (__result.Id, raid);
        }
        catch (Exception e) { ItemManager.Logger.LogDebug(e.Message); }
    }

    internal static bool? Read(Item item) => item is not (Ammo or Money) ? item.SpawnedInSession :
        Origins.TryGetValue(item.Pointer, out var value) && value.Id == item.Id ? value.Raid : null;
}
