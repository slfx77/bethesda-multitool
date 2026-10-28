using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Shadowkey;

/// <summary>
///     The coverage censuses of the Shadowkey mesh and zone documents (cut-2 plan sections 3.6 and 4.6). Each census is
///     taken from the source's own structure (the record's sections, the zone's files and rows), independent of what
///     the document builders consumed. Nothing is Dropped: what no typed element carries is NativeOnly with the row
///     that keeps it (the unused record vertices, cut-2 review finding 3; the corner heights of prototypes no drawn face
///     reaches, finding 4).
/// </summary>
internal static class ShadowkeyModelCoverage
{
    /// <summary>The kind of every mesh census element.</summary>
    public const string MeshElementKind = "shadowkey.mesh.section";

    /// <summary>The kind of every zone census element.</summary>
    public const string ZoneElementKind = "shadowkey.zone.element";

    /// <summary>The NativeOnly reason of the record vertices no face names.</summary>
    public const string UnusedVerticesReason =
        "record vertices no face names have no UV, so the UV vertex domain carries none of their positions; their " +
        "indices are in bmt.shadowkey.mesh.frames and their per-frame positions in bmt.shadowkey.mesh.unused-positions";

    /// <summary>The census identity of the record vertices no face names (present only when there are some).</summary>
    public const string UnusedVerticesIdentity = "unused-vertices";

    /// <summary>The census identity of the corner heights no terrain face draws (present only when there are some).</summary>
    public const string UnplacedHeightsIdentity = "zcp:heights-unplaced";

    /// <summary>The census identity of the <c>.sur</c> scroll (present only when a surface scrolls).</summary>
    public const string SurfaceScrollIdentity = "sur:scroll";

    /// <summary>The NativeOnly reason of a one-frame record's sequence.</summary>
    public const string StaticSequenceReason =
        "one frame: nothing moves; the sequence and its rate are retained in bmt.shadowkey.mesh.sequences";

    /// <summary>The mesh census evidence.</summary>
    public const string MeshEvidence =
        "The record's own walk: the header, one element per frame's positions (the vertices faces name), the " +
        "vertices no face names when there are any, the UV and face blocks, the texture header, one element per skin " +
        "(and, for a skin taller than wide, one for the rows the game never shows) and one per sequence (the texel " +
        "block splits into its skins).";

    /// <summary>The zone census evidence.</summary>
    public const string ZoneEvidence =
        "The zone's own files: the .zmp header and cells, the .zcp heights (split into the prototypes a drawn face " +
        "reaches, those an interior cell or a border cell beside one uses, and, when there are any, the rest), bytes 33 " +
        "and 34 of its records, the .sur rows (and their scroll, when a surface scrolls), " +
        "one element per .ztx texture, the .pal, .zlu, .zfg and .zsk, one element per .ent placement, the .zon, .pth, " +
        ".stn and .sta files, the zone's model list, and one element per script a created row loads with one for what " +
        "the scripts hold beyond their Init literals.";

    /// <summary>The NativeOnly reasons of the zone census.</summary>
    public static IReadOnlyDictionary<string, string> ZoneReasons { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["zmp:header"] = "name, author and description strings (also in bmt.shadowkey.zone.header)",
        ["zcp:heights-unplaced"] =
            "the corner heights of prototypes used only by cells no drawn face reaches (border cells beside no interior " +
            "cell) are drawn by no face; kept in bmt.shadowkey.zone.prototypes (floorCorners, ceilingCorners)",
        ["zcp:bytes-33-34"] = "not read by the zone draw path (bmt.shadowkey.zone.prototypes byte33, byte34)",
        ["sur:scroll"] = "4/256 tile per rendered frame; the frame rate is not established, so the terrain is drawn " +
                         "at frame 0 (bmt.shadowkey.zone.surfaces)",
        ["zfg"] = "view-dependent fog, not drawn at zero view distance (bmt.shadowkey.zone.fog; the curve in " +
                  "bmt.shadowkey.zone.terrain)",
        ["zon"] = "markers wait for the cut-2 marker contract (bmt.shadowkey.zone.triggers)",
        ["pth"] = "markers wait for the cut-2 marker contract (bmt.shadowkey.zone.paths)",
        ["stn"] = "markers wait for the cut-2 marker contract (bmt.shadowkey.zone.locks)",
        ["sta"] = "markers wait for the cut-2 marker contract (bmt.shadowkey.zone.sta)",
        [ScriptCallsOutsideInitIdentity] =
            "calls outside Init, conditional Init calls, calls on other entities and non-literal arguments are not run " +
            "(the static zone is the state before the first tick); each row's Init literals are in " +
            "bmt.shadowkey.zone.placements (init)"
    };

