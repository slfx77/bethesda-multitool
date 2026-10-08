using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

namespace BethesdaMultitool.Core.Worlds.OblivionMobile;

/// <summary>
///     One Oblivion mobile level as the world adapter reads it, once, when the catalog is built: its <c>.jtm</c> tile map
///     (<see cref="OblivionMobileTileMap" />), the atlas the scripts pair it with (<see cref="OblivionMobileAtlas" />, through
///     <see cref="OblivionMobileAtlasPairing" />), the scripts that load it, and why it shows nothing or no tile art.
/// </summary>
/// <remarks>
///     <para>
///         <b>Map or refusal.</b> A level whose <c>.jtm</c> reads offers a map; one that does not read (or is absent, or over
///         the install's read budget) is listed with <see cref="Refusal" /> and opens nothing.
///     </para>
///     <para>
///         <b>Tile art.</b> A <c>.jtm</c> never names its atlas; the <c>.scr</c> scripts pair it, as the two halves of a
///         <c>LOADMAP</c>. A level draws with tile art only when exactly one atlas is paired with it and that atlas reads;
///         otherwise <see cref="ArtReason" /> says why, and the level still shows its passability, cell grid and markers
///         (the passability and the tile ids need no atlas). Retail: 16 of 17 levels pair with one atlas each; <c>l01_r</c>
///         is the orphan no script loads.
///     </para>
/// </remarks>
internal sealed class OblivionMobileWorldLevel
{
    /// <summary>The smallest passability value of a half-cell blocker.</summary>
    public const byte FirstHalfBlocker = 2;

    /// <summary>Creates a level; <see cref="OblivionMobileWorldCatalogBuilder" /> reads it.</summary>
    /// <param name="stem">The <c>.jtm</c> stem as the install spells it.</param>
    /// <param name="fileName">The <c>.jtm</c> file name as the install spells it.</param>
    /// <param name="map">The tile map, or null when it does not read.</param>
    /// <param name="refusal">Why the level opens nothing, or null.</param>
    /// <param name="atlasName">The one atlas file the scripts pair it with, or null.</param>
    /// <param name="atlas">That atlas, or null when there is none or it does not read.</param>
    /// <param name="artReason">Why the level has no tile art, or null when it has.</param>
    /// <param name="loadedBy">The scripts that load the level, in name order.</param>
    public OblivionMobileWorldLevel(string stem, string fileName, OblivionMobileTileMap? map, string? refusal,
        string? atlasName, OblivionMobileAtlas? atlas, string? artReason, IReadOnlyList<string> loadedBy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stem);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(loadedBy);
        if ((map is null) == (refusal is null))
        {
            throw new ArgumentException("A level has either a map or a refusal.", nameof(refusal));
        }

        Key = OblivionMobileWorldIds.Key(stem);
        Stem = stem;
        FileName = fileName;
        Map = map;
        Refusal = refusal;
        AtlasName = atlasName;
        Atlas = atlas;
        ArtReason = atlas is null ? artReason ?? "no atlas" : null;
        LoadedBy = loadedBy;
        if (map is null)
        {
            return;
        }

        LiveTiles = map.ForegroundLayer.Count(static id => id != 0);
        HalfBlockers = map.Passability.Count(IsHalfBlocker);
    }

    /// <summary>The lower-case stem, the level's identity (<see cref="OblivionMobileWorldIds" />).</summary>
    public string Key { get; }

    /// <summary>The <c>.jtm</c> stem as the install spells it.</summary>
    public string Stem { get; }

    /// <summary>The <c>.jtm</c> file name as the install spells it.</summary>
    public string FileName { get; }

    /// <summary>The tile map, or null when the level opens nothing.</summary>
    public OblivionMobileTileMap? Map { get; }

    /// <summary>Why the level opens nothing, or null when it shows a map.</summary>
    public string? Refusal { get; }

    /// <summary>The one atlas file the scripts pair the level with, or null.</summary>
    public string? AtlasName { get; }

    /// <summary>The paired atlas, or null when there is none or it does not read.</summary>
    public OblivionMobileAtlas? Atlas { get; }

    /// <summary>Why the level draws no tile art, or null when it does.</summary>
    public string? ArtReason { get; }

    /// <summary>The scripts whose <c>LOADMAP</c> loads the level, in name order.</summary>
    public IReadOnlyList<string> LoadedBy { get; }

    /// <summary>The non-zero cells of the last tile layer, the live object layer the scripts change at run time.</summary>
    public int LiveTiles { get; }

    /// <summary>Cells whose passability is 2 to 5, the engine's half-cell blockers.</summary>
    public int HalfBlockers { get; }

    /// <summary>Whether the level shows a map.</summary>
    public bool HasMap => Map is not null;

    /// <summary>The FormID of the level's <c>OMAP</c> record (<see cref="OblivionMobileRecordSource.TileMapFormId" />).</summary>
    public uint FormId => OblivionMobileRecordSource.TileMapFormId(Stem);

    /// <summary>Whether a passability value is a half-cell blocker (2 to 5; which half each blocks is not established).</summary>
    /// <param name="value">The passability value.</param>
    /// <returns>True for 2 to 5.</returns>
    public static bool IsHalfBlocker(byte value)
    {
        return value is >= FirstHalfBlocker and <= OblivionMobileTileMap.MaximumPassability;
    }
}
