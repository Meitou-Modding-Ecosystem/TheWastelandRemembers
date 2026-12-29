// Cave outlaws (roadmap 2.132, the user's idea): named outlaws who live in one of Excavation's caves and are only in the world with that mod loaded.
//
// They are in no region's list of wandering squads. From the fourth day, once an empty cave of their region is known (Excavation makes caves as players
// come near) and nobody is about, one is claimed and their squad is put on the floor of its deepest room, held there. Until then nobody
// talks of them, no job is offered and the Atlas knows nothing: the "news reach" and "reach" conditions of their lines ask DistanceToGround and Unsettled.
// The claim is made again every game day; when the cave is lost (somebody lives there, it's gone) they move to another. Whoever dies, is caught or joins the
// squad gives the cave back. The camp book holds the entrance, which is what marks and directions should point at; where the squad stands is in `homes`.
using System.Numerics;
using Meitou.Simulation;
using Meitou.Data.Gameplay;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingWasteland.MeitouMod;

public sealed partial class OutlawCampsSystem
{
    /// <summary>By character record: the camps' index may shift between builds, and this one says whose cave it is.</summary>
    readonly SortedDictionary<string, CaveHome> homes = new(StringComparer.Ordinal);
    readonly HashSet<string> placedInCave = [];              // whose squad this session has found in the world
    readonly Dictionary<int, double> caveLostAt = [];        // outlaw index -> game hour the squad was found gone (not saved)
    readonly SortedDictionary<string, CaveHome> leftCaves = new(StringComparer.Ordinal);   // by cave: what still stands where they lived
    string caveSummary = "";

    /// <summary>A cave outlaw who has no cave: as good as not in the world.</summary>
    internal bool Unsettled(CampCode o) => o.Cave && !homes.ContainsKey(o.Character);

    internal bool Unsettled(int index) => outlaws.FirstOrDefault(o => o.Index == index) is { } o && Unsettled(o);

    internal CaveHome? HomeOf(string character) => homes.GetValueOrDefault(character);

    /// <summary>Whether somebody stands in this outlaw's cave (the condition on what the outlaw says about it).</summary>
    internal bool InTheirCave(int index, Vector3 at) =>
        outlaws.FirstOrDefault(o => o.Index == index) is { } o && homes.TryGetValue(o.Character, out var home) && CaveRules.Indoors(home, at.X, at.Z);

    void CavePass(World world, PopulationSystem pop, PopulationData d)
    {
        IReadOnlyList<CaveRow>? caves = null;
        List<(float X, float Z)>? players = null;
        int settled = 0, all = 0;
        bool loaded = ExcavationLink.Loaded;
        foreach (var o in outlaws)
        {
            if (!o.Cave) continue;
            all++;
            if (HeldTruth.Unsettled(world, o.Character)) continue;
            var home = homes.GetValueOrDefault(o.Character);
            string? left = world.Uniques.StateOf(o.Character) != UniqueState.Alive ? $"is {world.Uniques.StateOf(o.Character).ToString().ToLowerInvariant()}"
                : JoinedPlayer(world, o) ? "rides with you now" : InChains(o.Character) ? "is in chains" : !loaded ? "has no caves to live in (Excavation isn't loaded)" : null;
            if (left is not null)
            {
                if (home is not null) LeaveCave(world, o, home, left);
                if (!loaded && world.Uniques.StateOf(o.Character) == UniqueState.Alive && !InChains(o.Character) && !JoinedPlayer(world, o))
                    Withdraw(world, o, PlayerPositions(world));
                continue;
            }
            players ??= PlayerPositions(world);
            if (home is not null && CaveRules.ClaimDue(home.Claimed, world.GameHours))
            {
                caves ??= ExcavationLink.Caves();
                if (caves.Count > 0)                         // none at all: that mod's world isn't up yet, and nothing can be said
                {
                    if (caves.Any(c => c.Id == home.Cave) && ExcavationLink.Take(home.Cave))
                        homes[o.Character] = home = home with { Claimed = world.GameHours };
                    else
                    {
                        LwMod.Log($"cave outlaws: {o.Name} lost {home.Cave}; another is looked for");
                        foreach (var t in OpenTargets(world).Where(t => t.Outlaw.Index == o.Index)) LwState.For(world).Core.Forget(WordKey(t.Contract));      // told anew once they've moved
                        ForgetCave(o);
                        home = null;
                    }
                }
            }
            if (home is null)
            {
                if (Withdraw(world, o, players)) continue;   // still about from the cave they lost: gone first, then somewhere new
                if (!CaveRules.MaySettle(world.GameHours)) continue;
                caves ??= ExcavationLink.Caves();
                var ground = CellsOf(d, o);
                if (CaveRules.Pick(caves, o.Name, c => ground.Contains(CampRules.CellOf(c.X, c.Z)) && homes.Values.All(h => h.Cave != c.Id) && !leftCaves.ContainsKey(c.Id),
                        c => CampRules.MayMove((c.X, c.Z), (c.InsideX, c.InsideZ), players)) is not { } cave || !ExcavationLink.Take(cave.Id)) continue;
                home = new CaveHome(cave.Id, cave.X, cave.Z, cave.InsideX, cave.InsideZ, world.GameHours);
                homes[o.Character] = home = home with { Pieces = Dress(world, d, o, home) };
                book.Set(o.Index, new CampEntry(cave.X, cave.Z, 0, 0));
                LwMod.Log($"cave outlaws: {o.Name} moved into {cave.Id} ({cave.Kind}), way in at {cave.X:0} {cave.Z:0}, day {world.GameHours / 24:0.0}");
            }
            settled++;
            if (book.Get(o.Index) is null) book.Set(o.Index, new CampEntry(home.X, home.Z, 0, 0));
            KeepInCave(world, pop, d, o, home, players);
            PlaceGuests(world, pop, d, o, home, players);
            // with moving camps on or off: an open job on them says where the way in is
            var jobs = OpenTargets(world).Where(t => t.Outlaw.Index == o.Index).Select(t => t.Contract).ToList();
            if (jobs.Count > 0) Word(world, LwState.For(world).Core, jobs, o, home.X, home.Z, placed: false);
        }
        ClearLeftCaves(world);
        if (all > 0) caveSummary = loaded ? $"; {settled} of {all} cave outlaws have a cave" : "";
    }

