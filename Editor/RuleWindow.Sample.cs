using System;
using System.Collections.Generic;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using Il2CppInterop.Runtime;
using StashManagementHelper.Preview;
using UnityEngine;
using Kind = StashManagementHelper.SortingStrategy.ItemTypes.ItemType;

namespace StashManagementHelper.Editor;

internal static partial class RuleWindow
{
    private static readonly Dictionary<Kind,Sprite> sampleSprites = new();

    // Use EFT's own type artwork. This does not instantiate any inventory objects.
    private static Sprite SampleIcon(Piece item)
    {
        if (item.Key.ItemType < 0) return null;
        var type = Current.Categories[item.Key.ItemType];
        if (sampleSprites.TryGetValue(type,out var cached)) return cached;
        try
        {
            var klass = type switch
            {
                Kind.Weapons => Il2CppType.Of<Weapon>(),
                Kind.Armor => Il2CppType.Of<Armor>(),
                Kind.Magazines => Il2CppType.Of<Magazine>(),
                Kind.Ammo => Il2CppType.Of<Ammo>(),
                Kind.Meds => Il2CppType.Of<Meds>(),
                Kind.Food => Il2CppType.Of<Food>(),
                Kind.Drink => Il2CppType.Of<Drink>(),
                Kind.Melee => Il2CppType.Of<Knife>(),
                Kind.Mods => Il2CppType.Of<Mod>(),
                Kind.Grenades => Il2CppType.Of<ThrowWeap>(),
                Kind.Barter => Il2CppType.Of<BarterItem>(),
                Kind.Rigs => Il2CppType.Of<Vest>(),
                Kind.Eyewear => Il2CppType.Of<Visors>(),
                Kind.Containers => Il2CppType.Of<SimpleContainer>(),
                Kind.Headgear => Il2CppType.Of<Headwear>(),
                Kind.Facecovers => Il2CppType.Of<FaceCover>(),
                Kind.Headsets => Il2CppType.Of<Headphones>(),
                Kind.Keys => Il2CppType.Of<Key>(),
                Kind.RepairKits => Il2CppType.Of<RepairKit>(),
                Kind.NightAndThermalVision => Il2CppType.Of<SpecialScope>(),
                Kind.SpecialEquipment => Il2CppType.Of<SpecItem>(),
                Kind.BallisticPlates => Il2CppType.Of<ArmorPlate>(),
                Kind.Money => Il2CppType.Of<Money>(),
                Kind.Backpacks => Il2CppType.Of<Backpack>(),
                Kind.Info => Il2CppType.Of<Info>(),
                Kind.HeadgearArmor => Il2CppType.Of<ArmoredEquipment>(),
                Kind.Armband => Il2CppType.Of<ArmBand>(),
                Kind.SecureContainers => Il2CppType.Of<MobContainer>(),
                Kind.SingleUseContainers => Il2CppType.Of<SingleUseContainer>(),
                Kind.Maps => Il2CppType.Of<Map>(),
                Kind.Posters => Il2CppType.Of<Flyer>(),
                _ => null
            };
            cached = klass == null ? null : ItemViewFactory.LoadItemTypeSprite(klass);
        }
        catch (Exception e) { Helpers.ItemManager.Logger.LogDebug($"[Editor] {type} icon unavailable: {e.Message}"); }
        return sampleSprites[type] = cached;
    }

    private static string TileLabel(Piece p,float width)
    {
        if (p.Key.ItemType < 0) return "?";
        if (p.Name.Length * 7 + 8 <= width) return p.Name;
        return Current.Categories[p.Key.ItemType] switch
        {
            Kind.Ammo => "PS", Kind.Grenades => "F-1", Kind.NightAndThermalVision => "NVG",
            Kind.Eyewear => "Eye", Kind.Magazines => "Mag", Kind.Drink => "H2O",
            Kind.Money => "RUB", Kind.Mods => "Mod", Kind.Headgear => "Cap",
            Kind.HeadgearArmor => "Helm", Kind.Food => "MRE", Kind.Melee => "K-1",
            Kind.Maps => "Map", Kind.Headsets => "Ear", Kind.Keys => "Key",
            Kind.RepairKits => "Kit", Kind.Barter => "Nut", Kind.SpecialEquipment => "GPS",
            Kind.Armband => "Arm", Kind.Posters => "Art", Kind.Facecovers => "Mask",
            Kind.BallisticPlates => "Plate", Kind.Info => "Doc",
            _ => p.Name
        };
    }
}
