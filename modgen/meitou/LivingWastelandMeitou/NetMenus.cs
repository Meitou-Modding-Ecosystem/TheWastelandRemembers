using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using Meitou.Simulation;

namespace LivingWasteland.MeitouMod;

/// <summary>Menu labels are snapshot data. The server retains the choices and their local session guards.</summary>
internal static class NetMenus
{
    internal sealed record Row(string Token, string Kind, CharacterId Target, string Name, string Building, string Caption);
    sealed record Choice(string Kind, CharacterId Target, string Name, string Building, string Caption, SimCommand Local);

    sealed class Menus
    {
        internal Dictionary<Choice, Row> Rows = [];
        internal Dictionary<string, Choice> Choices = new(StringComparer.Ordinal);
        internal Row[] Published = [];
    }

    static readonly ConditionalWeakTable<World, Menus> worlds = new();
    static readonly PropertyInfo? players = typeof(World).GetProperty("Players");
    static readonly MethodInfo? seatOf = players?.PropertyType.GetMethod("SeatOf", [typeof(SimCommand)]);
    static readonly PropertyInfo? faction = seatOf?.ReturnType.GetProperty("Faction");
    static readonly PropertyInfo? factionIndex = faction?.PropertyType.GetProperty("Index");
    const int MaxParty = 256;

    internal static Row[] Publish(World world)
    {
        var menus = worlds.GetOrCreateValue(world);
        var choices = Current().ToArray();
        if (choices.Length == menus.Rows.Count && choices.All(menus.Rows.ContainsKey)) return menus.Published;

        var rows = new Dictionary<Choice, Row>();
        var allowed = new Dictionary<string, Choice>(StringComparer.Ordinal);
        foreach (var choice in choices)
        {
            if (rows.ContainsKey(choice)) continue;
            var row = menus.Rows.GetValueOrDefault(choice) ?? new Row(Guid.NewGuid().ToString("N"),
                choice.Kind, choice.Target, choice.Name, choice.Building, choice.Caption);
            rows.Add(choice, row);
            allowed.Add(row.Token, choice);
        }
        menus.Rows = rows;
        menus.Choices = allowed;
        return menus.Published = rows.Values.ToArray();
    }

    static IEnumerable<Choice> Current()
    {
        if (LwMod.Settings.PrisonerCases && LwMod.Settings.PrisonerDeals)
            foreach (var r in PrisonerMenu.NetworkRows())
                yield return new("prisoner", r.Target, r.Name, "", r.Caption,
                    new PrisonerChoice(r.Session, r.Episode, r.Target, Array.Empty<CharacterId>(), r.Action, r.Issuer) { Tick = 0 });
        if (LwMod.Settings.GuestBeds)
            foreach (var (building, r) in GuestBedPanel.NetworkRows)
                yield return new("guest-bed", CharacterId.None, "", building, GuestBedPanel.Caption(r.Offered),
                    new GuestBedChoice(r.Session, building, !r.Offered) { Tick = 0 });
        if (LwMod.Settings.Rivals && LwMod.Settings.RecruitRivals)
            foreach (var (actor, r) in RivalOffers.NetworkRows)
            {
                yield return RivalChoice(actor, r, true);
                yield return RivalChoice(actor, r, false);
            }
    }

    static Choice RivalChoice(CharacterId target, RivalOffers.Offer offer, bool accept) =>
        new("rival", target, offer.Name, "", accept ? "Take them in" : "Turn them away",
            new RivalOfferChoice(offer.WorldKey, target, offer.Identity, offer.Until, Array.Empty<CharacterId>(), accept) { Tick = 0 });

    internal static IEnumerable<Row> ForActor(string kind, CharacterId actor, string name) =>
        NetBridge.RemoteMenus.Where(r => r.Kind == kind && r.Target == actor && r.Name == name);

    internal static Row? ForBuilding(string? building) =>
        building is null ? null : NetBridge.RemoteMenus.FirstOrDefault(r => r.Kind == "guest-bed" && r.Building == building);

    internal static void Send(Row row, IReadOnlyList<CharacterId> selected)
    {
        if (!NetBridge.Replica) return;
        var ids = selected.Take(MaxParty).Select(id => FormattableString.Invariant($"{id.Slot},{id.Generation}"));
        NetBridge.Send("menu", string.Join(":", ids.Prepend(row.Token)), 0, 0);
    }

    /// <summary>The faction of the seat that sent <paramref name="command"/> when it is the server's own (the squad's), else -1. The game
    /// stamps the seat on decode; a seat it doesn't know, or a player in another clan, gets -1.</summary>
    internal static int HostFactionOf(World world, SimCommand command)
    {
        var seat = players?.GetValue(world) is { } roster ? seatOf?.Invoke(roster, [command]) : null;
        return seat is not null && faction?.GetValue(seat) is { } owner && factionIndex?.GetValue(owner) is int index &&
            index >= 0 && index == world.Player.Faction ? index : -1;
    }

    internal static void Receive(World world, TwrAsk ask)
    {
        // A player in another clan cannot use the host faction's menus.
        int index = HostFactionOf(world, ask);
        if (index < 0 || ask.Key.Length > 32 + MaxParty * 24 || !worlds.TryGetValue(world, out var menus))
            return;
        var parts = ask.Key.Split(':');
        if (parts.Length > 1 + MaxParty || !menus.Choices.TryGetValue(parts[0], out var choice) || !Current().Contains(choice)) return;

        var selected = new List<CharacterId>();
        foreach (string part in parts.Skip(1))
        {
            var comma = part.IndexOf(',');
            if (comma < 0 ||
                !int.TryParse(part.AsSpan(0, comma), NumberStyles.None, CultureInfo.InvariantCulture, out int slot) ||
                !int.TryParse(part.AsSpan(comma + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int generation)) return;
            var actor = new CharacterId(slot, generation);
            if (world.Characters.TryResolveNext(actor, out int resolved) &&
                world.Characters.Cold(resolved) is { IsPlayer: true } member && member.Faction == index)
                selected.Add(actor);
        }

        switch (choice.Local)
        {
            case GuestBedChoice bed when parts.Length == 1:
                world.Systems.OfType<GuestBeds>().FirstOrDefault()?.Inputs(world, [bed with { Tick = world.Tick }]);
                break;
            case PrisonerChoice prisoner when selected.Count > 0:
                var order = prisoner with { Party = selected.ToArray(), Tick = world.Tick };
                if (prisoner.Action == PrisonerAction.LawfulDelivery) PrisonerCases.For(world)?.Inputs(world, [order]);
                else world.Systems.OfType<HiveEnvoys>().FirstOrDefault()?.Inputs(world, [order]);
                break;
            case RivalOfferChoice rival when selected.Count > 0:
                RivalsSystem.For(world)?.Inputs(world, [rival with { Selected = selected.ToArray(), Tick = world.Tick }]);
                break;
        }
    }
}