    void KeepInCave(World world, PopulationSystem pop, PopulationData d, CampCode o, CaveHome home, List<(float X, float Z)> players)
    {
        var spot = (home.InsideX, home.InsideZ);
        var platoon = Find(world, o, null);
        if (platoon is not null && Remade(world, o, platoon, players))
        {
            platoon = null;
            placedInCave.Remove(o.Character);
        }
        if (platoon is null)
        {
            if (LoadedElsewhere(world, o) || !CampRules.MayMove((home.X, home.Z), spot, players)) return;
            // seen this session and gone since: a day before they gather again. Missing from a loaded save: placed again at once
            if (!CampRules.MayRemake(caveLostAt, placedInCave.Remove(o.Character), o.Index, world.GameHours)) return;
            if (Make(world, pop, d, o, spot, 0) is not null)
                LwMod.Log($"cave outlaws: {o.Name}'s people placed in {home.Cave} at {spot.InsideX:0} {spot.InsideZ:0}, day {world.GameHours / 24:0.0}");
            return;
        }
        placedInCave.Add(o.Character);
        platoon.Persistent = true;
        Visit(world, o, platoon, Pursuit.Players(world));
        if (platoon.State == PlatoonState.Loaded)
        {
            Pin(world, platoon, new CampEntry(spot.InsideX, spot.InsideZ, 0, 0));
            SendHome(world, platoon, home);
            LayNote(world, d, o, home);
            return;
        }
        if (platoon.State != PlatoonState.Unloaded) return;
        platoon.Job = Meitou.Simulation.Ai.PlatoonJob.None;
        platoon.WaitLeft = HoldStill;
        var at = (platoon.Position.X, platoon.Position.Y);
        if (Vector2.Distance(platoon.Position, new Vector2(spot.InsideX, spot.InsideZ)) <= CaveRules.Strayed || !CampRules.MayMove(at, spot, players)) return;
        platoon.Position = new Vector2(spot.InsideX, spot.InsideZ);
        LwMod.Log($"cave outlaws: {o.Name}'s people went back into {home.Cave} from {at.X:0} {at.Y:0}");
    }

    World? dressed;                                          // whose boxes a save looks into: Write isn't told

    /// <summary>
    /// The homes with what is in their boxes now. Meitou writes that down for every box but on a load gives it back only to a player's own (seen on the
    /// bench, 2026-12-29: Harrigan's food was gone after a load). <see cref="CaveHome.Kept"/> itself holds what a load hasn't put back yet.
    /// </summary>
    IReadOnlyDictionary<string, CaveHome> WithStores(IReadOnlyDictionary<string, CaveHome> of) =>
        of.ToDictionary(h => h.Key, h => h.Value with { Kept = [.. h.Value.Kept, .. dressed is { } world ? CaveDressing.Held(world, h.Value) : []] });

