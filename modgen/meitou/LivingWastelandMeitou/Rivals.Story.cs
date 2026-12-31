// A rival's story carries from one meeting to the next (roadmap 2.199, the user, 2026-12-28).
// Their limb: Meitou drops it as an item where it came off and says whose stump it fell from (GroundItem.Fall, newer than our 0.17.3 floor, so by
// reflection; without it nobody keeps a limb). It is marked while it lies there. When the rival gets away and it's still on the ground, they
// have it, and it is in their pack from the next hunt on. Looted off them, they say something once: on waking if the squad is still by, else at
// the next meeting while the squad still carries it.
// The squad: whoever fought them before says who's coming, once a hunt, before the rival's own line.
using System.Numerics;
using System.Reflection;
using Meitou.Data.Characters;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public sealed partial class RivalsSystem
{
    const float NearOnWaking = 400, Earshot = 600, SeenFrom = 1200, SeenBy = 1500;    // world units, ten to the metre
    const int FacedMost = 24;
    static readonly PropertyInfo? fall = typeof(GroundItem).GetProperty("Fall");
    static readonly PropertyInfo? fallOf = Nullable.GetUnderlyingType(fall?.PropertyType ?? typeof(int))?.GetProperty("Character");
    bool limbsNamed;            // names aren't saved with an item, only the mark: given again once after a load

    internal static bool KeepsLimbs => fallOf?.PropertyType == typeof(CharacterId) && ItemUses.HasTags;

    /// <summary>A rival's limb lies where it came off: marked, so it can be found again and says whose it is, whoever ends up with it.</summary>
    void MarkLimb(World world, Rival r, CharacterId id, CharacterCold cold, Hurt h)
    {
        if (!KeepsLimbs || r.Limb is not (LimbStory.None or LimbStory.Said) || !h.Limb || cold.Race is not { } race) return;
        foreach (var lying in world.GroundItems.All)
        {
            if (fall!.GetValue(lying) is not { } from || fallOf!.GetValue(from) is not CharacterId owner || owner != id) continue;
            int slot = race.SeveredLimbs.Where(l => l.TargetStringId == lying.Item.Record).Select(l => l.Slot).FirstOrDefault(-1);
            if (slot < 0 || !(slot < 2 ? h.Arm : h.Leg)) continue;
            var deeds = LwDeeds.For(world);
            string by = h.LimbBy.Length > 0 ? deeds?.Record.Display(h.LimbBy) ?? h.LimbBy : "";
            var mark = new LimbMark(LimbOwner(r), slot, by, TownNames.Clean(deeds?.TownAt(lying.Position).Town ?? ""), GameDay.FromHours(world.GameHours));
            if (!ItemUses.SetTag(lying.Item, mark.Write())) return;
            KeepsakeBook.SetName(lying.Item, LineLanguage.Shown(mark.Name));
            (r.Limb, r.LimbRecord, r.LimbTag) = (LimbStory.Lying, lying.Item.Record, mark.Write());
            LwMod.Log($"rivals: {mark.Name} lies where it fell ({mark.Lost})");
            return;
        }
    }

    internal static int Keepers = RivalStoryRules.Keepers;           // tests set it
    static bool KeepsTheirs(Rival r) => Spread(r.Name + ":limb", 0, 100) < Keepers;

    static string LimbOwner(Rival r) => RivalRules.HasEpithet(r.Name) && FirstWord(r.Name) is { } first ? first : r.Name;

    /// <summary>The rival got away with nobody of the squad about: a limb still lying there goes with them.</summary>
    void FetchLimb(World world, Rival r)
    {
        if (r.Limb != LimbStory.Lying || !KeepsTheirs(r)) return;       // left where it is: the squad may still pick it up (Story)
        if (world.GroundItems.All.FirstOrDefault(g => g.Item.Record == r.LimbRecord && ItemUses.Tag(g.Item) == r.LimbTag) is not { } lying)
        {
            r.Limb = SquadCarries(world, r) ? LimbStory.Looted : LimbStory.None;      // else a dog has it
            LwMod.Log($"rivals: {r.Name} looked for their limb and {(r.Limb == LimbStory.Looted ? "the squad has it" : "it was gone")}");
            return;
        }
        world.GroundItems.Take(lying.Id);
        r.Limb = LimbStory.Kept;
        LwMod.Log($"rivals: {r.Name} took their own limb along");
    }

    /// <summary>In their pack for the hunt.</summary>
    void PackLimb(Rival r, CharacterCold cold)
    {
        if (r.Limb != LimbStory.Kept || cold.Inventory is not { } bag || LimbMark.Read(r.LimbTag) is not { } mark || data?.Items.Create(r.LimbRecord) is not { } limb) return;
        string kept = (mark with { Kept = true }).Write();
        if (!ItemUses.SetTag(limb, kept)) return;
        KeepsakeBook.SetName(limb, LineLanguage.Shown(mark.Name));
        if (!InventoryCompat.Add(bag, limb))
        {
            LwMod.Log($"rivals: no room in {r.Name}'s pack for their limb");
            return;                                   // tried again at the next hunt
        }
        (r.Limb, r.LimbTag) = (LimbStory.Carried, kept);
        LwMod.Log($"rivals: {r.Name} carries their own limb");
    }

    /// <summary>Whoever of the squad (its animals too) has <paramref name="r"/>'s limb in a pack.</summary>
    static bool SquadCarries(World world, Rival r)
    {
        var table = world.Characters;
        for (int s = 0; s < table.HighWater; s++)
            if (table.Next[s].Alive && table.Cold(s) is { IsPlayer: true, Inventory: { } bag } && bag.All().Any(i => i.Record == r.LimbRecord && ItemUses.Tag(i) == r.LimbTag)) return true;
        return false;
    }

    /// <summary>Marked limbs get their names back: everybody's straight after a load, the squad's (who may come into view later) at every pass.</summary>
    void NameLimbs(World world)
    {
        if (!KeepsLimbs) return;
        var table = world.Characters;
        for (int s = 0; s < table.HighWater; s++)
            if (table.Next[s].Alive && table.Cold(s) is { Inventory: { } bag } cold && (!limbsNamed || cold.IsPlayer))
                foreach (var item in bag.All()) Name(item);
        if (!limbsNamed)
            foreach (var lying in world.GroundItems.All) Name(lying.Item);
        limbsNamed = true;

        static void Name(ItemInstance item)
        {
            if (LimbMark.Read(ItemUses.Tag(item)) is { } mark) KeepsakeBook.SetName(item, LineLanguage.Shown(mark.Name));
        }
    }

    /// <summary>Who of the squad has fought this rival: they'll know them again.</summary>
    static void Face(World world, Rival r)
    {
        if (LwDeeds.For(world) is { } deeds)
            foreach (string who in deeds.Record.Fighters.Order(StringComparer.Ordinal))
                if (r.Faced.Count < FacedMost && !r.Faced.Contains(who)) r.Faced.Add(who);
    }

    /// <summary>One pass over a rival who is in the world: the limb the squad took, and the squad seeing them come.</summary>
    void Story(World world, Rival r, CharacterCold cold)
    {
        var table = world.Characters;
        bool hunting = r.Phase == Phase.Hunting;
        if ((r.Limb == LimbStory.Carried || r.Limb == LimbStory.Lying && hunting) && SquadCarries(world, r))
        {
            r.Limb = LimbStory.Looted;
            LwMod.Log($"rivals: the squad has {r.Name}'s limb");
        }
        if (!hunting && r.Limb != LimbStory.Looted || LwMod.Settings.Talk <= 0 || !table.TryResolveNext(r.Id, out int me)) return;
        bool awake = cold.Medical is { Dead: false, Incapacitated: false } && cold is { InCombat: false, IsImprisoned: false, CarriedBy.IsNone: true } && !Sleep.Is(world, r.Id);
        if (!awake) return;
        var at = table.Next[me].Position;
        var mates = new List<(float D, CharacterId Id, CharacterCold Cold)>();
        for (int s = 0; s < table.HighWater; s++)
            if (Anniversaries.CanSpeak(world, s) is { } mate && Vector3.Distance(table.Next[s].Position, at) is var d && d <= SeenBy) mates.Add((d, table.IdOf(s), mate));
        if (mates.Count == 0) return;
        float near = mates.Min(m => m.D);
        ulong roll = (ulong)SquadRecord.StableHash(r.Name) + (ulong)(r.Returns + r.Wins);

        if (r.Limb == LimbStory.Looted && near <= (hunting ? Earshot : NearOnWaking) && LimbMark.Read(r.LimbTag) is { } mark && (hunting || mark.Kept) && !Speech.Wordless(world, r.Id))
        {
            bool still = SquadCarries(world, r);
            if (hunting || still) r.Limb = LimbStory.Said;       // sold, dropped or put away: their usual line instead
            if (still)
            {
                string line = hunting ? RivalStoryRules.Meeting(mark.Slot < 2, roll) : RivalStoryRules.Waking(mark.Slot < 2, roll);
                Speech.Say(world, r.Id, line);
                if (hunting) Pursuit.LineSaid(world, cold.SquadId);
                LogTally.Add("rival limb lines");
                LwMod.Log($"rivals: {r.Name}: \"{line}\"");
            }
        }
        if (!hunting || r.Spotted || near > SeenFrom || LwDeeds.For(world) is not { } deeds) return;
        foreach (var (_, id, mate) in mates.OrderBy(m => m.D).ThenBy(m => m.Id.Slot))
        {
            if (!r.Faced.Contains(deeds.Who(world, id, mate)) || Speech.Wordless(world, id) || Speech.Speaking(world, id)) continue;
            r.Spotted = true;
            string line = r.Counting ? TallyRules.SeenComing(r.Name, roll) : RivalStoryRules.SeenComing(r.Name, r.Defeats > 0 || r.Let != LetBe.None, r.LastWon, r.Returns, r.Grudge.StartsWith("lost an arm", StringComparison.Ordinal), roll,
                r.Let == LetBe.Bandaged);
            Speech.Say(world, id, line);
            LogTally.Add("rivals seen coming");
            LwMod.Log($"rivals: {mate.Name} sees {r.Name} coming: \"{line}\"");
            return;
        }
    }

    const int StoryTag = 0x4C525359;   // "LRSY"

    /// <summary>Of one who is done with the squad: whether they're still walking off. Nobody sees them coming any more.</summary>
    static bool SpottedOrLeaving(Rival r) => r.Phase == Phase.Settled ? r.Escaping : r.Spotted;

    void WriteStory(BinaryWriter w)
    {
        if (!rivals.Any(r => r.Limb != LimbStory.None || r.Faced.Count > 0 || r.LastWon || r.Let != LetBe.None || r.Spent || r.Beaten > 0 || r.Quit != Quit.No)) return;
        w.Write(StoryTag);
        foreach (var r in rivals)
        {
            w.Write((byte)r.Limb); w.Write(r.LimbRecord); w.Write(r.LimbTag); w.Write(SpottedOrLeaving(r)); w.Write(r.LastWon);
            w.Write((byte)r.Let); w.Write((byte)r.Mind); w.Write(r.Spent); w.Write(r.Beaten); w.Write((byte)r.Quit);
            w.Write(r.Faced.Count);
            foreach (string who in r.Faced) w.Write(who);
        }
    }

    void ReadStory(BinaryReader rd)
    {
        limbsNamed = false;
        if (!ReadTag(rd, StoryTag, rivals.Count * 17))
        {
            // saved before any of this was kept: the beatings it does have on record (Defeats: only those who may join), if they never won. Coming
            // back proves nothing, they may only have run
            foreach (var r in rivals) r.Beaten = r.Wins == 0 ? Math.Min(r.Defeats, RivalStoryRules.Enough - 1) : 0;
            return;
        }
        foreach (var r in rivals)
        {
            (r.Limb, r.LimbRecord, r.LimbTag, r.Spotted, r.LastWon) = ((LimbStory)rd.ReadByte(), rd.ReadString(), rd.ReadString(), rd.ReadBoolean(), rd.ReadBoolean());
            (r.Let, r.Mind, r.Spent) = ((LetBe)rd.ReadByte(), (Mind)rd.ReadByte(), rd.ReadBoolean());
            (r.Beaten, r.Quit) = (rd.ReadInt32(), (Quit)rd.ReadByte());
            if (r.Phase == Phase.Settled) r.Escaping = r.Spotted;       // seen off again, if they were still about
            for (int n = rd.ReadInt32(); n > 0; n--) r.Faced.Add(rd.ReadString());
        }
    }

    void HashStory(ref StateHasher h)
    {
        foreach (var r in rivals)
        {
            if (r.Limb == LimbStory.None && r.Faced.Count == 0 && !r.Spotted && !r.LastWon && r.Let == LetBe.None && !r.Spent && r.Beaten == 0 && r.Quit == Quit.No) continue;
            h.Add((int)r.Limb); h.Add(SpottedOrLeaving(r) ? 1 : 0); h.Add(r.LastWon ? 1 : 0); h.Add((int)r.Let); h.Add((int)r.Mind); h.Add(r.Spent ? 1 : 0); h.Add(r.Beaten); h.Add((int)r.Quit); h.Add(SquadRecord.StableHash(r.LimbTag));
            foreach (string who in r.Faced) h.Add(SquadRecord.StableHash(who));
        }
    }
}
