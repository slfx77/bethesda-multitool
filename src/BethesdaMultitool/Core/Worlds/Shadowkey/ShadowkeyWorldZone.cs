using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>
///     One zone of an install as the catalog reads it, once, through the BMT Shadowkey readers
///     (<c>Core/Formats/Travels/Shadowkey</c>): the <c>.zmp</c> grid (<see cref="ShadowkeyZoneMap" />, accepted first by the
///     zone reader's own probe, <see cref="ShadowkeyZoneModelProbe" />), the <c>.zcp</c> prototypes
///     (<see cref="ShadowkeyCellPrototypes" />, validated against the grid), the <c>.ent</c> placements, <c>.zon</c>
///     triggers, <c>.pth</c> paths, <c>.stn</c> locks and <c>.sur</c> rows (<see cref="ShadowkeyZoneFiles" />), the zone's
///     model list (<see cref="ShadowkeyTextTables.ParseModels(byte[], string)" />) and sprite list
///     (<see cref="ShadowkeyRecordSource.ParseSpriteList" />), and each placement's chain through <c>entities.txt</c>
///     (<see cref="ShadowkeyTextTables.Resolve" />). The parsed tables are small (the largest retail zone holds 1,072
///     placements and a 128 x 128 grid), so the zone keeps them: both views read them back without a second parse.
/// </summary>
/// <remarks>
///     <para>
///         <b>Views.</b> A zone shows a map when its <c>.zmp</c> is within the zone reader's budget
///         (<see cref="ShadowkeyZoneModelReader.MaximumSourceBytes" />), the probe accepts it, it parses, and its
///         <c>.zcp</c> parses and covers every cell, as the classic 2D pane requires (a cell carries only a prototype
///         index); otherwise it is listed with the reason (<see cref="Refusal" />). A placement, trigger, path or lock
///         file that is absent leaves its markers out; one that does not read is named in <see cref="Unreadable" />.
///     </para>
///     <para>
///         <b>3D.</b> A zone with a map shows a scene unless the zone reader would refuse it for a reason the catalog can
///         see (<see cref="SceneReason" />): a companion the reader requires is absent
///         (<see cref="ShadowkeyZoneSet.RequiredFamilies" />, the zone's model list, <c>entities.txt</c>,
///         <c>models.idx</c>, <c>models.huge</c>) or above its budget
///         (<see cref="ShadowkeyZoneSet.MaximumCompanionBytes" />), a small file it parses does not read, or the scene's
///         instances, the zone geometry plus one per resident placement, exceed the composer's
///         <see cref="ModelSceneComposer.MaximumPlacements" /> (the world composer composes every instance's document as one
///         placement; the worst retail zone, raiders, places 1,071 of 4,096). The
///         compressed <c>.zsk .ztx .zlu .zfg</c> and the <c>.pal</c> are parsed only by the reader, so a corrupt one shows
///         as a failed 3D load; the map's floor plan reads the <c>.ztx</c> and <c>.zlu</c> too, and is left out (the floor
///         relief shown, its label naming the file) when either does not read.
///     </para>
/// </remarks>
internal sealed class ShadowkeyWorldZone
{
    private ShadowkeyWorldZone(ShadowkeyWorldZoneFile file)
    {
        File = file;
    }

    /// <summary>The zone's files.</summary>
    public ShadowkeyWorldZoneFile File { get; }

    /// <summary>The zone's key (lower-case stem).</summary>
    public string Key => File.Key;

    /// <summary>The zone's stem as the install spells it.</summary>
    public string Stem => File.Stem;

    /// <summary>Why the zone shows no view, or null.</summary>
    public string? Refusal { get; private init; }

    /// <summary>The parsed grid, or null when the zone shows no view.</summary>
    public ShadowkeyZoneMap? Map { get; private init; }

    /// <summary>The parsed prototypes, validated against the grid, or null when the zone shows no view.</summary>
    public ShadowkeyCellPrototypes? Prototypes { get; private init; }

    /// <summary>The <c>.ent</c> placements, in file order; empty when the file is absent or does not read.</summary>
    public IReadOnlyList<ShadowkeyEntity> Placements { get; private init; } = [];

