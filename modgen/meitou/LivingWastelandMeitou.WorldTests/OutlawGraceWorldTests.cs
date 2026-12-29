using System.Numerics;
using LivingWasteland.MeitouMod;
using Meitou.Simulation.Factions;
using Xunit;

[Collection("settings")]
public sealed class OutlawGraceWorldTests
{
    // play test 2026-12-05: Rennik Salt's and Orsa Quillon's bands attacked a new squad in The Hub on day one
    [Fact]
    public void In_the_first_days_an_outlaw_band_spawned_near_the_squad_is_kept_away()
    {
        var settings = LwMod.Settings;
        bool before = settings.OutlawCamps;
        try
        {
            settings.OutlawCamps = false;                         // the release default: the grace must not need camps
            var camps = new OutlawCampsSystem([new CampCode(0, "Fixture boss", "boss-t", "band-t", [])], null, null);
            using var world = W.World(camps);
            W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
            Platoon Band(float x, string template = "band-t")
            {
                var p = new Platoon { Id = world.Platoons.NextId(), TemplateId = template, Origin = 0, Key = 1, Position = new Vector2(x, 0) };
                world.Platoons.Add(p);
                return p;
            }
            world.GameHours = 30;                                   // day 1
            var near = Band(1500);
            var far = Band(9000);
            var other = Band(1500, "dust-t");                       // not an outlaw's band
            world.RunTicks(61);
            Assert.DoesNotContain(world.Platoons.All, p => p?.Id == near.Id);
            Assert.Contains(world.Platoons.All, p => p?.Id == far.Id);
            Assert.Contains(world.Platoons.All, p => p?.Id == other.Id);

            world.GameHours = OutlawCampsSystem.GraceHours + 1;     // later on: the world as it comes
            var later = Band(1500);
            world.RunTicks(61);
            Assert.Contains(world.Platoons.All, p => p?.Id == later.Id);
        }
        finally { settings.OutlawCamps = before; }
    }

    // Excavation settles a hideout near the squad with an outlaw's squad: taking it out in the first days left the cave empty, as if beaten
    [SkippableFact]
    public void A_band_another_mod_holds_is_left_where_it_is_in_the_first_days()
    {
        if (typeof(Meitou.Simulation.Population.PopulationSystem).GetMethod("HoldPlatoon", [typeof(Meitou.Simulation.World), typeof(int), typeof(string), typeof(bool)]) is not { } hold)
            throw new SkipException("can't run here: PopulationSystem.HoldPlatoon (this Meitou has none)");
        var camps = new OutlawCampsSystem([new CampCode(0, "Fixture boss", "boss-t", "band-t", [])], null, null);
        using var world = W.World(camps);
        W.Spawn(world, "Leaf", W.Player, Vector3.Zero);
        world.GameHours = 30;
        var cave = new Platoon { Id = world.Platoons.NextId(), TemplateId = "band-t", Origin = 0, Key = 1, Position = new Vector2(1500, 0) };
        world.Platoons.Add(cave);
        Assert.True((bool)hold.Invoke(null, [world, cave.Id, "excavation", true])!);
        world.RunTicks(61);
        Assert.Contains(world.Platoons.All, p => p?.Id == cave.Id);
    }
}
