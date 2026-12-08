namespace LivingWasteland.MeitouMod;

/// <summary>
/// Who takes part in bar talk (LwMod.BarTalk: a townsperson in the same building as a player character says a rumour now and then). A pen
/// or a cell is not a bar (#2207: a player jailed at Stone Camp heard twelve rumours in four hours from three caged pen-mates, shopping tips
/// included: "If you want to stay alive, buy armour in Heft"). A caged player hears none, and a caged NPC tells none. Their own dialogue
/// (vanilla's and TWR's prisoner lines) is untouched. No engine types: unit tested.
/// </summary>
public static class BarTalkRules
{
    /// <summary>Whether a player character can be told bar talk.</summary>
    public static bool Listens(bool imprisoned) => !imprisoned;

    /// <summary>Whether an NPC can tell bar talk.</summary>
    public static bool Speaks(bool imprisoned) => !imprisoned;
}
