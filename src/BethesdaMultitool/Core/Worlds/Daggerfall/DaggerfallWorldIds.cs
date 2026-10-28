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
///     <para>
///         Wildernesses: <c>daggerfall/location/17/684/wilderness</c>, the location's resident terrain block (entry, document
///         and frame); its scene places the ground and sixteen scenery chunks by <see cref="WildernessModel(int, int, string, DaggerfallRmbClimate, string)" />
///         (<c>daggerfall/wilderness/17/684/126,184/231-winter/ground</c>, <c>.../scenery/0</c> to <c>/15</c>) and the
///         location's city blocks read objects only by <see cref="BlockObjectsModel" />
///         (<c>daggerfall/rmb/231-winter/objects/RESIAL07.RMB</c>).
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

    /// <summary>The suffix that turns a location's identity into its wilderness's.</summary>
    public const string WildernessSuffix = "/wilderness";

    /// <summary>
    ///     The prefix of a wilderness's model keys: then the location's region and index, the scenario's token
    ///     (<see cref="DaggerfallWildernessScenario.Token" />), the climate set's token and the part
    ///     (<see cref="GroundPart" /> or <see cref="SceneryPart" />).
    /// </summary>
    public const string WildernessModelPrefix = "daggerfall/wilderness/";

    /// <summary>The part of a wilderness's ground model key.</summary>
    public const string GroundPart = "ground";

    /// <summary>The segment of a wilderness's scenery chunk model key, followed by a slash and the chunk.</summary>
    public const string ScenerySegment = "scenery";

    /// <summary>
    ///     The model key segment of a block read objects only (its models and flats, without its ground and scenery, which a
    ///     wilderness draws from its terrain): <c>daggerfall/rmb/TOKEN/objects/NAME.RMB</c>.
    /// </summary>
    public const string ObjectsSegment = "objects";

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

    /// <summary>The entry, document and frame of a location's wilderness.</summary>
    /// <param name="region">The region index.</param>
    /// <param name="index">The location's index in the region's MAPNAMES table.</param>
    /// <returns>The identity.</returns>
    public static string Wilderness(int region, int index)
    {
        return Location(region, index) + WildernessSuffix;
    }

    /// <summary>The region and location a wilderness identity names, or false for any other identity.</summary>
    /// <param name="key">An identity.</param>
    /// <param name="region">The region index on success.</param>
    /// <param name="index">The location index on success.</param>
    /// <returns>True for <c>daggerfall/location/R/I/wilderness</c> with decimal R and I.</returns>
    public static bool TryParseWilderness(string key, out int region, out int index)
    {
        return TryParseChild(key, WildernessSuffix, out region, out index);
    }

    /// <summary>The part of a scenery chunk's model key: <c>scenery/&lt;chunk&gt;</c>.</summary>
    /// <param name="chunk">The chunk, 0 to 15.</param>
    /// <returns>The part.</returns>
    public static string SceneryPart(int chunk)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(chunk);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(chunk, DaggerfallWildernessScenery.ChunkCount);
        return ScenerySegment + "/" + chunk.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     A wilderness model key: <c>daggerfall/wilderness/R/I/SCENARIO/CLIMATE/PART</c> (for example
    ///     <c>daggerfall/wilderness/17/684/126,184/231-winter/ground</c>). The key names its location, so a model asked for
    ///     after its level left the source's cache is rebuilt from the catalog (review WR-06); the scenario and the climate
    ///     set are in it because the resident maps depend on the arrival pixel and the departure's nature table, and the
    ///     ground and the sprites on the climate set.
    /// </summary>
    /// <param name="region">The region index.</param>
    /// <param name="index">The location index.</param>
    /// <param name="scenarioToken">The scenario's token.</param>
    /// <param name="climate">The climate set.</param>
    /// <param name="part"><see cref="GroundPart" /> or <see cref="SceneryPart" />.</param>
    /// <returns>The key.</returns>
    public static string WildernessModel(int region, int index, string scenarioToken, DaggerfallRmbClimate climate,
        string part)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(region);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentException.ThrowIfNullOrWhiteSpace(scenarioToken);
        ArgumentNullException.ThrowIfNull(climate);
        ArgumentException.ThrowIfNullOrWhiteSpace(part);
        return string.Create(CultureInfo.InvariantCulture,
            $"{WildernessModelPrefix}{region}/{index}/{scenarioToken}/{climate.Token}/{part}");
    }

    /// <summary>A loaded wilderness's model key for a part.</summary>
    /// <param name="level">The wilderness.</param>
    /// <param name="part"><see cref="GroundPart" /> or <see cref="SceneryPart" />.</param>
    /// <returns>The key.</returns>
    internal static string WildernessModel(DaggerfallWildernessLevel level, string part)
    {
        ArgumentNullException.ThrowIfNull(level);
        return WildernessModel(level.Document.Region, level.Document.LocationIndex, level.Scenario.Token, level.Climate,
            part);
    }

    /// <summary>The parts a wilderness model key names, or false for any other key.</summary>
    /// <param name="key">A model key.</param>
    /// <param name="region">The region index on success.</param>
    /// <param name="index">The location index on success.</param>
    /// <param name="scenarioToken">The scenario's token on success.</param>
    /// <param name="climate">The climate set on success.</param>
    /// <param name="chunk">The scenery chunk on success, or -1 for the ground.</param>
    /// <returns>True for a key of <see cref="WildernessModel(int, int, string, DaggerfallRmbClimate, string)" />'s form.</returns>
    public static bool TryParseWildernessModel(string key, out int region, out int index,
        [NotNullWhen(true)] out string? scenarioToken, [NotNullWhen(true)] out DaggerfallRmbClimate? climate,
        out int chunk)
    {
        ArgumentNullException.ThrowIfNull(key);
        region = -1;
        index = -1;
        scenarioToken = null;
        climate = null;
        chunk = -1;
        if (!key.StartsWith(WildernessModelPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var parts = key[WildernessModelPrefix.Length..].Split('/');
        if (parts.Length is not (5 or 6) || parts[2].Length == 0 ||
            !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedRegion) ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedIndex) ||
            !DaggerfallRmbClimate.TryParseToken(parts[3], out var parsedClimate))
        {
            return false;
        }

        var parsedChunk = -1;
        if (parts.Length == 5)
        {
            if (!string.Equals(parts[4], GroundPart, StringComparison.Ordinal))
            {
                return false;
            }
        }
        else if (!string.Equals(parts[4], ScenerySegment, StringComparison.Ordinal) ||
                 !int.TryParse(parts[5], NumberStyles.None, CultureInfo.InvariantCulture, out parsedChunk) ||
                 parsedChunk >= DaggerfallWildernessScenery.ChunkCount)
        {
            return false;
        }

        region = parsedRegion;
        index = parsedIndex;
        scenarioToken = parts[2];
        climate = parsedClimate;
        chunk = parsedChunk;
        return true;
    }

    /// <summary>
    ///     The model key of an exterior block read objects only (<see cref="ObjectsSegment" />), which a wilderness stands on
    ///     its plateau: <c>daggerfall/rmb/</c>, the climate set's token, <c>/objects/</c> and the entry name, upper case (for
    ///     example <c>daggerfall/rmb/231-winter/objects/RESIAL07.RMB</c>). It carries no ground shift: the shift moves only the
    ///     ground and scenery, which an objects-only block does not draw. <see cref="TryParseBlockModel" /> refuses it (its
    ///     name holds a slash).
    /// </summary>
    /// <param name="entryName">The entry name.</param>
    /// <param name="climate">The climate set the block's flats and meshes draw from.</param>
    /// <returns>The key.</returns>
    public static string BlockObjectsModel(string entryName, DaggerfallRmbClimate climate)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryName);
        ArgumentNullException.ThrowIfNull(climate);
        return BlockModelPrefix + climate.Token + "/" + ObjectsSegment + "/" + entryName.ToUpperInvariant();
    }

    /// <summary>The BLOCKS.BSA entry name and climate set an objects-only block key names, or false for any other key.</summary>
    /// <param name="key">A model key.</param>
    /// <param name="entryName">The entry name on success.</param>
    /// <param name="climate">The climate set on success.</param>
    /// <returns>True for <c>daggerfall/rmb/TOKEN/objects/NAME.RMB</c> with a valid token and a name free of separators.</returns>
    public static bool TryParseBlockObjectsModel(string key, [NotNullWhen(true)] out string? entryName,
        [NotNullWhen(true)] out DaggerfallRmbClimate? climate)
    {
        ArgumentNullException.ThrowIfNull(key);
        entryName = null;
        climate = null;
        if (!key.StartsWith(BlockModelPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var parts = key[BlockModelPrefix.Length..].Split('/');
        if (parts.Length != 3 || !string.Equals(parts[1], ObjectsSegment, StringComparison.Ordinal) ||
            parts[2].Length == 0 || !parts[2].EndsWith(".RMB", StringComparison.OrdinalIgnoreCase) ||
            !DaggerfallRmbClimate.TryParseToken(parts[0], out var parsed))
        {
            return false;
        }

        entryName = parts[2];
        climate = parsed;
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
