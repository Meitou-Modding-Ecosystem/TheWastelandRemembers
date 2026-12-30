// What stands in a cave outlaw's cave (roadmap 2.132, the user's idea, 2026-12-28): furniture that fits who lives there, and a note of theirs on the
// floor. The furniture is put up when they move in, with nobody near, and taken down once they're gone and nobody is about, so whoever Excavation
// sends next finds the cave as it was. Excavation cuts its caves into the game's ground, so the floor's height is the ground's; a spot counts only when
// everything around it is at that height too (CaveRules.Spot): never in a wall, never where people can't get past.
using System.Numerics;
using System.Reflection;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingWasteland.MeitouMod;

static class CaveDressing
{
    static readonly PropertyInfo? terrain = typeof(World).GetProperty("Terrain");   // Meitou 0.46 has it; the build floor doesn't
    static readonly PropertyInfo? townless = typeof(BuildSite).GetProperty("InNoTown"), foreign = typeof(BuildSite).GetProperty("ForeignTown"),
        townBuilt = typeof(BuildSite).GetProperty("TownBuilt");
    static readonly object? noTown = foreign is null ? null : typeof(Meitou.Data.Save.Hand).GetField("NoTown")?.GetValue(null);

    /// <summary>The ground's height as it is now, holes and all; null where this Meitou can't say (nothing is put up then).</summary>
    internal static Func<float, float, float>? Ground(World world)
    {
        if (terrain?.GetValue(world) is not { } t || t.GetType().GetProperty("Ground")?.GetValue(t) is not Delegate ground ||
            t.GetType().GetProperty("Patches") is not { } patches) return null;
        var now = patches.GetValue(t);
        return (x, z) => ground.DynamicInvoke(x, z, now) is float y ? y : float.NaN;
    }

