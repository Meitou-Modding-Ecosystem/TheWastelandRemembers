using System.Reflection;
using LivingWasteland.MeitouMod;
using Xunit;
using SimWorld = Meitou.Simulation.World;

/// <summary>Graves are off by default (the user, 2026-12-19): the "Build graves" setting refuses new graves through Meitou's placement rule.
/// Reflection only: the fixtures compile against every checked Meitou, and 0.17.3 has no placement rules.</summary>
// swaps the global grave table: never alongside other tests that use it
[Collection("settings")]
public sealed class GravePlacementWorldTests
{
    public sealed class RuleContext<TRule>
    {
        public readonly List<TRule> Rules = [];
        public void AddPlacementRule(TRule rule) => Rules.Add(rule);
    }

    static Type? Engine(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).FirstOrDefault(t => t is not null)
        ?? typeof(SimWorld).Assembly.GetType(name);

    static object Ask(Type askType, Type buildingType, string record)
    {
        var building = Activator.CreateInstance(buildingType)!;
        buildingType.GetProperty("Id")!.SetValue(building, record);
        buildingType.GetProperty("Name")!.SetValue(building, record);
        var ctor = askType.GetConstructors().First(c => c.GetParameters().Length == 6);
        return ctor.Invoke([building, default(System.Numerics.Vector3), 0f, null, 0, false]);
    }

    [Fact]
    public void The_setting_is_off_in_the_release()
    {
        Assert.False(new LwSettings().BuildGraves);
    }

    [SkippableFact]
    public void New_graves_are_refused_while_the_setting_is_off_and_other_buildings_never_are()
    {
        _ = typeof(Meitou.Modding.ModContext); // loads the client assembly
        var ruleType = Engine("Meitou.Modding.PlacementRule");
        var askType = Engine("Meitou.Modding.PlacementAsk");
        var buildingType = Engine("Meitou.Data.Gameplay.Construction.BuildingBuildData");
        if (typeof(Meitou.Modding.ModContext).GetMethod("AddPlacementRule") is null) throw new SkipException("this Meitou has no placement rules (0.17.3)");
        Assert.NotNull(ruleType); Assert.NotNull(askType); Assert.NotNull(buildingType);

        Graves.Register(new object(), GraveWorldTests.Table, _ => { });
        var context = Activator.CreateInstance(typeof(RuleContext<>).MakeGenericType(ruleType))!;
        Assert.True(Graves.RegisterPlacementRule(context, _ => { }));
        var rule = Assert.Single(((System.Collections.IEnumerable)context.GetType().GetField("Rules")!.GetValue(context)!).Cast<object>());
        var refuse = (Delegate)ruleType.GetProperty("Refuse")!.GetValue(rule)!;
        string? Refused(string record) => (string?)refuse.DynamicInvoke(Ask(askType, buildingType, record));

        var was = Graves.Allowed;
        try
        {
            Graves.Allowed = () => false;
            Assert.Equal(Graves.OffMessage, Refused("grave-cairn"));
            Assert.Equal(Graves.OffMessage, Refused("grave-memorial"));
            Assert.Null(Refused("some-wall"));

            Graves.Allowed = () => true;
            Assert.Null(Refused("grave-cairn"));
        }
        finally { Graves.Allowed = was; }
    }

    [Fact]
    public void Without_placement_rules_the_graves_stay_buildable_and_it_is_logged()
    {
        var logged = new List<string>();
        Assert.False(Graves.RegisterPlacementRule(new object(), logged.Add));
        Assert.Contains(logged, l => l.Contains("no placement rules", StringComparison.Ordinal));
    }
}