    void GiveBackStores(World world)
    {
        foreach (var caves in new[] { homes, leftCaves })
            foreach (var (key, home) in caves.ToList())
                if (home.Kept.Count > 0 && CaveDressing.GiveBack(world, data, home) is var left && left.Count != home.Kept.Count)
                    caves[key] = home with { Kept = left };
    }

    static ulong GuestKey(CampCode o) => Rng.StableHash("lw:cave guests:" + o.Name);

    /// <summary>The cages the helper put up there that hold nobody.</summary>
    static List<Meitou.Simulation.Locks.Fixture> FreeCages(World world, CaveHome home) =>
        [.. home.Pieces.Select(world.Fixtures.Find).OfType<Meitou.Simulation.Locks.Fixture>()
            .Where(f => f.Kind == Meitou.Simulation.Locks.FixtureKind.Cage && Meitou.Simulation.Locks.FixtureRegistry.IsFree(world.Characters, f))];

    /// <summary>
    /// The people Hettie Crale has locked up (the user, 2026-12-28), as many as she has cages: brought in with nobody near, once. A save drops a squad
    /// that never loaded, so until they've been in their cages they're brought in again.
    /// </summary>
    void PlaceGuests(World world, PopulationSystem pop, PopulationData d, CampCode o, CaveHome home, List<(float X, float Z)> players)
    {
        if (o.Guests is not { } squad || home.GuestsHeld) return;
        ulong key = GuestKey(o);
        if (world.Platoons.All.FirstOrDefault(p => p is { Dead: false } && p.Key == key) is { } there)
        {
            if (there.State == PlatoonState.Unloaded) { there.Persistent = true; there.Job = Meitou.Simulation.Ai.PlatoonJob.None; there.WaitLeft = HoldStill; }
            return;
        }
        var spot = (home.InsideX, home.InsideZ);
        int cages = home.Pieces.Count(id => world.Buildings.Find(id) is { } site && IsCage(d, site.Record));
        if (cages == 0 || !CampRules.MayMove((home.X, home.Z), spot, players)) return;
        if (MakeSquad(world, pop, d, o.Name + "'s guests", squad, key, spot, total => Math.Min(total, cages)) is { } made)
            LwMod.Log($"cave outlaws: {made.Size} people brought to {o.Name}'s {cages} cages in {home.Cave}");
    }

    static bool IsCage(PopulationData d, string record) =>
        d.Db.Find(record) is { } r && r.GetReferences("functionality") is [var f, ..] && d.Db.Find(f.TargetStringId)?.GetInt("function", -1) == Meitou.Data.World.TownBuildings.CageFunction;

    /// <summary>
    /// Into the cages as soon as they're in the world, before anybody has crossed the cave to them. Held as the game holds a town's own prisoners: with no
    /// sentence, so nobody lets them out but whoever opens the cage (<c>Kidnapped</c>).
    /// </summary>
    void CageGuests(World world)
    {
        foreach (var o in outlaws)
        {
            if (o.Guests is null || !homes.TryGetValue(o.Character, out var home) || home.GuestsHeld) continue;
            ulong key = GuestKey(o);
            if (world.Platoons.All.FirstOrDefault(p => p is { Dead: false, State: PlatoonState.Loaded } && p.Key == key) is not { } platoon ||
                world.Squads.Find(platoon.SquadId) is not { Members.Count: > 0 } squad) continue;
            var cages = FreeCages(world, home);
            if (cages.Count == 0) continue;                  // their locks aren't in the world yet
            int held = 0;
            var people = squad.Members.ToList();             // the game may move whoever sits in a cage to a squad of their own
            foreach (var id in people)
                if (held < cages.Count && world.Fixtures.Imprison(world, id, cages[held]) && world.Characters.TryResolveNext(id, out int s) && world.Characters.Cold(s) is { } cold)
                {
                    cold.Kidnapped = true;
                    held++;
                }
            if (held == 0) continue;
            homes[o.Character] = home with { GuestsHeld = true };
            LwMod.Log($"cave outlaws: {held} of {people.Count} people locked in {o.Name}'s cages in {home.Cave}");
        }
    }

    /// <summary>With the cave given up and nobody near, whoever was still locked up there gets out and is gone: they'd hold the cave for good.</summary>
    void LetGuestsGo(World world, (float X, float Z) spot)
    {
        foreach (var o in outlaws)
            if (o.Guests is { } squad)
                foreach (var p in world.Platoons.All.Where(p => p is { Dead: false, State: PlatoonState.Unloaded } && p.TemplateId == squad &&
                             Vector2.Distance(p.Position, new(spot.X, spot.Z)) < CaveRules.Strayed).ToList())
                    if (world.Platoons.Remove(p.Id)) LwMod.Log($"cave outlaws: whoever was left in {o.Name}'s cages got out");
    }

