using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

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
///         its map pixel), <c>daggerfall/location/17/179/exterior</c> (the location's exterior, its RMB block grid) and
///         <c>daggerfall/location/17/179/dungeon</c> (the location's dungeon).
///     </para>
///     <para>
///         Documents: <c>daggerfall/world</c>, which the world, region and location entries all open (with different
///         <c>DefaultFrame</c>s), and one exterior or dungeon document per exterior or dungeon, whose identity is its entry's.
///         Such a document's identity is also its frame's world identity (<see cref="DaggerfallWorldFrame.DungeonCoordinates" />,
///         <see cref="DaggerfallExteriorFrame.Coordinates" />); a dungeon's is the model key of its composed geometry, while
///         an exterior's scene places one model per block, keyed by the climate set its ground and scenery draw from and the
///         block's BLOCKS.BSA entry name (<c>daggerfall/rmb/231-dry/RESIAL07.RMB</c>, <see cref="BlockModel" />), so a block
///         many locations of one climate use is one model key, and two climates never share a block document (RE-31: the
///         ground set and the nature set follow the location's climate). A block whose ground FALL.EXE stamps one tile row
///         south (the northmost row of a location with 8 block rows, <see cref="DaggerfallRmbSceneGround.ShiftsGround" />)
///         carries <see cref="GroundShiftedSegment" /> before its name
///         (<c>daggerfall/rmb/231-dry/ground-shifted/WALLAA04.RMB</c>), so the same block placed elsewhere is a different
///         document.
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

    /// <summary>The suffix that turns a location's identity into its exterior's.</summary>
    public const string ExteriorSuffix = "/exterior";

    /// <summary>
    ///     The prefix of an exterior block's model key, followed by its climate set's token
    ///     (<see cref="DaggerfallRmbClimate.Token" />), a slash, <see cref="GroundShiftedSegment" /> and a slash when its
    ///     ground is shifted, and its BLOCKS.BSA entry name.
    /// </summary>
    public const string BlockModelPrefix = "daggerfall/rmb/";

    /// <summary>
    ///     The model key segment of a block whose ground and scenery FALL.EXE stamps one tile row south
    ///     (<see cref="DaggerfallRmbSceneGround.ShiftsGround" />; RE-31, the northmost row of a location with 8 block rows).
    /// </summary>
    public const string GroundShiftedSegment = "ground-shifted";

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

    /// <summary>The entry, document and frame of a location's exterior.</summary>
    /// <param name="region">The region index.</param>
    /// <param name="index">The location's index in the region's MAPNAMES table.</param>
    /// <returns>The identity.</returns>
    public static string Exterior(int region, int index)
    {
        return Location(region, index) + ExteriorSuffix;
    }

    /// <summary>
    ///     The model key of an exterior block: <c>daggerfall/rmb/</c>, its climate set's token, a slash, for a block whose
    ///     ground is shifted <see cref="GroundShiftedSegment" /> and a slash, and its BLOCKS.BSA entry name, upper case
    ///     (for example <c>daggerfall/rmb/231-dry/RESIAL07.RMB</c>, or
    ///     <c>daggerfall/rmb/231-dry/ground-shifted/WALLAA04.RMB</c> for a shifted block).
    /// </summary>
    /// <param name="entryName">The entry name (for example <c>RESIAL07.RMB</c>).</param>
    /// <param name="climate">The climate set the block's ground and scenery draw from.</param>
    /// <param name="groundShifted">
    ///     Whether FALL.EXE stamps the block's ground one tile row south at this slot
    ///     (<see cref="DaggerfallRmbSceneGround.ShiftsGround" />).
    /// </param>
    /// <returns>The key.</returns>
    public static string BlockModel(string entryName, DaggerfallRmbClimate climate, bool groundShifted = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryName);
        ArgumentNullException.ThrowIfNull(climate);
        var shift = groundShifted ? GroundShiftedSegment + "/" : string.Empty;
        return BlockModelPrefix + climate.Token + "/" + shift + entryName.ToUpperInvariant();
    }

    /// <summary>
    ///     The BLOCKS.BSA entry name, climate set and ground shift an exterior block's model key names, or false for any
    ///     other key.
    /// </summary>
    /// <param name="key">A model key.</param>
    /// <param name="entryName">The entry name on success.</param>
    /// <param name="climate">The climate set on success.</param>
    /// <param name="groundShifted">Whether the key carries <see cref="GroundShiftedSegment" /> (false on failure).</param>
    /// <returns>
    ///     True for <c>daggerfall/rmb/TOKEN/NAME.RMB</c> or <c>daggerfall/rmb/TOKEN/ground-shifted/NAME.RMB</c> with a
    ///     valid token, the segment spelled exactly, and a name free of separators.
    /// </returns>
    public static bool TryParseBlockModel(string key, [NotNullWhen(true)] out string? entryName,
        [NotNullWhen(true)] out DaggerfallRmbClimate? climate, out bool groundShifted)
    {
        ArgumentNullException.ThrowIfNull(key);
        entryName = null;
        climate = null;
        groundShifted = false;
        if (!key.StartsWith(BlockModelPrefix, StringComparison.Ordinal) || key.Length == BlockModelPrefix.Length)
        {
            return false;
        }

        var rest = key[BlockModelPrefix.Length..];
        var slash = rest.IndexOf('/', StringComparison.Ordinal);
        if (slash <= 0 || !DaggerfallRmbClimate.TryParseToken(rest[..slash], out var parsed))
        {
            return false;
        }

        var name = rest[(slash + 1)..];
        var shifted = name.StartsWith(GroundShiftedSegment + "/", StringComparison.Ordinal);
        if (shifted)
        {
            name = name[(GroundShiftedSegment.Length + 1)..];
        }

        if (name.Length == 0 || name.Contains('/', StringComparison.Ordinal) ||
            !name.EndsWith(".RMB", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        entryName = name;
        climate = parsed;
        groundShifted = shifted;
        return true;
    }

    /// <summary>The region and location a dungeon identity names, or false for any other identity.</summary>
    /// <param name="key">An identity (a model key, for example).</param>
    /// <param name="region">The region index on success.</param>
    /// <param name="index">The location index on success.</param>
    /// <returns>True for <c>daggerfall/location/R/I/dungeon</c> with decimal R and I.</returns>
    public static bool TryParseDungeon(string key, out int region, out int index)
    {
        return TryParseChild(key, DungeonSuffix, out region, out index);
    }

    /// <summary>The region and location an exterior identity names, or false for any other identity.</summary>
    /// <param name="key">An identity.</param>
    /// <param name="region">The region index on success.</param>
    /// <param name="index">The location index on success.</param>
    /// <returns>True for <c>daggerfall/location/R/I/exterior</c> with decimal R and I.</returns>
    public static bool TryParseExterior(string key, out int region, out int index)
    {
        return TryParseChild(key, ExteriorSuffix, out region, out index);
    }

    private static bool TryParseChild(string key, string suffix, out int region, out int index)
    {
        ArgumentNullException.ThrowIfNull(key);
        region = -1;
        index = -1;
        if (!key.StartsWith(LocationPrefix, StringComparison.Ordinal) ||
            !key.EndsWith(suffix, StringComparison.Ordinal) ||
            key.Length <= LocationPrefix.Length + suffix.Length)
        {
            return false;
        }

        var middle = key.AsSpan(LocationPrefix.Length, key.Length - LocationPrefix.Length - suffix.Length);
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
