using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

/// <summary>
///     The names of a dialogue topic's category (DIAL DATA byte 1) in the games that store one. Each game has its own
///     list, as xEdit's definitions and so the generated schemas name it ("Category"), and the topics' subtype codes
///     fit the names: in Skyrim, Fallout 4 and Fallout 76 category 2 holds SCEN topics alone (7,426, 31,330 and 36,895)
///     and category 3 the combat barks. Oblivion, Fallout 3 and New Vegas store a topic type there instead, with other
///     names for the same numbers (<see cref="Records.Quest.DialogTopicRecord.GetTopicTypeName" />: 2 is Combat).
/// </summary>
internal static class DialogTopicCategories
{
    private static readonly string[] Skyrim =
        ["Topic", "Favor", "Scene", "Combat", "Favors", "Detection", "Service", "Miscellaneous"];

    private static readonly string[] Fallout4 =
        ["Player", "Command", "Scene", "Combat", "Favor", "Detection", "Service", "Miscellaneous"];

    private static readonly string[] Fallout76 =
        ["Player", "Command", "Scene", "Combat", "Detection", "Miscellaneous", "Unknown 6", "Unknown 7"];

    private static readonly string[] Starfield =
        ["Player", "Command", "Scene", "Combat", "Favor", "Detection", "Service", "Miscellaneous"];

    /// <summary>The name of a category in a game that stores one.</summary>
    /// <param name="game">Skyrim, Fallout 4, Fallout 76 or Starfield.</param>
    /// <param name="category">The category as stored.</param>
    /// <returns>The name, or "Unknown (n)" for a number the game's list does not hold.</returns>
    internal static string NameOf(BethesdaGame game, byte category)
    {
        var names = game switch
        {
            BethesdaGame.Skyrim => Skyrim,
            BethesdaGame.Fallout4 => Fallout4,
            BethesdaGame.Fallout76 => Fallout76,
            BethesdaGame.Starfield => Starfield,
            _ => throw new ArgumentOutOfRangeException(nameof(game), game, "The game stores no topic category.")
        };
        return category < names.Length ? names[category] : $"Unknown ({category})";
    }
}
