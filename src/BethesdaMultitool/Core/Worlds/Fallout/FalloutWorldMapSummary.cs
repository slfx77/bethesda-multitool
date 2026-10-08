using System.Globalization;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Fallout;

/// <summary>One stored elevation of a map as the catalog summarizes it.</summary>
/// <param name="Index">The elevation number, 0 to 2 (its clear flag bit, never its storage position).</param>
/// <param name="FloorTiles">Cells with a floor tile (art index above 1).</param>
/// <param name="RoofTiles">Cells with a roof tile.</param>
/// <param name="TileExtent">The rectangle its tiles draw over (<see cref="FalloutWorldFrame.TileExtent" />), or null.</param>
internal sealed record FalloutWorldElevationSummary(int Index, int FloorTiles, int RoofTiles, MapRectangle? TileExtent);

/// <summary>
///     One map as the catalog summarizes it, from <see cref="FalloutMapFile.TryParse" /> without a prototype resolver (the
///     header, the variables, the grids and the script lists; the object section stays undecoded until the map is shown),
///     keeping nothing of the file but these figures.
/// </summary>
/// <remarks>
///     The default elevation is the one <see cref="Rendering.Level2D.FalloutMapLevel2DSource" /> opens without an explicit
///     one: the header's player elevation when the map stores it, else the first stored elevation. Fallout 2's NewR1a and
///     NewR2a (flags 0x2, elevation 0 absent) start the player on elevation 0, so they open on elevation 1.
/// </remarks>
internal sealed class FalloutWorldMapSummary
{
    private FalloutWorldMapSummary(FalloutWorldMapFile file, FalloutWorldMapName? name)
    {
        File = file;
        Name = name;
    }

    /// <summary>The map file.</summary>
    public FalloutWorldMapFile File { get; }

    /// <summary>What the game's map table says about the map, or null when it does not name it.</summary>
    public FalloutWorldMapName? Name { get; }

    /// <summary>The lower-case stem, the map's identity key.</summary>
    public string Key => FalloutWorldIds.Key(File.Stem);

    /// <summary>The name the header carries, read to its terminator, or null when the map does not read.</summary>
    public string? HeaderName { get; private init; }

    /// <summary>The header's version word (19 Fallout 1, 20 Fallout 2).</summary>
    public uint Version { get; private init; }

    /// <summary>The header's elevation flags; a SET bit means that elevation is absent.</summary>
    public uint ElevationFlags { get; private init; }

    /// <summary>The hex the player starts on.</summary>
    public uint PlayerHex { get; private init; }

    /// <summary>The elevation the player starts on.</summary>
    public uint PlayerElevation { get; private init; }

    /// <summary>The direction the player starts facing.</summary>
    public uint PlayerRotation { get; private init; }

    /// <summary>The stored elevations, lowest first; empty when the map does not read.</summary>
    public IReadOnlyList<FalloutWorldElevationSummary> Elevations { get; private init; } = [];

    /// <summary>The elevation the map's entry opens (see the type remarks), or -1 when the map does not read.</summary>
    public int DefaultElevation { get; private init; } = -1;

    /// <summary>Why the map shows nothing, or null.</summary>
    public string? Refusal { get; private init; }

    /// <summary>Whether the map shows a map.</summary>
    public bool IsReadable => Refusal is null;

    /// <summary>The label of the map's entry: Fallout 2's lookup name, else the header's name without its extension.</summary>
    public string Label
    {
        get
        {
            if (Name?.LookupName is { Length: > 0 } lookup)
            {
                return lookup;
            }

            var name = string.IsNullOrWhiteSpace(HeaderName) ? File.Stem : HeaderName;
            var dot = name.LastIndexOf('.');
            return (dot > 0 ? name[..dot] : name).ToUpperInvariant();
        }
    }

    /// <summary>The summary of a stored elevation, or null when the map does not store it.</summary>
    /// <param name="elevation">The elevation number.</param>
    /// <returns>The summary, or null.</returns>
    public FalloutWorldElevationSummary? Elevation(int elevation)
    {
        return Elevations.FirstOrDefault(summary => summary.Index == elevation);
    }

    /// <summary>Summarizes a map.</summary>
    /// <param name="file">The map file.</param>
    /// <param name="bytes">Its bytes, or null when the install could not read them.</param>
    /// <param name="name">What the game's map table says about it, or null.</param>
    /// <returns>The summary; a map that does not read carries its <see cref="Refusal" />.</returns>
    public static FalloutWorldMapSummary Read(FalloutWorldMapFile file, byte[]? bytes, FalloutWorldMapName? name)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (bytes is null)
        {
            return new FalloutWorldMapSummary(file, name) { Refusal = "the install could not read " + file.Path };
        }

        if (!FalloutMapFile.TryParse(bytes, EnginePath.FileName(file.Path), out var map, out var error))
        {
            return new FalloutWorldMapSummary(file, name) { Refusal = error };
        }

        if (map.Elevations.Count == 0)
        {
            return new FalloutWorldMapSummary(file, name)
            {
                HeaderName = map.MapName,
                Version = map.Version,
                ElevationFlags = map.ElevationFlags,
                Refusal = string.Create(CultureInfo.InvariantCulture,
                    $"the elevation flags 0x{map.ElevationFlags:X} leave no elevation stored")
            };
        }

        var elevations = map.Elevations.Select(static elevation => new FalloutWorldElevationSummary(elevation.Index,
            elevation.Tiles.Count(static tile => tile.HasFloor), elevation.Tiles.Count(static tile => tile.HasRoof),
            FalloutWorldFrame.TileExtent(elevation.Tiles))).ToList();
        var wanted = map.PlayerElevation <= int.MaxValue ? (int)map.PlayerElevation : -1;
        var defaultElevation = elevations.Any(elevation => elevation.Index == wanted) ? wanted : elevations[0].Index;
        return new FalloutWorldMapSummary(file, name)
        {
            HeaderName = map.MapName,
            Version = map.Version,
            ElevationFlags = map.ElevationFlags,
            PlayerHex = map.PlayerPosition,
            PlayerElevation = map.PlayerElevation,
            PlayerRotation = map.PlayerOrientation,
            Elevations = elevations,
            DefaultElevation = defaultElevation
        };
    }
}
