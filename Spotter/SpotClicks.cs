using System;
using System.Collections.Generic;
using System.Linq;

namespace Spotter;

/// <summary>What a click on somebody does. Saved as a number, so a new one goes at the end.</summary>
public enum SpotAction
{
    Nothing,

    /// <summary>Keeps the arrow on them, which is the game's focus target, or lets go of it.</summary>
    Arrow,
    Target,

    /// <summary>Opens the chat for a /tell to them. See <see cref="SpotTell"/>.</summary>
    Tell,

    /// <summary>Opens their adventurer plate. See <see cref="SpotPlate"/>.</summary>
    Plate
}

/// <summary>Which click on somebody does what, the same in all of Spotter's windows.</summary>
public static class SpotClicks
{
    public static readonly SpotAction[] Actions = Enum.GetValues<SpotAction>();

    public static string Label(SpotAction action)
        => action switch
        {
            SpotAction.Arrow => "Keep the arrow on them",
            SpotAction.Target => "Target them",
            SpotAction.Tell => "/tell them",
            SpotAction.Plate => "Open adventurer plate",
            _ => "Nothing"
        };

    public static SpotAction Of(SpotterSettings settings, bool right, bool shift)
        => right ? shift ? settings.ShiftRightClick : settings.RightClick
            : shift ? settings.ShiftClick : settings.Click;

    /// <summary>For the tooltip, one line for each click that does something.</summary>
    /// <param name="locked">The arrow stays on them already.</param>
    /// <param name="npc">Nobody who could be written to, or who has a plate.</param>
    /// <param name="menu">A right-click opens a menu there.</param>
    public static string Help(SpotterSettings settings, bool locked, bool npc = false, bool menu = false)
    {
        IEnumerable<(string Click, SpotAction Action)> all =
        [
            ("Click", settings.Click), ("Right-click", menu ? SpotAction.Nothing : settings.RightClick), ("Shift-click", settings.ShiftClick), ("Shift-right-click", settings.ShiftRightClick)
        ];
        return string.Join('\n', all.Where(c => c.Action != SpotAction.Nothing && !(npc && c.Action is (SpotAction.Tell or SpotAction.Plate))).Select(c => $"{c.Click} to {Does(c.Action, locked)}"));
    }

    private static string Does(SpotAction action, bool locked)
        => action switch
        {
            SpotAction.Target => "target them",
            SpotAction.Tell => "/tell them",
            SpotAction.Plate => "open their adventurer plate",
            _ => locked ? "let go of the arrow" : "keep the arrow on them"
        };
}