    /// <summary>Each placement's chain (entity id, <c>entities.txt</c>, the zone's model list), in file order.</summary>
    public IReadOnlyList<ShadowkeyModelResolution> Resolutions { get; private init; } = [];

    /// <summary>The <c>.zon</c> trigger rectangles; empty when absent or unreadable.</summary>
    public IReadOnlyList<ShadowkeyTriggerZone> Triggers { get; private init; } = [];

    /// <summary>The <c>.pth</c> paths; empty when absent or unreadable.</summary>
    public IReadOnlyList<ShadowkeyPath> Paths { get; private init; } = [];

    /// <summary>The <c>.stn</c> lock rows; empty when absent or unreadable.</summary>
    public IReadOnlyList<ShadowkeyLockEntry> Locks { get; private init; } = [];

    /// <summary>Whether the <c>.ent</c> file reads (it may hold no row).</summary>
    public bool HasPlacements { get; private init; }

    /// <summary>
    ///     The zone's parsed model list (<c>&lt;stem&gt;_models.txt</c>), the residency mask a script's SetModel is tested
    ///     against (review D-1), or null without a list.
    /// </summary>
    public ShadowkeyModelTable? Models { get; private init; }

    /// <summary>The <c>.sur</c> row count, or null when absent or unreadable.</summary>
    public int? Surfaces { get; private init; }

    /// <summary>The <c>.sur</c> rows (the map's floor plan reads them), or null when absent or unreadable.</summary>
    public IReadOnlyList<ShadowkeySurface>? SurfaceRows { get; private init; }

    /// <summary>The model slots the zone's model list loads, or null without a list.</summary>
    public int? Meshes { get; private init; }

    /// <summary>The number of <c>global.spr</c> slots the zone's sprite list names, or null without a list.</summary>
    public int? Sprites => SpriteSlots?.Count;

    /// <summary>
    ///     The <c>global.spr</c> slots the zone's sprite list names, in file order, or null without a list: a load list (the
    ///     game loads each listed slot that is not loaded yet; nothing indexes the list), which decides whether an effect's
    ///     creation slot is resident.
    /// </summary>
    public IReadOnlyList<int>? SpriteSlots { get; private init; }

    /// <summary>The files present that do not read, as <c>name: message</c>.</summary>
    public IReadOnlyList<string> Unreadable { get; private init; } = [];

    /// <summary>Why the zone offers no 3D view though it shows a map, or null.</summary>
    public string? SceneReason { get; private init; }

    /// <summary>The map rectangle of the zone's open cells, padded (the rectangle an entry frames on open), or null.</summary>
    public MapRectangle? OpenFrame { get; private init; }

    /// <summary>The placements whose chain lands on a model slot the zone's list loads.</summary>
    public int ResidentPlacements => Resolutions.Count(static resolution => resolution.IsResident);

    /// <summary>Whether the zone shows a map.</summary>
    public bool HasMap => Map is not null && Prototypes is not null;

    /// <summary>Whether the zone shows a scene.</summary>
    public bool HasScene => HasMap && SceneReason is null;

    /// <summary>The label: the zone name the <c>.zmp</c> header carries, else the stem.</summary>
    public string Label => Map is { ZoneName.Length: > 0 } map ? map.ZoneName : Stem;

    /// <summary>The <c>.zmp</c> file name the zone reader reads the zone from, or null.</summary>
    public string? GridFileName => File.GridFileName;

