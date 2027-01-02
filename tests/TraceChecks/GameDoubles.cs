#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using GameTask = Il2CppSystem.Threading.Tasks.Task<Comfort.Common.IResult>;

// Only the surface used by the linked ItemManager and SortPatch. No network or Unity.
namespace BepInEx.Logging
{
    public sealed class ManualLogSource
    {
        public readonly List<string> Messages = [];
        public void LogInfo(string message) => Messages.Add(message);
        public void LogWarning(string message) => Messages.Add(message);
        public void LogError(string message) => Messages.Add(message);
        public void LogDebug(string message) { }
    }
}
namespace EFT.InventoryLogic
{
    public enum EItemPinLockState { Free, Pinned, Locked }
    public enum EOwnerType { Player, Trader }
    public class ItemController
    {
        public nint Pointer = 1;
        public string ID = "";
        public EOwnerType OwnerType;
    }
    public class SingleUseContainer : CompoundItem { }
    public class Item
    {
        public int Sizes, Weights, Matches;
        public (int X, int Y) CalculateCellSize() { Sizes++; return (2, 3); }
        public float TotalWeight { get { Weights++; return 4; } }
        public string Id = Guid.NewGuid().ToString();
        public nint Pointer = 1;
        public bool MarkedAsSpawnedInSession;
        public bool? Origin = false;
        public int StackObjectsCount, StackMaxSize = 100;
        public string TemplateId = "ammo";
        public string StringTemplateId => TemplateId;
        public ItemController Owner = new();
        public bool SpawnedInSession, LockedContent;
        public EItemPinLockState PinLockState;
        public FoldableComponent? Foldable;
        public Item Template => this;
        public string _name => TemplateId;
        public Item[] Parents = [];
        public Item[] GetAllParentItems() => Parents;
    }
    public class CompoundItem : Item { public Grid[] Grids = []; }
    public sealed class Stash : CompoundItem { }
    public sealed class Grid
    {
        public nint Pointer = 1;
        public string ID = "hideout";
        public int GridHeight = 1, GridWidth = 10;
        public Item[] Items = [];
    }
    public sealed class FoldableComponent { public bool Folded; }
    public sealed record OperationResult(bool Failed = false, bool Simulate = false,
        Item? Source = null, Item? Target = null, string Error = "test");
    public sealed class InventoryController : ItemController
    {
        public List<OperationResult> Calls = [];
        public GameTask? Reply;
        public GameTask? TryRunNetworkTransaction(OperationResult operation)
        {
            Calls.Add(operation);
            return Reply;
        }
    }
    public class ApplySortItemsPositionResult { }
    public class OperationResult<T> { }
    public static class ItemManipulator
    {
        public static Action? DuringSort;
        public static OperationResult Sort(CompoundItem container, InventoryController controller, bool simulate)
        {
            DuringSort?.Invoke();
            return new(Simulate: simulate);
        }
        public static bool HasLockedContent(Item item, out bool locked) => locked = item.LockedContent;
        public static bool CanFold(Item item, out FoldableComponent? component) =>
            (component = item.Foldable) != null;
        public static OperationResult Fold(FoldableComponent component, bool folded, bool simulate) =>
            new(Simulate: simulate);
        public static bool Reject;
        public static OperationResult TransferOrMerge(Item source, Item target, InventoryController controller, bool simulate) =>
            new(Reject, simulate, source, target);
    }
}
namespace StashManagementHelper.Configuration
{
    sealed record Option(bool Value);
    static class Settings
    {
        public static readonly Mode SortingStrategy = new(StashManagementHelper.SortingStrategy.SortEnum.Custom);
        internal sealed record Mode(StashManagementHelper.SortingStrategy.SortEnum Value);
        public static Option CountSingleUseCapacity = new(false);
        public static Option SortTraders = new(false);
        public static Option MergeItems = new(true), FoldItems = new(true),
            FoldItemsWithContents = new(false), SortOtherContainers = new(false);
    }
}
namespace StashManagementHelper.Helpers
{
    static class FoldablesCompatibility { public static bool IsFoldablesInstalled => false; }
}
namespace Diz.LanguageExtensions { }
namespace HarmonyLib
{
    static class AccessTools { public static MethodInfo? DeclaredMethod(Type t, string name, Type[] args) => t.GetMethod(name, args); }
}
namespace SPTushonka.Reflection.Patching
{
    public abstract class ModulePatch { protected abstract MethodBase GetTargetMethod(); }
    sealed class PatchPrefix : Attribute { }
    sealed class PatchPostfix : Attribute { }
    sealed class PatchFinalizer : Attribute { }
}

namespace EFT.UI.DragAndDrop
{
    using EFT.InventoryLogic;
    public class GridSortPanel
    {
        public CompoundItem _item = new Stash();
        public InventoryController _controller = new();
        public bool isActiveAndEnabled = true, Progress, _inProgress;
        public void ChangeProgress(bool value) => Progress = value;
    }
}
namespace SPTushonka.Reflection.Utils
{
    public class ClientAppUtils : EFT.IEftSession
    {
        public static ClientAppUtils GetMainApp() => new();
        public ClientAppUtils GetClientBackEndSession() => this;
        public override nint Pointer => Session;
        public override EFT.Trading.Trader[] Traders => CurrentTraders;
        public static EFT.Trading.Trader[] CurrentTraders = [];
        public static nint Session = 1;
    }
}

namespace StashManagementHelper.Patches
{
    static class StackOriginPatch
    {
        public static bool? Read(EFT.InventoryLogic.Item item) => item.Origin;
    }
}

namespace Il2CppSystem.Collections.Generic
{
    public interface IEnumerable<T> { }
    public sealed class List<T> : System.Collections.Generic.List<T> { }
}
namespace EFT.InventoryLogic
{
    public static class ItemSorter { public static void Sort() { } }
}
namespace StashManagementHelper.SortingStrategy
{
    using Items = Il2CppSystem.Collections.Generic.List<EFT.InventoryLogic.Item>;
    static class Ranking
    {
        public static bool Fail;
        public static Items SortItems(this Items source) =>
            Fail ? throw new InvalidOperationException("test extraction") : [source[1], source[0]];
    }
}