    readonly Dictionary<string, bool> greeted = [];          // who has spoken to the squad this visit, and whether they were in their cave then

    /// <summary>
    /// A cave outlaw speaks up when the squad is upon them, once, and once more if the fight takes them outside (Dol-Ket has never seen the
    /// sky). Meitou says "I see an enemy" only for a faction at war with the player's, and Dust Bandits rob people they aren't at war with: on
    /// the bench Hettie Crale fought a whole fight without a word.
    /// </summary>
    void Greet(World world, List<(float X, float Z)> players)
    {
        if (world.Systems.OfType<Meitou.Simulation.Dialogue.DialogueSystem>().FirstOrDefault() is not { } talk) return;
        var table = world.Characters;
        foreach (var o in outlaws)
        {
            if (!o.Cave || !homes.TryGetValue(o.Character, out var home)) continue;
            if (!players.Any(p => Vector2.Distance(new Vector2(p.X, p.Z), new Vector2(home.InsideX, home.InsideZ)) <= CaveRules.VisitRange)) { greeted.Remove(o.Character); continue; }
            if (Find(world, o, null) is not { State: PlatoonState.Loaded } platoon || world.Squads.Find(platoon.SquadId) is not { } squad) continue;
            foreach (var id in squad.Members)
            {
                if (!table.TryResolveNext(id, out int s) || table.Cold(s) is not { IsPlayer: false, SlaveState: 0, IsImprisoned: false, Medical: not { Incapacitated: true } } me
                    || me.RecordId != o.Character) continue;
                var at = table.Next[s].Position;
                bool inside = CaveRules.Indoors(home, at.X, at.Z);
                if (greeted.TryGetValue(o.Character, out bool was) && was == inside) break;
                if (Noticed(world, s, at) is not { } whom) break;
                if (TalkPacer.Exempt(() => talk.FireEvent(world, id, whom, SeesEnemy))) greeted[o.Character] = inside;
                break;
            }
        }
    }

    const int SeesEnemy = 66;                                // EV_I_SEE_ENEMY_PLAYER

    /// <summary>The nearest of the players' people this one senses now, within speaking range.</summary>
    static CharacterId? Noticed(World world, int slot, Vector3 at)
    {
        if (world.Systems.OfType<Meitou.Simulation.Aggro.AggroSystem>().FirstOrDefault()?.SensesOf(slot) is not { } senses) return null;
        var table = world.Characters;
        CharacterId? best = null;
        float nearest = CaveRules.SpeakRange;
        foreach (var e in senses.Entries)
        {
            if (!e.Now || !table.TryResolveNext(new CharacterId(e.Target, e.Generation), out int t) || table.Cold(t) is not { IsPlayer: true, Medical: not { Incapacitated: true } }) continue;
            float d = Vector3.Distance(table.Next[t].Position, at);
            if (d > nearest) continue;
            (best, nearest) = (table.IdOf(t), d);
        }
        return best;
    }

    /// <summary>Whoever a fight took outside walks back in once it's over.</summary>
    static void SendHome(World world, Platoon platoon, CaveHome home)
    {
        if (world.Squads.Find(platoon.SquadId) is not { } squad) return;
        var table = world.Characters;
        foreach (var id in squad.Members)
        {
            // only somebody with nothing to do: an order in the middle of a chase called Dol-Ket off the man he was after (the bench)
            if (!table.TryResolveNext(id, out int s) || !table.Next[s].Alive || table.Next[s].Task != (byte)Meitou.Simulation.Movement.CharacterTask.Idle ||
                table.Cold(s) is not { IsPlayer: false, InCombat: false, Medical: not { Incapacitated: true } }) continue;
            var at = table.Next[s].Position;
            if (CaveRules.Indoors(home, at.X, at.Z)) continue;
            AiCompat.OrderWalk(world, id, new Vector3(home.InsideX, CaveDressing.Ground(world)?.Invoke(home.InsideX, home.InsideZ) ?? at.Y, home.InsideZ));
        }
    }

    IReadOnlyList<string> Dress(World world, PopulationData d, CampCode o, CaveHome home)
    {
        try
        {
            var made = CaveDressing.Furnish(world, d, o, home, OwnerOf(d, o));
            int wanted = (o.Furniture?.Count ?? 0) + (o.Lamp is null ? 0 : 1);
            if (wanted > 0) LwMod.Log($"cave outlaws: {made.Count} of {wanted} of {o.Name}'s things stand in {home.Cave}");
            return made;
        }
        catch (Exception e)                                  // furniture is a nicety: an outlaw in a bare cave beats none
        {
            LwMod.Log($"cave outlaws: {o.Name}'s cave stays bare ({e.GetBaseException().Message})");
            return [];
        }
    }

