using System.Reflection;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public sealed partial class RivalsSystem
{
    static readonly MethodInfo? equipFor = typeof(InventoryCommands).GetMethod("TryEquip",
        [typeof(Inventory), typeof(ItemInstance), typeof(CharacterCold)]);
    static readonly MethodInfo? equipLegacy = typeof(InventoryCommands).GetMethod("TryEquip", [typeof(Inventory), typeof(ItemInstance)]);
    static readonly Type? assemblyType = typeof(World).Assembly.GetType("Meitou.Simulation.Bodies.CharacterAssembly");
    static readonly ConstructorInfo? assemble = assemblyType?.GetConstructor(
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, [typeof(PopulationData)], null);
    static readonly MethodInfo? refreshKit = assemblyType?.GetMethod("RefreshEquipment",
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, [typeof(CharacterCold)], null);

    void Rearm(Rival rival, CharacterCold cold)
    {
        if (data?.Db.Find(cold.RecordId) is not { } record || cold.Inventory is not { } kit ||
            assemble is null || refreshKit is null || equipFor is null && equipLegacy is null) return;

        bool hasWeapon = kit.Items.Any(i => i.Type is FcsRecordType.Weapon or FcsRecordType.Crossbow);
        bool hasCoat = kit.Items.Any(i => i.Type == FcsRecordType.Armour && i.EquipmentSection == "armour");
        if (hasWeapon && hasCoat) return;

        try
        {
            int quality = 20 + 20 * (int)ProstheticRules.Of(FactionOf(cold)) + Math.Clamp(rival.Returns, 0, 5) * 2;
            var builder = assemble.Invoke([data]);
            bool changed = !hasWeapon && Equip("weapons", FcsRecordType.Weapon);
            changed |= !hasCoat && Equip("clothing", FcsRecordType.Armour);
            if (changed) refreshKit.Invoke(builder, [cold]);

            bool Equip(string key, FcsRecordType type)
            {
                foreach (var entry in record.GetReferences(key))
                {
                    if (entry.Values.Value0 <= 0 || data.Items.Create(entry.TargetStringId, 1, quality) is not { } item ||
                        item.Type != type || type == FcsRecordType.Armour && item.EquipmentSection != "armour") continue;
                    if (type == FcsRecordType.Weapon) item.Level = quality;
                    if ((equipFor is not null ? equipFor.Invoke(null, [kit, item, cold])
                                              : equipLegacy!.Invoke(null, [kit, item])) is true) return true;
                }
                return false;
            }
        }
        catch (Exception e) { LwMod.Log($"rivals: could not replace missing equipment ({e.GetBaseException().Message})"); }
    }
}
