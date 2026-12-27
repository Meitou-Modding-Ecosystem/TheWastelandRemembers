// Charms worn in TWR's own neck section, moved to the neck slot of the mod that has it (Extra Inventory Sections). Only registered when such a
// mod is loaded (Trophies.AddSlot): our section is then out of the window, so anything still in it (worn before that mod was added, or in a
// save from a build that showed both) would be worn where nobody can see it or take it off.
using System.Runtime.CompilerServices;
using Meitou.Simulation;
using Meitou.Simulation.Items;

namespace LivingWasteland.MeitouMod;

internal sealed class NeckHandover : ITickSystem
{
    readonly ConditionalWeakTable<ItemInstance, object> told = new();

    public void SlowWorld(World world)
    {
        // everyone loaded, not only the squad: a body or a prisoner can wear one too, and people load as the squad travels
        if (world.Tick % 30 != 8) return;
        string? owner = Trophies.OwnerSection;
        if (owner == Trophies.Section) return;
        var table = world.Characters;
        for (int i = 0; i < table.HighWater; i++)
        {
            if (table.Cold(i) is not { Inventory: { } bag } character) continue;
            if (bag.Items.Find(item => item.Section == Trophies.Section) is not { } charm) continue;
            Move(world, character, bag, charm, owner);
        }
    }

    /// <summary>To the other mod's neck slot; to the bag when that's taken or missing; left where it is when there's no room either (it
    /// stays saved there, and the next pass tries again).</summary>
    void Move(World world, CharacterCold character, Inventory bag, ItemInstance charm, string? owner)
    {
        if (owner is not null && !bag.Items.Exists(item => item.Section == owner))
        {
            charm.Section = owner;
            charm.X = charm.Y = 0;
            LwMod.Log($"trophies: {character.Name}'s {charm.Name} moved to the neck slot ({owner})");
            return;
        }
        int at = bag.Items.IndexOf(charm);
        bag.Items.RemoveAt(at);
        if (InventoryCompat.Add(bag, charm))
        {
            LwMod.Log($"trophies: {character.Name}'s {charm.Name} moved to the bag ({(owner is null ? "no neck slot" : "the neck slot is taken")})");
            return;
        }
        bag.Items.Insert(at, charm);
        charm.Section = Trophies.Section;
        charm.X = charm.Y = 0;
        if (told.TryGetValue(charm, out _)) return;
        told.Add(charm, charm);
        LwMod.Log($"trophies: {character.Name}'s {charm.Name} has nowhere to go (neck slot and bag full); kept, trying again");
        if (character.IsPlayer) world.PostShown($"{character.Name} has no room in the bag for the {charm.Name}. Make some and it will turn up.");
    }
}
