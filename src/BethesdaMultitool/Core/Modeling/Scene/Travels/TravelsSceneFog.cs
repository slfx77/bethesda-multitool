using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>The two layer sets that carry a Stormhold or Dawnstar model's fog and its plain copy (D9 ruling 15).</summary>
/// <remarks>
///     <para>
///         A lit model draws every picture twice: the plain copy (today's nodes, materials and images) under one group
///         node and the faded copy under another. <see cref="PlainSet" /> holds the plain group and
///         <see cref="FadedSet" /> the faded group, each the one default-on set of its own exclusive group, so neither
///         is listed in the world viewer's Layers settings, and both can be turned off and on by identity. The world
///         adapter opens the scenes with <see cref="PlainSet" /> turned off, so the fog shows.
///     </para>
///     <para>
///         A node in a fog set is never in a conventional set: the world view's lowering draws a node that some drawn
///         set names, and a suppressed node suppresses its subtree. So the conventional sets name the leaves (both
///         floors, both ceilings, both copies of every card) and the fog sets the two group nodes: turning off the
///         floor turns off both copies, and turning off a fog set turns off its whole copy.
///     </para>
/// </remarks>
internal static class TravelsSceneFog
{
    /// <summary>The layer set of the faded copy.</summary>
    public const string FadedSet = "travels.fog.faded";

    /// <summary>The layer set of the plain copy.</summary>
    public const string PlainSet = "travels.fog.plain";

    /// <summary>The source kind both sets declare.</summary>
    public const string SourceKind = "bmt.travels.distance-fade";

    /// <summary>The faded set's label (never listed: the set is alone in its exclusive group).</summary>
    public const string FadedLabel = "Fog";

    /// <summary>The plain set's label (never listed: the set is alone in its exclusive group).</summary>
    public const string PlainLabel = "No fog";

    /// <summary>The code of the diagnostic that says what the fog is.</summary>
    public const string Diagnostic = "bmt.travels.distance-fade";

    /// <summary>Whether a game's 3D scenes carry the fog: Stormhold and Dawnstar.</summary>
    /// <param name="game">The game.</param>
    /// <returns>True for Stormhold and Dawnstar.</returns>
    public static bool IsOfferedFor(BethesdaGame game)
    {
        return game is BethesdaGame.Stormhold or BethesdaGame.Dawnstar;
    }

    /// <summary>The set that is shown for a fog choice: the faded copy with the fog, the plain copy without.</summary>
    /// <param name="fogged">Whether the fog is on.</param>
    /// <returns>The set's identity.</returns>
    public static string ShownSet(bool fogged)
    {
        return fogged ? FadedSet : PlainSet;
    }

    /// <summary>The set that is hidden for a fog choice: the plain copy with the fog, the faded copy without.</summary>
    /// <param name="fogged">Whether the fog is on.</param>
    /// <returns>The set's identity.</returns>
    public static string HiddenSet(bool fogged)
    {
        return fogged ? PlainSet : FadedSet;
    }

    /// <summary>
    ///     The sets to hide for a fog choice: the same list when it names neither fog set; else every other set in its
    ///     order, then <see cref="HiddenSet" />.
    /// </summary>
    /// <param name="hidden">The sets an adapter or a request hides.</param>
    /// <param name="fogged">Whether the fog is on.</param>
    /// <returns>The sets.</returns>
    /// <exception cref="ArgumentNullException">The list is null.</exception>
    public static IReadOnlyList<string> HiddenSets(IReadOnlyList<string> hidden, bool fogged)
    {
        ArgumentNullException.ThrowIfNull(hidden);
        if (!hidden.Any(IsFogSet))
        {
            return hidden;
        }

        var sets = new List<string>(hidden.Count);
        foreach (var id in hidden)
        {
            if (!IsFogSet(id))
            {
                sets.Add(id);
            }
        }

        sets.Add(HiddenSet(fogged));
        return sets;
    }

    /// <summary>The faded copy's set: one member, the faded group node, default on in its own exclusive group.</summary>
    /// <param name="groupNode">The faded group node.</param>
    /// <returns>The set.</returns>
    public static SceneLayerSet FadedLayer(int groupNode)
    {
        return new SceneLayerSet(FadedSet, FadedLabel, [groupNode], true, SourceKind, FadedSet);
    }

    /// <summary>The plain copy's set: one member, the plain group node, default on in its own exclusive group.</summary>
    /// <param name="groupNode">The plain group node.</param>
    /// <returns>The set.</returns>
    public static SceneLayerSet PlainLayer(int groupNode)
    {
        return new SceneLayerSet(PlainSet, PlainLabel, [groupNode], true, SourceKind, PlainSet);
    }

    /// <summary>Whether an identity is one of the two fog sets.</summary>
    private static bool IsFogSet(string id)
    {
        return string.Equals(id, FadedSet, StringComparison.Ordinal) ||
               string.Equals(id, PlainSet, StringComparison.Ordinal);
    }
}
