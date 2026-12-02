using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>A set of a map's edges, one bit a side: north 1, east 2, south 4, west 8.</summary>
[Flags]
internal enum TravelsSceneEdges
{
    /// <summary>No side.</summary>
    None = 0,

    /// <summary>The north side (y &lt; 0).</summary>
    North = 1,

    /// <summary>The east side (x &gt;= the width).</summary>
    East = 2,

    /// <summary>The south side (y &gt;= the height).</summary>
    South = 4,

    /// <summary>The west side (x &lt; 0).</summary>
    West = 8
}

/// <summary>
///     The edges of a map model whose closing faces, and whose gates, are left out because the 3D view shows the map
///     beyond there (TRAVELS-3D D6).
/// </summary>
/// <remarks>
///     <para>
///         <b>Who sets them.</b> Only the world view's scene of a map with its neighbors
///         (<c>TravelsSceneNeighbors</c>): the map shown leaves out the closing faces of every edge with a shown
///         neighbor and keeps its gates; a shown neighbor leaves out both on its edge facing the map shown; one whose
///         facing edge does not lead back reads the shown map's cells past it
///         (<c>TravelsSceneNeighbors.OneWayOutside</c>, design d20 D17). A model export never sets them, so an
///         exported model is the map alone.
///     </para>
///     <para>
///         <b>Not the game's.</b> The game draws no neighbor map in 3D: across an edge its view reads the neighbor's
///         cells into its own picture (Dawnstar continues into them, Stormhold repeats the neighbor's border cell at
///         every depth). The neighbor beside a model is this app's presentation. Written from the clean-room
///         specification of the games' edges and gates (TRAVELS-3D S5), itself read from the games' classes with
///         <c>javap</c> as a behavior oracle; nothing is transliterated.
///     </para>
/// </remarks>
/// <param name="Closings">The edges without closing faces.</param>
/// <param name="Gates">The edges without gates: only a neighbor's edge that faces the map shown.</param>
internal sealed record TravelsSceneOpenings(TravelsSceneEdges Closings, TravelsSceneEdges Gates)
{
    /// <summary>All four sides, the largest mask a key may name.</summary>
    public const int AllEdges = 15;

    /// <summary>
    ///     The code of the diagnostic that says the model stands beside its neighbors in the 3D view
    ///     (<see cref="Sentence" /> is its text): the last diagnostic of a document built with openings.
    /// </summary>
    public const string Diagnostic = "bmt.travels.neighbor-openings";

    // The sides in the engine's code order.
    private static readonly TravelsEdge[] Sides =
        [TravelsEdge.North, TravelsEdge.East, TravelsEdge.South, TravelsEdge.West];

    /// <summary>Nothing opened.</summary>
    public static TravelsSceneOpenings None { get; } = new(TravelsSceneEdges.None, TravelsSceneEdges.None);

    /// <summary>Whether nothing is opened.</summary>
    public bool IsNone => Closings == TravelsSceneEdges.None && Gates == TravelsSceneEdges.None;

    /// <summary>The bit of a side: north 1, east 2, south 4, west 8.</summary>
    /// <param name="edge">The side.</param>
    /// <returns>The bit.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The side is not one of the four.</exception>
    public static TravelsSceneEdges Of(TravelsEdge edge)
    {
        return edge switch
        {
            TravelsEdge.North => TravelsSceneEdges.North,
            TravelsEdge.East => TravelsSceneEdges.East,
            TravelsEdge.South => TravelsSceneEdges.South,
            TravelsEdge.West => TravelsSceneEdges.West,
            _ => throw new ArgumentOutOfRangeException(nameof(edge), edge, "A side is North, East, South or West.")
        };
    }

    /// <summary>Whether a side's closing faces are left out.</summary>
    /// <param name="side">The side.</param>
    /// <returns>True when the side is in <see cref="Closings" />.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The side is not one of the four.</exception>
    public bool OpensClosing(TravelsEdge side)
    {
        return (Closings & Of(side)) != TravelsSceneEdges.None;
    }

    /// <summary>Whether a side's gates are left out.</summary>
    /// <param name="side">The side.</param>
    /// <returns>True when the side is in <see cref="Gates" />.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The side is not one of the four.</exception>
    public bool OpensGate(TravelsEdge side)
    {
        return (Gates & Of(side)) != TravelsSceneEdges.None;
    }

