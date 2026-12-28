using System.Reflection;
using Meitou.Data;
using Meitou.Data.Characters;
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

        // Alcomancer (Discord, 2026-12-26): rivals the squad had stripped came back in a coat and nothing else. Every place their own kind
        // wears something on is filled, with what is likeliest there (Meitou's own rule: no quantity or no chance is never worn, a negative
        // quantity stands for "nothing"). What they still wear stays.
        var outfit = Outfit(record);
        bool hasWeapon = kit.Items.Any(i => i.Type is FcsRecordType.Weapon or FcsRecordType.Crossbow);
        if (hasWeapon && outfit.Count == 0) return;

        try
        {
            int quality = 20 + 20 * (int)ProstheticRules.Of(FactionOf(cold)) + Math.Clamp(rival.Returns, 0, 5) * 2;
            var builder = assemble.Invoke([data]);
            bool changed = false;
            if (!hasWeapon)
                foreach (var entry in record.GetReferences("weapons"))
                {
                    if (entry.Values.Value0 <= 0 || data.Items.Create(entry.TargetStringId, 1, quality) is not { Type: FcsRecordType.Weapon } weapon) continue;
                    weapon.Level = quality;
                    if (changed = PutOn(weapon)) break;
                }
            foreach (string piece in outfit)
                if (data.Items.Create(piece, 1, quality) is { Type: FcsRecordType.Armour } item && !kit.Items.Any(i => i.Section == item.EquipmentSection))
                    changed |= PutOn(item);
            if (changed) refreshKit.Invoke(builder, [cold]);

            bool PutOn(ItemInstance item) =>
                (equipFor is not null ? equipFor.Invoke(null, [kit, item, cold]) : equipLegacy!.Invoke(null, [kit, item])) is true;
        }
        catch (Exception e) { LwMod.Log($"rivals: could not replace missing equipment ({e.GetBaseException().Message})"); }
    }

    /// <summary>One piece for each place a character of this record wears something. A coat is always among them where they own one, as before.</summary>
    List<string> Outfit(GameRecord record)
    {
        var pieces = new List<string>();
        var worn = record.GetReferences("clothing").Where(r => r.Values.Value0 != 0 && r.Values.Value1 > 0)
            .Select(r => (Ref: r, Item: data!.Db.Find(r.TargetStringId))).Where(r => r.Item is not null);
        foreach (var place in worn.GroupBy(r => r.Item!.GetInt("slot", (int)AttachSlot.Body)))
        {
            var options = place.Key == (int)AttachSlot.Body && place.Any(r => r.Ref.Values.Value0 > 0) ? place.Where(r => r.Ref.Values.Value0 > 0) : place;
            var likeliest = options.MaxBy(r => r.Ref.Values.Value1);
            if (likeliest.Ref.Values.Value0 > 0) pieces.Add(likeliest.Ref.TargetStringId);
        }
        return pieces;
    }
}
