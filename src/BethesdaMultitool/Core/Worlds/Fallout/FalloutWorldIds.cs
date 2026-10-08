using System.Globalization;

namespace BethesdaMultitool.Core.Worlds.Fallout;

/// <summary>
///     The stable identities of the Fallout 1 and Fallout 2 world catalogs, each derived from a map's file stem and an
///     elevation number, never from enumeration order: <c>fallout/map/hallded</c> is the map's entry (opening its default
///     elevation), <c>fallout/map/hallded/elevation/1</c> its elevation 1 (entry and document), and
///     <c>fallout/map/hallded</c> also the frame every elevation of the map shares.
/// </summary>
/// <remarks>
///     The stem is lower-cased: the game opens a map by a case-insensitive DOS name, and the archives spell one map
///     differently (Fallout 2's <c>master.dat</c> lists <c>maps\ARDEAD.map</c> beside <c>maps\arcaves.map</c>). One adapter
///     serves both games and a source serves one install, so the identities carry no game.
/// </remarks>
internal static class FalloutWorldIds
{
    /// <summary>The prefix of map entries, documents and frames.</summary>
    public const string MapPrefix = "fallout/map/";

    /// <summary>The infix between a map's identity and an elevation number.</summary>
    public const string ElevationInfix = "/elevation/";

    /// <summary>The group prefix of a world-map area or automap name.</summary>
    public const string AreaGroupPrefix = "fallout.area/";

    /// <summary>The group of maps the game's map table does not place in an area.</summary>
    public const string OtherGroup = "fallout.other";

    /// <summary>The identity of a map: its entry and the frame its elevations share.</summary>
    /// <param name="stem">The map's file stem (any case).</param>
    /// <returns>The identity.</returns>
    public static string Map(string stem)
    {
        return MapPrefix + Key(stem);
    }

    /// <summary>The identity of one elevation of a map: its entry and its document.</summary>
    /// <param name="stem">The map's file stem.</param>
    /// <param name="elevation">The elevation number, 0 to 2.</param>
    /// <returns>The identity.</returns>
    public static string Elevation(string stem, int elevation)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(elevation);
        return Map(stem) + ElevationInfix + elevation.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The group of an area name (a CITY.TXT area or a MAP.MSG automap name).</summary>
    /// <param name="area">The area name.</param>
    /// <returns>The group identity, the name lower-cased.</returns>
    public static string AreaGroup(string area)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(area);
        return AreaGroupPrefix + area.Trim().ToLowerInvariant();
    }

    /// <summary>The lower-case key of a stem, the part of an identity after the prefix.</summary>
    /// <param name="stem">The stem.</param>
    /// <returns>The key.</returns>
    public static string Key(string stem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stem);
        return stem.ToLowerInvariant();
    }
}