    /// <summary>The census identity of what the loaded scripts hold beyond their Init literals.</summary>
    public const string ScriptCallsOutsideInitIdentity = "script-calls-outside-init";

    /// <summary>The census identity of one loaded script, by its normalized path.</summary>
    public static string ScriptIdentity(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return "script:" + path;
    }

    /// <summary>The NativeOnly reason of a skin's rows the game never shows (a skin taller than wide).</summary>
    public const string UnshownRowsReason =
        "6r51.app masks v with the skin width's mask (0x1005116C), so rows width..height-1 are never shown; the image " +
        "holds the shown rows and these stay in bmt.shadowkey.mesh.unshown-rows";

    /// <summary>The NativeOnly reason of an id-1 <c>.ent</c> row.</summary>
    public const string CameraStartReason =
        "an id-1 row is the camera start InitLevel writes into the camera entity (0x10025C64), not an entity; not " +
        "composed, kept in bmt.shadowkey.zone.placements";

    /// <summary>The NativeOnly reason of an <c>.ent</c> row whose id read signed is below 1.</summary>
    public const string UncreatedReason =
        "InitLevel creates nothing for an id below 1 (its signed compare at 0x10025C64); not composed, kept in " +
        "bmt.shadowkey.zone.placements";

    /// <summary>The census identity of skin <paramref name="skin" />'s unshown rows.</summary>
    public static string UnshownRowsIdentity(int skin)
    {
        return string.Create(CultureInfo.InvariantCulture, $"skin:{skin}:unshown-rows");
    }

    /// <summary>The NativeOnly reason of a placement that resolves to no resident mesh.</summary>
    public const string UnresolvedPlacementReason =
        "the placement resolves to no resident mesh (entities.txt, the zone's model list and the pack); kept in " +
        "bmt.shadowkey.zone.placements";

    /// <summary>The mesh census identities with their classification (Typed unless a reason is given).</summary>
    public static IReadOnlyList<(string Identity, string? Reason)> MeshIdentities(ShadowkeyMesh mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var rows = new List<(string, string?)> { ("header", null) };
        for (var frame = 0; frame < mesh.FrameCount; frame++)
        {
            rows.Add((string.Create(CultureInfo.InvariantCulture, $"positions:{frame}"), null));
        }

        if (ShadowkeyMeshModelGeometry.UnusedVertices(mesh).Count > 0)
        {
            rows.Add((UnusedVerticesIdentity, UnusedVerticesReason));
        }

        rows.Add(("uvs", null));
        rows.Add(("faces", null));
        rows.Add(("texture-header", null));
        var unshown = mesh.Textures.Height > mesh.Textures.Width;
        for (var skin = 0; skin < mesh.Textures.Skins.Count; skin++)
        {
            rows.Add((string.Create(CultureInfo.InvariantCulture, $"skin:{skin}"), null));
            if (unshown)
            {
                rows.Add((UnshownRowsIdentity(skin), UnshownRowsReason));
            }
        }

        var animated = mesh.FrameCount > 1;
        for (var sequence = 0; sequence < mesh.Sequences.Count; sequence++)
        {
            rows.Add((string.Create(CultureInfo.InvariantCulture, $"sequence:{sequence}"),
                animated ? null : StaticSequenceReason));
        }

        return rows.AsReadOnly();
    }