    /// <summary>Reads one zone (see the type remarks).</summary>
    /// <param name="install">The install.</param>
    /// <param name="file">The zone's files.</param>
    /// <param name="entities">The install's <c>entities.txt</c>, or null when it has none or it does not read.</param>
    /// <param name="cancellationToken">Cancels between files.</param>
    /// <returns>The zone.</returns>
    public static ShadowkeyWorldZone Read(ShadowkeyWorldInstall install, ShadowkeyWorldZoneFile file,
        ShadowkeyEntityTable? entities, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(file);
        var refusal = ReadGrid(install, file, out var map, out var prototypes);
        if (refusal is not null || map is null || prototypes is null)
        {
            return new ShadowkeyWorldZone(file) { Refusal = refusal ?? "the zone grid does not read" };
        }

        cancellationToken.ThrowIfCancellationRequested();
        var stem = file.Stem;
        var unreadable = new List<string>();
        var entity = TryParse(install, stem + ".ent", unreadable,
            static (bytes, name) => ShadowkeyZoneFiles.ParseEnt(bytes, name));
        var triggers = TryParse(install, stem + ".zon", unreadable,
            static (bytes, name) => ShadowkeyZoneFiles.ParseZon(bytes, name));
        var paths = TryParse(install, stem + ".pth", unreadable,
            static (bytes, name) => ShadowkeyZoneFiles.ParsePth(bytes, name));
        var locks = TryParse(install, stem + ".stn", unreadable,
            static (bytes, name) => ShadowkeyZoneFiles.ParseStn(bytes, name));
        var surfaces = TryParse(install, stem + ".sur", unreadable,
            static (bytes, name) => ShadowkeyZoneFiles.ParseSur(bytes, name));
        var models = TryParse(install, stem + ShadowkeyWorldInstall.ModelListSuffix, unreadable,
            static (bytes, name) => ShadowkeyTextTables.ParseModels(bytes, name));
        var sprites = install.Read(stem + ShadowkeyWorldInstall.SpriteListSuffix) is { } list
            ? ShadowkeyRecordSource.ParseSpriteList(list).AsReadOnly()
            : null;
        cancellationToken.ThrowIfCancellationRequested();

        var placements = entity?.Entities ?? [];
        var resolutions = Resolve(placements, entities, models);
        var resident = resolutions.Count(static resolution => resolution.IsResident);
        return new ShadowkeyWorldZone(file)
        {
            Map = map,
            Prototypes = prototypes,
            Placements = placements,
            Resolutions = resolutions,
            Triggers = triggers ?? [],
            Paths = paths ?? [],
            Locks = locks ?? [],
            HasPlacements = entity is not null,
            Surfaces = surfaces?.Count,
            SurfaceRows = surfaces,
            Meshes = models?.ResidentCount,
            Models = models,
            SpriteSlots = sprites,
            Unreadable = unreadable,
            OpenFrame = FindOpenFrame(map),
            SceneReason = FindSceneReason(install, stem, unreadable, entities is not null, resident)
        };
    }

    /// <summary>
    ///     The map rectangle of the open cells' bounding box, widened on every side by a twentieth of its larger extent and
    ///     at least one tile; null when every cell is blocked.
    /// </summary>
    /// <param name="map">The grid.</param>
    /// <returns>The rectangle, or null.</returns>
    public static MapRectangle? FindOpenFrame(ShadowkeyZoneMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        int minColumn = int.MaxValue, minRow = int.MaxValue, maxColumn = -1, maxRow = -1;
        for (var row = 0; row < map.Height; row++)
        {
            for (var column = 0; column < map.Width; column++)
            {
                if (map.IsBlocked(column, row))
                {
                    continue;
                }

                minColumn = Math.Min(minColumn, column);
                maxColumn = Math.Max(maxColumn, column);
                minRow = Math.Min(minRow, row);
                maxRow = Math.Max(maxRow, row);
            }
        }

        if (maxColumn < 0)
        {
            return null;
        }

        const double tile = ShadowkeyWorldFrame.UnitsPerTile;
        var width = (maxColumn - minColumn + 1) * tile;
        var height = (maxRow - minRow + 1) * tile;
        var margin = Math.Max(tile, Math.Max(width, height) / 20);
        return new MapRectangle(minColumn * tile - margin, -(maxRow + 1) * tile - margin, width + 2 * margin,
            height + 2 * margin);
    }

    /// <summary>Walks each placement's chain; without an entity table no id resolves.</summary>
    private static ShadowkeyModelResolution[] Resolve(IReadOnlyList<ShadowkeyEntity> placements,
        ShadowkeyEntityTable? entities, ShadowkeyModelTable? models)
    {
        var resolutions = new ShadowkeyModelResolution[placements.Count];
        for (var i = 0; i < placements.Count; i++)
        {
            var id = placements[i].EntityId;
            resolutions[i] = entities is null
                ? new ShadowkeyModelResolution(id, null, null)
                : ShadowkeyTextTables.Resolve(id, entities, models);
        }

        return resolutions;
    }

