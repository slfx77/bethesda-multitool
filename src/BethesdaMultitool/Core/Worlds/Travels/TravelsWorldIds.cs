using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using BethesdaMultitool.Core.Modeling.Scene.Travels;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     The stable identities of the Stormhold and Dawnstar world catalog, derived from <c>geomin.dat</c>'s map ids,
///     never from enumeration order: <c>travels/dungeons</c> is the layout of every map (its entry, its one document
///     and its frame), <c>travels/dungeon/2</c> map 2's entry, which opens that document framed on map 2. A 3D scene
///     may also load a world-only model under a map's identity with open edges (<see cref="OpenMap" />).
/// </summary>
/// <remarks>
///     One adapter serves both games, which share one engine and one map graph, and a source serves one install, so the
///     identities carry no game.
/// </remarks>
internal static class TravelsWorldIds
{
    /// <summary>The layout's entry, its document and its frame.</summary>
    public const string Layout = "travels/dungeons";

    /// <summary>The prefix of a map's entry.</summary>
    public const string MapPrefix = "travels/dungeon/";

    /// <summary>The one root group: the layout and, nested under it, every map.</summary>
    public const string Group = "travels.dungeons";

    /// <summary>The identity of a map's entry.</summary>
    /// <param name="mapId">The 1-based map id.</param>
    /// <returns>The identity.</returns>
    public static string Map(int mapId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(mapId, 1);
        return MapPrefix + mapId.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     The segment between a map's identity and its open edges in a world-only model key:
    ///     <c>travels/dungeon/2/open/5/0</c> is map 2 without its north and south closing faces (north 1, east 2,
    ///     south 4, west 8; closing faces first, then gates). No catalog entry names such a key.
    /// </summary>
    public const string OpenSegment = "/open/";

    /// <summary>The world-only model key of a map with openings (see <see cref="OpenSegment" />).</summary>
    /// <param name="mapId">The 1-based map id.</param>
    /// <param name="openings">The openings, not none.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentNullException">The openings are null.</exception>
    /// <exception cref="ArgumentException">
    ///     Nothing is opened, or a mask names more than the four sides.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The map id is below 1.</exception>
    public static string OpenMap(int mapId, TravelsSceneOpenings openings)
    {
        ArgumentNullException.ThrowIfNull(openings);
        var closings = (int)openings.Closings;
        var gates = (int)openings.Gates;
        if (openings.IsNone || closings < 0 || gates < 0 || closings > TravelsSceneOpenings.AllEdges ||
            gates > TravelsSceneOpenings.AllEdges)
        {
            throw new ArgumentException("A map without openings is named by Map; a mask holds the four sides only.",
                nameof(openings));
        }

        return Map(mapId) + OpenSegment + closings.ToString(CultureInfo.InvariantCulture) + "/" +
               gates.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The map id of a map entry's identity (<c>travels/dungeon/N</c>, N from 1), or false.</summary>
    /// <param name="id">The identity.</param>
    /// <param name="mapId">The map id, or 0.</param>
    /// <returns>Whether the identity names a map.</returns>
    /// <exception cref="ArgumentNullException">The identity is null.</exception>
    public static bool TryParseMap(string id, out int mapId)
    {
        ArgumentNullException.ThrowIfNull(id);
        mapId = 0;
        return id.StartsWith(MapPrefix, StringComparison.Ordinal) &&
               int.TryParse(id.AsSpan(MapPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture,
                   out mapId) && mapId >= 1;
    }

    /// <summary>
    ///     The map id and openings of a world-only model key written exactly as <see cref="OpenMap" /> writes
    ///     it, or false.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="mapId">The map id, or 0.</param>
    /// <param name="openings">The openings, or null.</param>
    /// <returns>Whether the key is such a key.</returns>
    /// <exception cref="ArgumentNullException">The key is null.</exception>
    public static bool TryParseOpenMap(string key, out int mapId,
        [NotNullWhen(true)] out TravelsSceneOpenings? openings)
    {
        ArgumentNullException.ThrowIfNull(key);
        mapId = 0;
        openings = null;
        var at = key.IndexOf(OpenSegment, StringComparison.Ordinal);
        if (at < 0 || !TryParseMap(key[..at], out var id))
        {
            return false;
        }

        var masks = key[(at + OpenSegment.Length)..].Split('/');
        if (masks.Length != 2 ||
            !int.TryParse(masks[0], NumberStyles.None, CultureInfo.InvariantCulture, out var closings) ||
            !int.TryParse(masks[1], NumberStyles.None, CultureInfo.InvariantCulture, out var gates) ||
            closings > TravelsSceneOpenings.AllEdges || gates > TravelsSceneOpenings.AllEdges ||
            (closings == 0 && gates == 0))
        {
            return false;
        }

        var parsed = new TravelsSceneOpenings((TravelsSceneEdges)closings, (TravelsSceneEdges)gates);
        if (!string.Equals(OpenMap(id, parsed), key, StringComparison.Ordinal))
        {
            return false;
        }

        mapId = id;
        openings = parsed;
        return true;
    }
}