    /// <summary>The mesh census.</summary>
    public static ModelSourceCoverage Mesh(AssetReference source, ShadowkeyMesh mesh, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Build(source, MeshEvidence, MeshElementKind, MeshIdentities(mesh), cancellationToken);
    }

    /// <summary>The zone census identities with their classification (Typed unless a reason is given).</summary>
    /// <param name="textureCount">The <c>.ztx</c> texture count.</param>
    /// <param name="placements">The <c>.ent</c> rows and where their chains land.</param>
    /// <param name="hasSta">Whether the zone carries a <c>.sta</c> file.</param>
    /// <param name="hasUnplacedPrototypes">Whether some prototype reaches no drawn face (<see cref="HasUnplacedPrototypes" />).</param>
    /// <param name="hasScrollingSurface">Whether some <c>.sur</c> row carries flag 0x40 or 0x80.</param>
    public static IReadOnlyList<(string Identity, string? Reason)> ZoneIdentities(int textureCount,
        IReadOnlyList<ShadowkeyZonePlacement> placements, bool hasSta, bool hasUnplacedPrototypes, bool hasScrollingSurface)
    {
        return ZoneIdentities(textureCount, placements, hasSta, hasUnplacedPrototypes, hasScrollingSurface, []);
    }

    /// <summary>
    ///     The zone census identities with the loaded scripts (<paramref name="scripts" />, normalized paths in ordinal
    ///     order): after the model list one Typed element per script (its Init literals reach the placements) and, when
    ///     there is any, <see cref="ScriptCallsOutsideInitIdentity" /> (NativeOnly).
    /// </summary>
    public static IReadOnlyList<(string Identity, string? Reason)> ZoneIdentities(int textureCount,
        IReadOnlyList<ShadowkeyZonePlacement> placements, bool hasSta, bool hasUnplacedPrototypes, bool hasScrollingSurface,
        IReadOnlyList<string> scripts)
    {
        ArgumentNullException.ThrowIfNull(placements);
        ArgumentNullException.ThrowIfNull(scripts);
        var rows = new List<(string, string?)> { Row("zmp:header"), Row("zmp:cells"), Row("zcp:heights") };
        if (hasUnplacedPrototypes)
        {
            rows.Add(Row(UnplacedHeightsIdentity));
        }

        rows.Add(Row("zcp:bytes-33-34"));
        rows.Add(Row("sur"));
        if (hasScrollingSurface)
        {
            rows.Add(Row(SurfaceScrollIdentity));
        }

        for (var texture = 0; texture < textureCount; texture++)
        {
            rows.Add((string.Create(CultureInfo.InvariantCulture, $"ztx:{texture}"), null));
        }

        rows.Add(Row("pal"));
        rows.Add(Row("zlu"));
        rows.Add(Row("zfg"));
        rows.Add(Row("zsk"));
        for (var index = 0; index < placements.Count; index++)
        {
            rows.Add((string.Create(CultureInfo.InvariantCulture, $"ent:{index}"), PlacementReason(placements[index])));
        }

        rows.Add(Row("zon"));
        rows.Add(Row("pth"));
        rows.Add(Row("stn"));
        if (hasSta)
        {
            rows.Add(Row("sta"));
        }

        rows.Add(Row("models-list"));
        foreach (var script in scripts)
        {
            rows.Add((ScriptIdentity(script), null));
        }

        if (scripts.Count > 0)
        {
            rows.Add(Row(ScriptCallsOutsideInitIdentity));
        }

        return rows.AsReadOnly();
    }

    /// <summary>The zone census.</summary>
    public static ModelSourceCoverage Zone(AssetReference source, int textureCount,
        IReadOnlyList<ShadowkeyZonePlacement> placements, bool hasSta, bool hasUnplacedPrototypes,
        bool hasScrollingSurface, CancellationToken cancellationToken)
    {
        return Zone(source, textureCount, placements, hasSta, hasUnplacedPrototypes, hasScrollingSurface, [],
            cancellationToken);
    }