    /// <summary>Reads, probes and parses the grid and its prototypes; returns why there is no view, or null.</summary>
    private static string? ReadGrid(ShadowkeyWorldInstall install, ShadowkeyWorldZoneFile file,
        out ShadowkeyZoneMap? map, out ShadowkeyCellPrototypes? prototypes)
    {
        map = null;
        prototypes = null;
        if (file.GridFileName is not { } gridName)
        {
            return "the install holds no " + file.Stem + ShadowkeyWorldInstall.GridExtension;
        }

        var length = install.Length(gridName) ?? 0;
        if (length > ShadowkeyZoneModelReader.MaximumSourceBytes)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{gridName} is {length} bytes, more than the zone reader's {ShadowkeyZoneModelReader.MaximumSourceBytes}-byte budget");
        }

        var prototypeName = file.Stem + ".zcp";
        try
        {
            var grid = install.Read(gridName) ?? [];
            if (ShadowkeyZoneModelProbe.Probe(grid, true, gridName).Kind != ModelProbeKind.Supported)
            {
                return gridName + " does not read as a Shadowkey zone grid (the zone reader's probe refuses it)";
            }

            map = ShadowkeyZoneMap.Parse(ShadowkeyCompressedFile.Inflate(grid, gridName), gridName);
            if (install.Read(prototypeName) is not { } prototypeBytes)
            {
                map = null;
                return "the install holds no " + prototypeName + ", whose prototypes give every cell its heights";
            }

            prototypes = ShadowkeyCellPrototypes.Parse(ShadowkeyCompressedFile.Inflate(prototypeBytes, prototypeName),
                prototypeName);
            prototypes.ValidateAgainst(map, prototypeName);
            return null;
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            map = null;
            prototypes = null;
            return error.Message;
        }
    }

    /// <summary>Parses a small zone file, or returns null when it is absent or (named in the list) does not read.</summary>
    private static T? TryParse<T>(ShadowkeyWorldInstall install, string fileName, List<string> unreadable,
        Func<byte[], string, T> parse)
        where T : class
    {
        if (install.Find(fileName) is not { } path)
        {
            return null;
        }

        try
        {
            return parse(System.IO.File.ReadAllBytes(path), Path.GetFileName(path));
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            unreadable.Add(Path.GetFileName(path) + ": " + error.Message);
            return null;
        }
    }

    /// <summary>Why the zone reader would refuse the zone, as far as the catalog can see (see the type remarks).</summary>
    private static string? FindSceneReason(ShadowkeyWorldInstall install, string stem, List<string> unreadable,
        bool hasEntities, int resident)
    {
        var required = ShadowkeyZoneSet.RequiredFamilies.Select(family => stem + family)
            .Append(stem + ShadowkeyWorldInstall.ModelListSuffix)
            .Append(ShadowkeyWorldInstall.EntitiesFileName)
            .Append(ShadowkeyWorldInstall.PackIndexFileName)
            .Append(ShadowkeyWorldInstall.PackFileName)
            .ToList();
        var missing = required.Where(name => install.Find(name) is null).ToList();
        if (missing.Count > 0)
        {
            return "the zone reader needs " + string.Join(", ", missing) + " beside the zone, which the install lacks";
        }

        foreach (var name in required)
        {
            if (install.Length(name) is { } length && length > ShadowkeyZoneSet.MaximumCompanionBytes)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"{name} is {length} bytes, more than the zone reader's {ShadowkeyZoneSet.MaximumCompanionBytes}-byte companion budget");
            }
        }

        if (unreadable.Count > 0)
        {
            return "the zone reader refuses " + unreadable[0];
        }

        if (!hasEntities)
        {
            return "the zone reader refuses " + ShadowkeyWorldInstall.EntitiesFileName + ", which does not read";
        }

        return resident + 1 > ModelSceneComposer.MaximumPlacements
            ? string.Create(CultureInfo.InvariantCulture,
                $"the scene places {resident} resident meshes plus the zone geometry, more than the composer's {ModelSceneComposer.MaximumPlacements}")
            : null;
    }
}