    static int OwnerOf(PopulationData d, CampCode o) =>
        d.Db.Find(o.Squad) is { } record && SquadTemplate.From(record).Faction is { } f ? d.FactionIndex(f) : -1;

    /// <summary>
    /// Their note, and what else lies about, once their people are in the world. The game clears loose things away with the land around them, so they're laid
    /// out on every visit until the note has been picked up.
    /// </summary>
    void LayNote(World world, PopulationData d, CampCode o, CaveHome home)
    {
        if (o.Note is not { } note || home.NoteTaken) return;
        if (CaveDressing.Lies(world, home, note)) return;
        // only somebody of the squad having it says so. Gone from the ground proves nothing: walk away, and the game clears the land a moment before the
        // people on it (from a review of the code: one visit without touching it, and it never lay there again)
        if (LwMod.SquadCarries(world, note) > 0)
        {
            homes[o.Character] = home with { NoteTaken = true };
            LwMod.Log($"cave outlaws: {o.Name}'s note was picked up");
            return;
        }
        if (!CaveDressing.Lay(world, d, home, note, 1, 0)) return;
        int turn = 1;
        foreach (var goods in o.Goods ?? [])
            for (int i = 0; i < goods.Count; i++) CaveDressing.Lay(world, d, home, goods.Item, 1, turn++);
    }

    /// <summary>
    /// A cave outlaw with no cave isn't left walking about: their squad leaves the world as soon as nobody is near to see it. True while it's still there.
    /// </summary>
    bool Withdraw(World world, CampCode o, List<(float X, float Z)> players)
    {
        if (Find(world, o, null) is not { } p) return LoadedElsewhere(world, o);
        var at = (p.Position.X, p.Position.Y);
        if (p.State != PlatoonState.Unloaded || !CampRules.MayMove(at, at, players) || !world.Platoons.Remove(p.Id)) return true;
        placedInCave.Remove(o.Character);
        LwMod.Log($"cave outlaws: {o.Name} has no cave, and is out of the world until there is one");
        return false;
    }

    /// <summary>Takes down what stands in caves they left, once nobody is near and nobody sits in a cage or sleeps in a bed there.</summary>
    void ClearLeftCaves(World world)
    {
        if (leftCaves.Count == 0) return;
        var players = PlayerPositions(world);
        foreach (var (key, home) in leftCaves.ToList())
        {
            var spot = (home.InsideX, home.InsideZ);
            if (!CampRules.MayMove((home.X, home.Z), spot, players)) continue;
            LetGuestsGo(world, spot);
            if (AnyoneAt(world, spot)) continue;
            int gone = CaveDressing.Clear(world, home, (int)home.Claimed);
            leftCaves.Remove(key);
            LwMod.Log($"cave outlaws: {gone} of {home.Pieces.Count} things taken out of {home.Cave}, where nobody of ours lives now");
        }
    }

    static bool AnyoneAt(World world, (float X, float Z) spot)
    {
        var hot = world.Characters.Previous;
        for (int s = 0; s < hot.Length; s++)
            if (hot[s].Alive && Near(hot[s].Position.X, hot[s].Position.Z)) return true;
        return world.Platoons.All.Any(p => p is { Dead: false } && Near(p.Position.X, p.Position.Y));

        bool Near(float x, float z) => Vector2.Distance(new(x, z), new(spot.X, spot.Z)) < CaveRules.Strayed;
    }

    void ForgetCave(CampCode o)
    {
        // the furniture's owner takes the claim's place: there's no claim on a cave they left
        if (homes.TryGetValue(o.Character, out var home) && home.Pieces.Count > 0 && data is not null)
            leftCaves[home.Cave] = home with { Claimed = OwnerOf(data, o) };
        homes.Remove(o.Character);
        book.Remove(o.Index);
        pinned.Clear();                                      // whoever moves is pinned to the new spot
    }

    /// <summary>Gives the cave back, and what is left of the squad to the world.</summary>
    void LeaveCave(World world, CampCode o, CaveHome home, string why)
    {
        ExcavationLink.Release(home.Cave);
        ForgetCave(o);
        placedInCave.Remove(o.Character);
        if (Find(world, o, null) is { } p)
        {
            p.Persistent = false;
            if (p.State == PlatoonState.Unloaded) p.WaitLeft = 0;
        }
        LwMod.Log($"cave outlaws: {o.Name} {why}; {home.Cave} is free again");
    }
}
