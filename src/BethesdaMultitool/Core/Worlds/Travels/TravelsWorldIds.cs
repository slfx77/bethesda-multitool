using System.Globalization;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     The stable identities of the Stormhold and Dawnstar world catalog, derived from <c>geomin.dat</c>'s map ids,
///     never from enumeration order: <c>travels/dungeons</c> is the layout of every map (its entry, its one document
///     and its frame), <c>travels/dungeon/2</c> map 2's entry, which opens that document framed on map 2.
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
}
