using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;

namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     The classic half of the actor list's search and count line, in the words <see cref="NpcActorListPolicy" /> uses
///     for the plugin games ("12 creatures (of 40)"), so the one list reads the same for every game.
/// </summary>
internal static class ClassicActorListPolicy
{
    /// <summary>The actors whose name holds the search text, ignoring case, in list order; all for a blank text.</summary>
    /// <param name="list">The game's actors.</param>
    /// <param name="searchText">The search box's text.</param>
    /// <returns>The indexes of the matching actors in <see cref="ClassicActorList.Actors" />.</returns>
    internal static int[] Filter(ClassicActorList list, string? searchText)
    {
        ArgumentNullException.ThrowIfNull(list);
        var text = searchText?.Trim();
        return Enumerable.Range(0, list.Actors.Count)
            .Where(index => string.IsNullOrEmpty(text) ||
                            list.Actors[index].Name.Contains(text, StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    /// <summary>The count line: "40 actors", or "12 actors (of 40)" while a search hides some; "1 actor".</summary>
    /// <param name="shown">The actors the list shows.</param>
    /// <param name="total">The game's actors.</param>
    /// <returns>The line.</returns>
    internal static string CountText(int shown, int total)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(shown);
        ArgumentOutOfRangeException.ThrowIfLessThan(total, shown);
        var noun = shown == 1 ? "actor" : "actors";
        return shown == total
            ? string.Create(CultureInfo.InvariantCulture, $"{shown:N0} {noun}")
            : string.Create(CultureInfo.InvariantCulture, $"{shown:N0} {noun} (of {total:N0})");
    }
}