    /// <summary>Puts the pieces up around the deep spot, and a lamp by the way in; gives the ids of what found room.</summary>
    internal static List<string> Furnish(World world, PopulationData d, CampCode o, CaveHome home, int owner)
    {
        var made = new List<string>();
        if (o.Furniture is not { Count: > 0 } || world.Systems.OfType<ConstructionSystem>().FirstOrDefault() is not { } building || Ground(world) is not { } ground) return made;
        var used = new List<(float X, float Z)>();
        foreach (string record in o.Furniture)
            if (CaveRules.Spot(home, used, ground) is { } spot) Put(record, spot, (home.InsideX, home.InsideZ));
        if (o.Lamp is { } lamp && CaveRules.Doorstep(home, ground) is { } step) Put(lamp, step, (home.X, home.Z));
        Stock(world, d, o, made);
        return made;

        void Put(string record, (float X, float Z) at, (float X, float Z) facing)
        {
            used.Add(at);
            if (building.Data(record) is not { } plan) { LwMod.Log($"cave outlaws: {record} isn't a building of this game"); return; }
            float yaw = MathF.Atan2(facing.X - at.X, facing.Z - at.Z);
            string id = NewId(world, d, at);
            // built by property name: init-only setters became ordinary ones between versions (see Pursuit.NewPlatoon)
            var site = (BuildSite)Activator.CreateInstance(typeof(BuildSite))!;
            foreach (var (name, value) in new (string, object)[]
                     {
                         ("Id", id), ("Record", plan.Id), ("Name", plan.Name), ("Position", new Vector3(at.X, ground(at.X, at.Z), at.Z)),
                         ("Rotation", Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw)), ("Owner", owner),
                         ("Materials", plan.Materials.Select(m => new MaterialSlot(m.Item, m.Required) { Delivered = m.Required }).ToArray()),
                         ("Target", plan.Target), ("Rate", plan.Rate), ("Progress", plan.Target), ("Complete", true),
                     })
                (typeof(BuildSite).GetProperty(name) ?? throw new MissingMemberException(nameof(BuildSite), name)).SetValue(site, value);
            townBuilt?.SetValue(site, true);                 // the world's, not something the player put up: nobody pays, repairs or counts it as theirs
            townless?.SetValue(site, true);
            if (noTown is not null) foreign!.SetValue(site, noTown);
            world.Buildings.Add(site);
            made.Add(id);
        }
    }

    /// <summary>Puts their stores into the pieces that hold things: each into the emptiest that takes it, so no box stands empty while another is full.</summary>
    static void Stock(World world, PopulationData d, CampCode o, List<string> made)
    {
        if (o.Stores is not { Count: > 0 } || world.Systems.OfType<ProductionSystem>().FirstOrDefault() is not { } production) return;
        var boxes = made.Select(id => world.Buildings.Find(id) is { } site ? production.Ensure(world, site) : null).Where(m => m?.Storage is not null).ToList();
        int put = 0, wanted = o.Stores.Sum(s => s.Count);
        foreach (var store in o.Stores)
        {
            var into = boxes.OrderBy(b => b!.Storage!.Items.Count).ToList();
            for (int i = 0; i < store.Count; i++)
                if (d.Items.Create(store.Item) is { } item && into.Any(b => b!.Data.TakesByHand(item.Record, item.Type) && InventoryCompat.Add(b.Storage!, item))) put++;
        }
        LwMod.Log($"cave outlaws: {put} of {wanted} of {o.Name}'s stores are in {boxes.Count(b => b!.Storage!.Items.Count > 0)} of {boxes.Count} boxes and barrels");
    }

    /// <summary>What is in their boxes, a stack at a time.</summary>
    internal static List<StoredGoods> Held(World world, CaveHome home) =>
        [.. from id in home.Pieces
            let box = world.Machines.Find(id)?.Storage
            where box is not null
            from i in box.Items
            select new StoredGoods(id, i.Record, i.Quantity, i.Quality, i.MaterialId)];

    /// <summary>Puts back what a save kept of their boxes; what is returned still waits for its box to be in the world.</summary>
    internal static List<StoredGoods> GiveBack(World world, PopulationData? d, CaveHome home)
    {
        if (d is null || world.Systems.OfType<ProductionSystem>().FirstOrDefault() is not { } production) return [.. home.Kept];
        var waiting = new List<StoredGoods>();
        int back = 0;
        foreach (var box in home.Kept.GroupBy(k => k.Piece))
        {
            if (world.Buildings.Find(box.Key) is not { } site) { waiting.AddRange(box); continue; }
            if (production.Ensure(world, site)?.Storage is not { Items.Count: 0 } storage) continue;     // Meitou gave it back itself
            foreach (var k in box)
                if (d.Items.Create(k.Item, k.Count, k.Quality) is { } item)
                {
                    if (k.Material.Length > 0) item.MaterialId = k.Material;
                    if (InventoryCompat.Add(storage, item)) back += k.Count;
                }
        }
        if (back > 0) LwMod.Log($"cave outlaws: {back} things are back in the boxes in {home.Cave} after the load");
        return waiting;
    }

    static readonly MethodInfo newId = typeof(BuildingRegistry).GetMethods().Single(m => m.Name == "NewId");
    static readonly PropertyInfo? levelIds = typeof(PopulationData).GetProperty("LevelBuildingIds");

    /// <summary>A free id, clear of the buildings the map itself has there (later Meitous take those as a second argument).</summary>
    static string NewId(World world, PopulationData d, (float X, float Z) at)
    {
        object zone = WorldLayout.ZoneOf(at.X, at.Z);
        return (string)newId.Invoke(world.Buildings, newId.GetParameters().Length == 1 ? [zone] : [zone, levelIds?.GetValue(d)])!;
    }

    /// <summary>Takes the pieces down again; one that has become somebody else's stays.</summary>
    internal static int Clear(World world, CaveHome home, int owner)
    {
        int gone = 0;
        foreach (string id in home.Pieces)
            if (world.Buildings.Find(id) is { } site && site.Owner == owner)
            {
                world.Machines.Find(id)?.Storage?.Items.Clear();   // the game drops what a removed box holds: it would lie there for the cave's next owner
                if (world.Buildings.Remove(site)) gone++;
            }
        return gone;
    }

    internal static bool Lies(World world, CaveHome home, string note) =>
        world.GroundItems.All.Any(g => g.Item.Record == note && Vector2.Distance(new(g.Position.X, g.Position.Z), new(home.InsideX, home.InsideZ)) < CaveRules.Strayed);

    /// <summary>Lays an item on the cave's floor a few steps from the deep spot.</summary>
    internal static bool Lay(World world, PopulationData d, CaveHome home, string record, int count, int turn)
    {
        if (Ground(world) is not { } ground || CaveRules.Beside(home, turn, ground) is not { } at) return false;
        if ((count == 1 ? d.Items.Create(record) : d.Items.Create(record, count)) is not { } item) return false;
        world.GroundItems.Drop(item, new Vector3(at.X, ground(at.X, at.Z), at.Z), turn);
        return true;
    }
}
