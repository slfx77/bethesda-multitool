using System.Globalization;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The stable identities of the Daggerfall world catalog, each derived from the keys MAPS.BSA itself uses, never from
///     enumeration order: a region's index (the <c>.nnn</c> suffix of its four MAPS.BSA entries) and a location's index in
///     its region's MAPNAMES table, the pair the <c>DLOC</c> record's FormID composes
///     (<c>DaggerfallRecordSource.LocationIndex</c>).
/// </summary>
/// <remarks>
///     <para>
///         Entries: <c>daggerfall/world</c> (the Iliac Bay world map), <c>daggerfall/region/17</c> (a region, opening the
///         world map framed on its locations), <c>daggerfall/location/17/179</c> (a location, opening the world map framed on
///         its map pixel) and <c>daggerfall/location/17/179/dungeon</c> (the location's dungeon).
///     </para>
///     <para>
///         Documents: <c>daggerfall/world</c>, which the world, region and location entries all open (with different
///         <c>DefaultFrame</c>s), and one dungeon document per dungeon, whose identity is its entry's. A dungeon document's
///         identity is also its frame's world identity (<see cref="DaggerfallWorldFrame.DungeonCoordinates" />) and the
///         model key of its composed geometry.
///     </para>
/// </remarks>
internal static class DaggerfallWorldIds
{
    /// <summary>The world map entry and document, and the world map frame's world identity.</summary>
    public const string World = "daggerfall/world";

    /// <summary>The prefix of region entries.</summary>
    public const string RegionPrefix = "daggerfall/region/";

    /// <summary>The prefix of location and dungeon entries.</summary>
    public const string LocationPrefix = "daggerfall/location/";

    /// <summary>The suffix that turns a location's identity into its dungeon's.</summary>
    public const string DungeonSuffix = "/dungeon";

    /// <summary>The root group of the world map entry.</summary>
    public const string WorldGroup = "daggerfall.world";

    /// <summary>The root group of the region entries, whose children are the locations.</summary>
    public const string RegionsGroup = "daggerfall.regions";

    /// <summary>The entry of a region.</summary>
    /// <param name="region">The region index, 0 to 61.</param>
    /// <returns>The identity.</returns>
    public static string Region(int region)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(region);
        return RegionPrefix + region.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The entry of a location.</summary>
    /// <param name="region">The region index.</param>
    /// <param name="index">The location's index in the region's MAPNAMES table.</param>
    /// <returns>The identity.</returns>
    public static string Location(int region, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(region);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        return string.Create(CultureInfo.InvariantCulture, $"{LocationPrefix}{region}/{index}");
    }

    /// <summary>The entry, document, frame and model key of a location's dungeon.</summary>
    /// <param name="region">The region index.</param>
    /// <param name="index">The location's index in the region's MAPNAMES table.</param>
    /// <returns>The identity.</returns>
    public static string Dungeon(int region, int index)
    {
        return Location(region, index) + DungeonSuffix;
    }

    /// <summary>The region and location a dungeon identity names, or false for any other identity.</summary>
    /// <param name="key">An identity (a model key, for example).</param>
    /// <param name="region">The region index on success.</param>
    /// <param name="index">The location index on success.</param>
    /// <returns>True for <c>daggerfall/location/R/I/dungeon</c> with decimal R and I.</returns>
    public static bool TryParseDungeon(string key, out int region, out int index)
    {
        ArgumentNullException.ThrowIfNull(key);
        region = -1;
        index = -1;
        if (!key.StartsWith(LocationPrefix, StringComparison.Ordinal) ||
            !key.EndsWith(DungeonSuffix, StringComparison.Ordinal) ||
            key.Length <= LocationPrefix.Length + DungeonSuffix.Length)
        {
            return false;
        }

        var middle = key.AsSpan(LocationPrefix.Length, key.Length - LocationPrefix.Length - DungeonSuffix.Length);
        var slash = middle.IndexOf('/');
        if (slash <= 0 || slash == middle.Length - 1 ||
            !int.TryParse(middle[..slash], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedRegion) ||
            !int.TryParse(middle[(slash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedIndex))
        {
            return false;
        }

        region = parsedRegion;
        index = parsedIndex;
        return true;
    }
}
