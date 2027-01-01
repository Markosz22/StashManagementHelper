#nullable enable
namespace StashManagementHelper.SortingStrategy;

public static partial class ItemTypes
{
    public enum ItemType
    {
        Weapons,
        Armor,
        Magazines,
        Ammo,
        Meds,
        Food,
        Drink,
        Melee,
        Mods,
        Grenades,
        Barter,
        Rigs,
        Eyewear,
        Containers,
        Headgear,
        Facecovers,
        Headsets,
        Keys,
        RepairKits,
        NightAndThermalVision,
        SpecialEquipment,
        BallisticPlates,
        Money,
        Backpacks,
        Info,
        HeadgearArmor,
        Armband,
        SecureContainers,
        SingleUseContainers,
        Maps,
        Posters
    }

    internal static readonly ItemType[] DefaultOrder =
    [
        ItemType.Ammo,
        ItemType.Grenades,
        ItemType.Magazines,
        ItemType.Weapons,
        ItemType.Headgear,
        ItemType.HeadgearArmor,
        ItemType.Facecovers,
        ItemType.Rigs,
        ItemType.NightAndThermalVision,
        ItemType.Eyewear,
        ItemType.Melee,
        ItemType.Meds,
        ItemType.Food,
        ItemType.Drink,
        ItemType.Mods,
        ItemType.RepairKits,
        ItemType.SpecialEquipment,
        ItemType.Barter,
        ItemType.Keys,
        ItemType.Money,
        ItemType.Armor,
        ItemType.Info,
        ItemType.Maps,
        ItemType.Posters,
        ItemType.Backpacks,
        ItemType.Headsets,
        ItemType.Containers,
        ItemType.SecureContainers,
        ItemType.SingleUseContainers,
        ItemType.BallisticPlates,
        ItemType.Armband
    ];
}
