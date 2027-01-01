using System;
using EFT.InventoryLogic;

namespace StashManagementHelper.SortingStrategy;

public static partial class ItemTypes
{
    /// <summary>
    /// Matchers in specificity order. <see cref="SpecialWeapon"/> is a <see cref="Weapon"/> and
    /// <see cref="SpecialScope"/> is a <see cref="Mod"/>, so night/thermal must be checked first.
    /// Armor pieces must be checked before the remaining <see cref="ArmoredEquipment"/> catch-all.
    /// </summary>
    public static readonly (ItemType Type, Func<Item, bool> Matches)[] Matchers =
    [
        (ItemType.NightAndThermalVision, item => item is SpecialScope or SpecialWeapon),
        (ItemType.Armor, item => item is Armor),
        (ItemType.BallisticPlates, item => item is ArmorPlate),
        (ItemType.Eyewear, item => item is Visors),
        (ItemType.Headgear, item => item is Headwear),
        (ItemType.Facecovers, item => item is FaceCover),
        (ItemType.HeadgearArmor, item => item is ArmoredEquipment),
        (ItemType.Melee, item => item is Knife),
        (ItemType.Weapons, item => item is Weapon),
        (ItemType.Magazines, item => item is Magazine),
        (ItemType.Ammo, item => item is Ammo or AmmoBox),
        (ItemType.Meds, item => item is Meds),
        (ItemType.Food, item => item is Food),
        (ItemType.Drink, item => item is Drink),
        (ItemType.Mods, item => item is Mod),
        (ItemType.Grenades, item => item is ThrowWeap),
        (ItemType.Barter, item => item is BarterItem),
        (ItemType.Rigs, item => item is Vest),
        (ItemType.Headsets, item => item is Headphones),
        (ItemType.Keys, item => item is Key),
        (ItemType.Containers, item => item is SimpleContainer or LockableContainer),
        (ItemType.SecureContainers, item => item is MobContainer),
        (ItemType.SingleUseContainers, item => item is SingleUseContainer),
        (ItemType.Backpacks, item => item is Backpack),
        (ItemType.RepairKits, item => item is RepairKit),
        (ItemType.SpecialEquipment, item => item is SpecItem or CultistAmulet or ChemLight),
        (ItemType.Money, item => item is Money),
        (ItemType.Info, item => item is Info or SecretExit or CompletableItem or BattlePassItem or QuestItems),
        (ItemType.Maps, item => item is Map),
        (ItemType.Posters, item => item is Flyer),
        (ItemType.Armband, item => item is ArmBand),
    ];
}