    /// <summary>How many of the four sides a set holds.</summary>
    /// <param name="edges">The set.</param>
    /// <returns>0 to 4.</returns>
    public static int Count(TravelsSceneEdges edges)
    {
        var count = 0;
        foreach (var side in Sides)
        {
            if ((edges & Of(side)) != TravelsSceneEdges.None)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    ///     The sides of a set in the order north, east, south, west, lower case: "north", "north and south",
    ///     "north, east and south", "north, east, south and west"; empty for none.
    /// </summary>
    /// <param name="edges">The set.</param>
    /// <returns>The names, at most 27 characters.</returns>
    public static string Names(TravelsSceneEdges edges)
    {
        return JoinWithAnd(NameList(edges));
    }

    /// <summary>
    ///     Parts joined as a list in prose: none empty, one itself, two "a and b", more "a, b and c" (the last joined
    ///     by " and ", the others by ", ").
    /// </summary>
    /// <param name="parts">The parts, in order.</param>
    /// <returns>The joined text.</returns>
    public static string JoinWithAnd(IReadOnlyList<string> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (parts.Count == 0)
        {
            return string.Empty;
        }

        if (parts.Count == 1)
        {
            return parts[0];
        }

        return string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];
    }

    /// <summary>The payload node, <c>{ "closings": [...], "gates": [...] }</c>: side names in edge order.</summary>
    /// <param name="openings">The openings.</param>
    /// <returns>The node.</returns>
    /// <exception cref="ArgumentNullException">The openings are null.</exception>
    public static JsonObject PayloadNode(TravelsSceneOpenings openings)
    {
        ArgumentNullException.ThrowIfNull(openings);
        return new JsonObject
        {
            ["closings"] = new JsonArray(NameNodes(openings.Closings)),
            ["gates"] = new JsonArray(NameNodes(openings.Gates))
        };
    }

    /// <summary>
    ///     The text of the openings diagnostic (<see cref="Diagnostic" />) of a model with openings: for a neighbor
    ///     (gates opened) that it stands beyond a passage of the map shown; for the map shown that the maps beyond its
    ///     opened edges stand where the game's step enters them, and, when it holds a gate, what the gate's
    ///     transparent pixels now show; then where the game's own picture across an edge is drawn. At most 465
    ///     characters (four edges, a gate and Stormhold's rule; a neighbor's at most 372), so a diagnostic of its own
    ///     stays far under the 2,048 above which Shared's export omits one; joined to the geometry text it did not.
    /// </summary>
    /// <param name="openings">The openings, not none.</param>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="gates">The gate quads the model still holds.</param>
    /// <returns>The sentence, ending with a period.</returns>
    /// <exception cref="ArgumentNullException">The openings are null.</exception>
    /// <exception cref="ArgumentException">Nothing is opened.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    public static string Sentence(TravelsSceneOpenings openings, BethesdaGame game, int gates)
    {
        ArgumentNullException.ThrowIfNull(openings);
        if (openings.IsNone)
        {
            throw new ArgumentException("A model without openings has no such sentence.", nameof(openings));
        }

        if (game is not (BethesdaGame.Stormhold or BethesdaGame.Dawnstar))
        {
            throw new ArgumentOutOfRangeException(nameof(game), game,
                "Only Stormhold and Dawnstar share this engine.");
        }

        // S5 1.2 (Dawnstar continues into the neighbor's cells); S5 3.1 (Stormhold clamps to its border cell).
        var rule = "in Stormhold repeats the neighbor's border cell at every depth";
        if (game == BethesdaGame.Dawnstar)
        {
            rule = "in Dawnstar continues into the neighbor's cells";
        }

        var tail = "; the game's own picture across an edge, which " + rule +
                   ", is what classic screen export draws, not this model.";
        if (openings.Gates != TravelsSceneEdges.None)
        {
            return "In the 3D view this map stands beyond a passage of the map shown, its " + Names(openings.Gates) +
                   " edge against that map where the game's step enters it, so neither a closing face nor a gate " +
                   "stands on that edge" + tail;
        }

        var text = "In the 3D view the maps beyond its " + Names(openings.Closings) +
                   " edges stand where the game's step across each edge enters them, each in its own art, so no " +
                   "closing face stands on those edges";
        if (Count(openings.Closings) == 1)
        {
            text = "In the 3D view the map beyond its " + Names(openings.Closings) +
                   " edge stands where the game's step across that edge enters it, in its own art, so no closing " +
                   "face stands on that edge";
        }

        if (gates > 0)
        {
            text += ", and the transparent pixels of its gates, if any, show the map beyond where the game " +
                    "shows its background picture";
        }

        return text + tail;
    }

    /// <summary>The names of a set's sides, in edge order.</summary>
    /// <param name="edges">The set.</param>
    /// <returns>The names.</returns>
    private static List<string> NameList(TravelsSceneEdges edges)
    {
        var names = new List<string>(Sides.Length);
        foreach (var side in Sides)
        {
            if ((edges & Of(side)) != TravelsSceneEdges.None)
            {
                names.Add(TravelsDungeonLayout.Name(side));
            }
        }

        return names;
    }

    /// <summary>The names of a set's sides as payload nodes, in edge order.</summary>
    /// <param name="edges">The set.</param>
    /// <returns>The nodes.</returns>
    private static JsonNode?[] NameNodes(TravelsSceneEdges edges)
    {
        return NameList(edges).Select(static name => (JsonNode?)name).ToArray();
    }
}