    /// <summary>The zone census with the loaded scripts (see <see cref="ZoneIdentities(int, IReadOnlyList{ShadowkeyZonePlacement}, bool, bool, bool, IReadOnlyList{string})" />).</summary>
    public static ModelSourceCoverage Zone(AssetReference source, int textureCount,
        IReadOnlyList<ShadowkeyZonePlacement> placements, bool hasSta, bool hasUnplacedPrototypes,
        bool hasScrollingSurface, IReadOnlyList<string> scripts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Build(source, ZoneEvidence, ZoneElementKind,
            ZoneIdentities(textureCount, placements, hasSta, hasUnplacedPrototypes, hasScrollingSurface, scripts),
            cancellationToken);
    }

    /// <summary>
    ///     True when some <c>.zcp</c> prototype reaches no drawn face, so no terrain face draws its corner heights. A
    ///     prototype is placed when a cell whose heights a face reads uses it: an interior cell (1..W-2 x 1..H-2, open or
    ///     blocked: its floor, ceiling and walls), or a border cell sharing an edge with one (the interior cell's walls
    ///     read its floor and ceiling corners and its band slots). The four grid corner cells reach no face's heights.
    ///     Retail: 6 prototypes in 3 zones are unplaced under this rule, each used only by grid corner cells (dstar_w 2,
    ///     fearfrst 3, lakvan 1); the former open-cell rule counted raiders 34 of 99, crypt2 118 of 341, dstar_w 669 of
    ///     1,946, ffarena 71 of 965, azra 107 of 11,828.
    /// </summary>
    public static bool HasUnplacedPrototypes(ShadowkeyZoneMap map, int prototypeCount)
    {
        ArgumentNullException.ThrowIfNull(map);
        var placed = new bool[prototypeCount];
        var distinct = 0;
        for (var y = 0; y < map.Height; y++)
        {
            for (var x = 0; x < map.Width; x++)
            {
                var cell = map.Cell(x, y);
                if (ReachesAFace(map, x, y) && cell.PrototypeIndex < prototypeCount && !placed[cell.PrototypeIndex])
                {
                    placed[cell.PrototypeIndex] = true;
                    distinct++;
                }
            }
        }

        return distinct < prototypeCount;
    }

    /// <summary>Whether cell (x, y) is interior or a border cell sharing an edge with an interior cell.</summary>
    private static bool ReachesAFace(ShadowkeyZoneMap map, int x, int y)
    {
        static bool Interior(ShadowkeyZoneMap grid, int column, int row)
        {
            return column >= 1 && row >= 1 && column <= grid.Width - 2 && row <= grid.Height - 2;
        }

        return Interior(map, x, y) || Interior(map, x - 1, y) || Interior(map, x + 1, y) || Interior(map, x, y - 1) ||
               Interior(map, x, y + 1);
    }

    /// <summary>
    ///     The NativeOnly reason of a placement's <c>ent:&lt;i&gt;</c> element: a camera-start row, a row that creates
    ///     nothing, an unresolved one, else none (composed).
    /// </summary>
    private static string? PlacementReason(ShadowkeyZonePlacement placement)
    {
        if (placement.IsCameraStart)
        {
            return CameraStartReason;
        }

        if (!placement.IsCreated)
        {
            return UncreatedReason;
        }

        return placement.IsResolved ? null : UnresolvedPlacementReason;
    }

    private static (string, string?) Row(string identity)
    {
        return (identity, ZoneReasons.GetValueOrDefault(identity));
    }

    private static ModelSourceCoverage Build(AssetReference source, string evidence, string kind,
        IReadOnlyList<(string Identity, string? Reason)> rows, CancellationToken cancellationToken)
    {
        var elements = rows.Select(row => new ModelSourceElement(row.Identity, kind)).ToList();
        var classifications = rows.Select(static row => row.Reason is null
            ? new ModelSourceClassification(row.Identity, ModelSourceCoverageKind.Typed)
            : new ModelSourceClassification(row.Identity, ModelSourceCoverageKind.NativeOnly, row.Reason)).ToList();
        return new ModelSourceCoverage(source, evidence, elements, classifications, cancellationToken);
    }
}
