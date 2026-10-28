using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Shadowkey;

/// <summary>The terrain node a face lands in (its canonical code is the enum value).</summary>
internal enum ShadowkeyTerrainNode
{
    /// <summary>Floors, ceiling undersides, risers, downstands and the tops of blocked cells (mesh <c>&lt;stem&gt; terrain</c>).</summary>
    Main,

    /// <summary>The tops of open cells whose ceiling underside is drawn: roofs over rooms.</summary>
    Roofs,

    /// <summary>The tops of open cells whose ceiling underside is 0xFF or hidden: lids over sky cells.</summary>
    SkyLids
}

/// <summary>What the terrain of one zone holds: faces and kept triangles per node and kind, the dropped and kept folds,
///     and the (texture, row) variants in image order.</summary>
internal sealed class ShadowkeyZoneTerrainCensus
{
    private const int Nodes = 3;
    private const int Kinds = 5;
    private readonly int[] _faces = new int[Nodes * Kinds];
    private readonly int[] _invertedKept = new int[Kinds];
    private readonly int[] _triangles = new int[Nodes * Kinds];
    private readonly List<(int Texture, int Row)> _variants = [];

    /// <summary>Triangles drawn.</summary>
    public int KeptTriangles { get; private set; }

    /// <summary>Triangles wound against their face's front and dropped (the game culls them from every side it draws).</summary>
    public int InvertedDropped { get; private set; }

    /// <summary>Kept triangles whose normal is perpendicular to their face's front axis (shown from the side they face).</summary>
    public int EdgeOn { get; private set; }

    /// <summary>Zero-area triangles, dropped.</summary>
    public int Degenerate { get; private set; }

    /// <summary>The (texture, row) variants, in first-use order: variant i is material i and image base + i.</summary>
    public IReadOnlyList<(int Texture, int Row)> Variants => _variants;

    /// <summary>Inverted triangles kept as stored (a see-through cell's walls, a floor drawn from below), all kinds.</summary>
    public int InvertedKeptTotal => _invertedKept.Sum();

    /// <summary>The drawn faces of a kind in a node.</summary>
    public int Faces(ShadowkeyTerrainNode node, ShadowkeyTileQuadKind kind)
    {
        return _faces[Index(node, kind)];
    }

    /// <summary>The kept triangles of a kind in a node.</summary>
    public int Triangles(ShadowkeyTerrainNode node, ShadowkeyTileQuadKind kind)
    {
        return _triangles[Index(node, kind)];
    }

    /// <summary>The inverted triangles of a kind kept as stored.</summary>
    public int InvertedKept(ShadowkeyTileQuadKind kind)
    {
        return _invertedKept[(int)kind];
    }

    internal void CountFace(ShadowkeyTerrainNode node, ShadowkeyTileQuadKind kind)
    {
        _faces[Index(node, kind)]++;
    }

    internal void CountTriangle(ShadowkeyTerrainNode node, ShadowkeyTileQuadKind kind)
    {
        _triangles[Index(node, kind)]++;
        KeptTriangles++;
    }

    internal void CountInvertedDropped()
    {
        InvertedDropped++;
    }

    internal void CountInvertedKept(ShadowkeyTileQuadKind kind)
    {
        _invertedKept[(int)kind]++;
    }

    internal void CountEdgeOn()
    {
        EdgeOn++;
    }

    internal void CountDegenerate()
    {
        Degenerate++;
    }

    internal void AddVariant(int texture, int row)
    {
        _variants.Add((texture, row));
    }

    private static int Index(ShadowkeyTerrainNode node, ShadowkeyTileQuadKind kind)
    {
        return (int)node * Kinds + (int)kind;
    }
}

/// <summary>The terrain document and where its optional nodes are (local indices), for the reader's layer sets.</summary>
/// <param name="Document">The terrain document.</param>
/// <param name="RoofsNode">The roofs node's local index, or null when no roof triangle is drawn.</param>
/// <param name="SkyLidsNode">The sky lids node's local index, or null when no sky lid triangle is drawn.</param>
/// <param name="Census">The counts.</param>
/// <param name="BaseImageCount">The <c>.ztx</c> base images, which precede the variants.</param>
internal sealed record ShadowkeyZoneTerrainResult(
    ModelDocument Document,
    int? RoofsNode,
    int? SkyLidsNode,
    ShadowkeyZoneTerrainCensus Census,
    int BaseImageCount)
{
    /// <summary>
    ///     The palette light program the terrain draws and its environment (a build with a
    ///     <see cref="ShadowkeyZoneLightRequest" />), or null for the light-row variants.
    /// </summary>
    public ShadowkeyZonePaletteLightResult? PaletteLight { get; init; }

    /// <summary>Why a requested palette light program is not drawn (the terrain then draws its variants), or null.</summary>
    public string? PaletteLightRefusal { get; init; }
}

/// <summary>
///     The terrain document of a Shadowkey zone, placed at the identity in the zone composition: every face of the one face
///     rule (<see cref="ShadowkeyTileQuads" />) textured as <c>6R51.APP</c> draws it (investigator and binding verifier
///     2026-10-26, design review applied; <c>docs/formats/shadowkey-6r51-zone-textures-20261026.md</c>).
/// </summary>
/// <remarks>
///     <para>
///         <b>Nodes.</b> <c>&lt;stem&gt; terrain</c> (Transform role) holds mesh <see cref="ShadowkeyTerrainNode.Main" />
///         (floors, undersides, risers, downstands, blocked-cell tops); its children <c>&lt;stem&gt; terrain roofs</c> and
///         <c>&lt;stem&gt; terrain sky lids</c> hold the tops of open cells whose underside is drawn, and whose underside
///         is not. A mesh exists only when it holds a triangle, a child node only with its mesh; a zone with no drawn
///         triangle (a grid without interior cells) is a root node without a mesh, no material and no layer set.
///     </para>
///     <para>
///         <b>Geometry.</b> One primitive per (kind, texture, row) per mesh, named <c>kind/ztxNN/rRR</c>, in first-use
///         order; three vertices per kept triangle (no sharing). A vertex is the nudged game vertex (x, row, height) in
///         mesh units (exact integers), normal zero with the Flat mode, color white. The game draws a quad as
///         (v0, v1, v2) and (v0, v2, v3); the document frame (x, row, height) reflects the game's (x, height, row), so each
///         is written reversed, (v2, v1, v0) and (v3, v2, v0). No <see cref="SceneFaceList" /> is stated: a quad's two
///         triangles may take two materials. A triangle whose cross product is zero is dropped; one wound against its
///         face's front is dropped, except a see-through cell's walls (flag 0x08) and a floor drawn from below (flag
///         0x04), which the game also draws from that side and which are kept as stored; a real triangle edge-on to the
///         front axis is kept (single-sided, it shows from the side it faces, as in the game).
///     </para>
///     <para>
///         <b>Texture coordinates</b> (<see cref="ShadowkeyZoneShading.TexelCoordinates" />): the game's u and v, half-texel
///         quantized (u &gt;&gt; 7, v &gt;&gt; 7), as U = (u &gt;&gt; 7) / 256 and V = 1 - (v &gt;&gt; 7) / 256 in texture
///         repeats (the PNG is top row first, the stored row 0 at its bottom), each triangle shifted by whole repeats so its
///         smallest U and V lie in [0, 1): exact multiples of 1/256. One sampler: Repeat, Nearest (one texel per pixel).
///     </para>
///     <para>
///         <b>Light</b> (stated approximation, owner decision O1 2026-10-26): each triangle draws through one opaque unlit
///         image per (texture, row) it uses, the texture's indexed PNG with <c>.zlu</c> row
///         <see cref="ShadowkeyZoneShading.TriangleRow" /> as its PLTE (<see cref="ShadowkeyModelImages.LightRowVariant" />),
///         at zero view distance. Images: the bank's base images first (unchanged), then the variants in first-use order;
///         materials: one per variant, <c>&lt;stem&gt;.ztxNN@rRR</c>, opaque, unlit, single-sided.
///     </para>
///     <para>
///         <b>Palette light</b> (a build with a <see cref="ShadowkeyZoneLightRequest" />: the world view's attached
///         sources; palette light adoption 7.3, <see cref="ShadowkeyZonePaletteLight" />): one primitive per (node,
///         texture), <c>lit/ztxNN</c>, in first-use order, its triangle list stated as its face list and the program's
///         streams beside it (the vertex light: each vertex's stored cell light and the face's passed cell, each triangle's
///         k; the stand-in: each triangle's row); one programmed material per texture, <c>&lt;stem&gt;.ztxNN light</c>,
///         unlit and single-sided over a copy of the texture's indexed PNG; no variant image. The same triangles, vertices
///         and texture coordinates as the variants' build, in the same order within a texture.
///     </para>
/// </remarks>
internal static class ShadowkeyZoneTerrain
{
    /// <summary>The roofs layer set's identity.</summary>
    public const string RoofsLayerSetId = "shadowkey.zone.roofs";

    /// <summary>The sky lids layer set's identity.</summary>
    public const string SkyLidsLayerSetId = "shadowkey.zone.sky-lids";

    /// <summary>The source kind both terrain layer sets carry.</summary>
    public const string LayerSourceKind = "bmt.shadowkey.zone.faces";

    /// <summary>The roofs layer set's label.</summary>
    public const string RoofsLabel =
        "Ceiling tops over rooms (6r51.app draws them when the eye is above the cell's ceiling reference)";

    /// <summary>The sky lids layer set's label.</summary>
    public const string SkyLidsLabel =
        "Ceiling tops over sky cells (drawn when the eye is above the cell's ceiling reference)";

    /// <summary>Half texels per texture repeat: 128 texels.</summary>
    private const int HalfTexelsPerRepeat = 256;

    /// <summary>The face kinds, in their canonical order.</summary>
    public static IReadOnlyList<ShadowkeyTileQuadKind> Kinds { get; } =
    [
        ShadowkeyTileQuadKind.Floor, ShadowkeyTileQuadKind.Underside, ShadowkeyTileQuadKind.Top,
        ShadowkeyTileQuadKind.Riser, ShadowkeyTileQuadKind.Downstand
    ];

    /// <summary>The terrain nodes, in their canonical order.</summary>
    public static IReadOnlyList<ShadowkeyTerrainNode> Nodes { get; } =
        [ShadowkeyTerrainNode.Main, ShadowkeyTerrainNode.Roofs, ShadowkeyTerrainNode.SkyLids];

    /// <summary>The name of a face kind (<c>floor</c>, <c>underside</c>, <c>top</c>, <c>riser</c>, <c>downstand</c>).</summary>
    public static string KindName(ShadowkeyTileQuadKind kind)
    {
        return kind.ToString().ToLowerInvariant();
    }

    /// <summary>The name of a node and its mesh: <c>&lt;stem&gt; terrain</c>, <c>... roofs</c>, <c>... sky lids</c>.</summary>
    public static string NodeName(string stem, ShadowkeyTerrainNode node)
    {
        ArgumentNullException.ThrowIfNull(stem);
        return node switch
        {
            ShadowkeyTerrainNode.Main => stem + " terrain",
            ShadowkeyTerrainNode.Roofs => stem + " terrain roofs",
            _ => stem + " terrain sky lids"
        };
    }

    /// <summary>A primitive's name: <c>kind/ztxNN/rRR</c>.</summary>
    public static string PrimitiveName(ShadowkeyTileQuadKind kind, int texture, int row)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{KindName(kind)}/ztx{texture:00}/r{row:00}");
    }

    /// <summary>A variant's material and image name: <c>&lt;stem&gt;.ztxNN@rRR</c>.</summary>
    public static string MaterialName(string stem, int texture, int row)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{stem}.ztx{texture:00}@r{row:00}");
    }

    /// <summary>The document position of a game vertex: (x, row, height) in mesh units, exact integers.</summary>
    public static Vector3 Position(ShadowkeyZonePoint point)
    {
        return new Vector3(point.X, point.Row, point.Height);
    }

    /// <summary>The node a face lands in (see the type remarks).</summary>
    public static ShadowkeyTerrainNode NodeOf(ShadowkeyTileQuad quad, ShadowkeyZoneMap map,
        ShadowkeyCellPrototypes prototypes, IReadOnlyList<ShadowkeySurface> surfaces)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(prototypes);
        var cell = map.Cell(quad.X, quad.Y);
        if (quad.Kind != ShadowkeyTileQuadKind.Top || cell.IsBlocked)
        {
            return ShadowkeyTerrainNode.Main;
        }

        return ShadowkeyTileQuads.IsDrawn(prototypes.Records[cell.PrototypeIndex].UndersideSurface, surfaces)
            ? ShadowkeyTerrainNode.Roofs
            : ShadowkeyTerrainNode.SkyLids;
    }

    /// <summary>Builds the terrain document of a zone set with its light-row variants (see the type remarks).</summary>
    /// <exception cref="InvalidDataException">A cell or a surface byte names a missing record.</exception>
    public static ShadowkeyZoneTerrainResult Build(ShadowkeyZoneSet zone, CancellationToken cancellationToken)
    {
        return Build(zone, null, cancellationToken);
    }

    /// <summary>
    ///     Builds the terrain document of a zone set, drawn by a palette light program when <paramref name="light" /> is
    ///     set, else by its light-row variants (see the type remarks).
    /// </summary>
    /// <exception cref="InvalidDataException">A cell or a surface byte names a missing record.</exception>
    public static ShadowkeyZoneTerrainResult Build(ShadowkeyZoneSet zone, ShadowkeyZoneLightRequest? light,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var builder = new TerrainBuilder(zone, light?.Program);
        var emitted = 0;
        foreach (var quad in ShadowkeyTileQuads.Enumerate(zone.Map, zone.PrototypeTable, zone.Surfaces))
        {
            if ((++emitted & 1023) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            builder.Add(quad);
        }

        var meshes = new List<SceneMesh>(3);
        var meshOf = new int?[Nodes.Count];
        foreach (var node in Nodes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var primitives = builder.Primitives(node);
            if (primitives.Count > 0)
            {
                meshOf[(int)node] = meshes.Count;
                meshes.Add(new SceneMesh(NodeName(zone.Stem, node), primitives));
            }
        }

        var children = new List<int>(2);
        int? roofsNode = null;
        int? skyLidsNode = null;
        if (meshOf[(int)ShadowkeyTerrainNode.Roofs] is not null)
        {
            roofsNode = 1 + children.Count;
            children.Add(roofsNode.Value);
        }

        if (meshOf[(int)ShadowkeyTerrainNode.SkyLids] is not null)
        {
            skyLidsNode = 1 + children.Count;
            children.Add(skyLidsNode.Value);
        }

        var name = NodeName(zone.Stem, ShadowkeyTerrainNode.Main);
        var nodes = new List<SceneNode>(3)
        {
            new(name, ShadowkeyMeshModelLayers.Identity, children, meshOf[(int)ShadowkeyTerrainNode.Main])
            {
                Role = SceneNodeRole.Transform
            }
        };
        foreach (var node in new[] { ShadowkeyTerrainNode.Roofs, ShadowkeyTerrainNode.SkyLids })
        {
            if (meshOf[(int)node] is { } mesh)
            {
                nodes.Add(new SceneNode(NodeName(zone.Stem, node), ShadowkeyMeshModelLayers.Identity, meshIndex: mesh)
                {
                    Role = SceneNodeRole.Transform
                });
            }
        }

        var palette = ShadowkeyModelImages.ZonePalette(zone.Stem, zone.PaletteBytes, zone.Inflated(".zlu"),
            zone.Location(zone.Stem + ".pal"),
            zone.InflatedLocation(".zlu", 0, ShadowkeyLightTable.PayloadLength));
        var census = builder.Census;
        var images = new List<SceneImage>(zone.TextureBytes.Count + census.Variants.Count);
        for (var n = 0; n < zone.TextureBytes.Count; n++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            images.Add(ShadowkeyModelImages.Texture(
                string.Create(CultureInfo.InvariantCulture, $"{zone.Stem}.ztx{n:00}"), zone.TextureBytes[n],
                zone.PaletteBytes, 0,
                zone.InflatedLocation(".ztx", ShadowkeyTextureBank.HeaderLength + (long)n * ShadowkeyTextureBank.TextureLength,
                    ShadowkeyTextureBank.TextureLength)));
        }

        var baseImages = images.Count;
        var zlu = zone.Inflated(".zlu");
        var materials = new List<SceneMaterial>(census.Variants.Count);
        var paletteLight = light is null
            ? null
            : LitMaterials(zone, light.Program, builder.LitTextures, images, materials, cancellationToken);
        foreach (var (texture, row) in census.Variants)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (row is < 0 or >= ShadowkeyLightTable.RowCount)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{zone.Stem}.zlu': a face draws through row {row}, outside its {ShadowkeyLightTable.RowCount} rows."));
            }

            var materialName = MaterialName(zone.Stem, texture, row);
            images.Add(ShadowkeyModelImages.LightRowVariant(materialName, images[texture], texture, texture,
                zone.LightTable, row, zlu.AsSpan(row * ShadowkeyModelImages.LightRowBytes, ShadowkeyModelImages.LightRowBytes)));
            materials.Add(new SceneMaterial(materialName, Vector4.One, new SceneTextureBinding(images.Count - 1, 0),
                SceneAlphaMode.Opaque, 0.5f, doubleSided: false, unlit: true));
        }

        var document = new ModelDocument(ShadowkeyModelFormatMetadata.ZoneFormatId, name, [new SceneDefinition(name, [0])],
            nodes, meshes, materials, images,
            [new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat, SceneTextureFilter.Nearest,
                SceneTextureFilter.Nearest)],
            sourceIdentity: zone.Stem + ".zmp#terrain", units: ShadowkeyModelUnits.PlacementUnits,
            sourceBasis: ShadowkeyModelUnits.ZoneBasis, palettes: [palette]);
        return new ShadowkeyZoneTerrainResult(document, roofsNode, skyLidsNode, census, baseImages)
        {
            PaletteLight = paletteLight
        };
    }

    /// <summary>
    ///     The programmed materials of a lit build, one per drawn texture in first-use order (material i draws
    ///     <paramref name="textures" />[i]), each over a copy of its texture's indexed PNG appended to
    ///     <paramref name="images" />, and the environment their programs name.
    /// </summary>
    private static ShadowkeyZonePaletteLightResult LitMaterials(ShadowkeyZoneSet zone,
        ShadowkeyZoneLightProgram program, IReadOnlyList<int> textures, List<SceneImage> images,
        List<SceneMaterial> materials, CancellationToken cancellationToken)
    {
        var bindings = new List<(int Texture, int Image, string Digest)>(textures.Count);
        var decoded = new List<ScenePaletteIndexImage>(textures.Count);
        foreach (var texture in textures)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var standard = images[texture].Source?.StandardPayload ??
                           throw new InvalidOperationException("A .ztx base image carries its indexed PNG.");
            var png = standard.Payload.CopyContent();
            images.Add(new SceneImage(images[texture].Name + " palette light", png));
            bindings.Add((texture, images.Count - 1, Convert.ToHexStringLower(SHA256.HashData(png))));
            decoded.Add(ScenePaletteIndexImage.Decode(png));
        }

        var zlu = zone.Inflated(".zlu");
        var zfg = zone.Inflated(".zfg");
        var id = ShadowkeyZonePaletteLight.EnvironmentId(program, zlu, zfg, bindings.Select(static b => b.Digest));
        var environment = ShadowkeyZonePaletteLight.Environment(id, zone.Stem, zlu, zfg, decoded,
            zone.InflatedLocation(".zlu", 0, ShadowkeyLightTable.PayloadLength),
            zone.InflatedLocation(".zfg", 0, ShadowkeyFogTable.PayloadLength));
        foreach (var (texture, image, digest) in bindings)
        {
            materials.Add(ScenePaletteLightMaterials.Create(ShadowkeyZonePaletteLight.MaterialName(zone.Stem, texture),
                new SceneTextureBinding(image, 0), ShadowkeyZonePaletteLight.Program(program, id, digest)));
        }

        return new ShadowkeyZonePaletteLightResult(environment, program, bindings.Count);
    }

    /// <summary>
    ///     The terrain's layer sets on the composed zone document (the reader declares them there, so the composer's
    ///     placement scoping does not rename them): roofs and sky lids, each default ON (owner decision O2 2026-10-26), its
    ///     one member the node at <paramref name="nodeOffset" /> plus its local index; none for an absent node.
    /// </summary>
    public static IReadOnlyList<SceneLayerSet> LayerSets(ShadowkeyZoneTerrainResult terrain, int nodeOffset,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        var sets = new List<SceneLayerSet>(2);
        if (terrain.RoofsNode is { } roofs)
        {
            sets.Add(new SceneLayerSet(RoofsLayerSetId, RoofsLabel, [nodeOffset + roofs], true, LayerSourceKind,
                cancellationToken: cancellationToken));
        }

        if (terrain.SkyLidsNode is { } lids)
        {
            sets.Add(new SceneLayerSet(SkyLidsLayerSetId, SkyLidsLabel, [nodeOffset + lids], true, LayerSourceKind,
                cancellationToken: cancellationToken));
        }

        return sets;
    }

    /// <summary>The floor of a division (the half-texel coordinates may be negative).</summary>
    private static int FloorDivide(int value, int divisor)
    {
        var quotient = value / divisor;
        return value % divisor < 0 ? quotient - 1 : quotient;
    }

    /// <summary>Accumulates the kept triangles of one zone into primitives and variants.</summary>
    private sealed class TerrainBuilder
    {
        private readonly Dictionary<int, int> _litMaterials = [];
        private readonly List<int> _litTextures = [];
        private readonly int[] _lights = new int[4];
        private readonly List<(ShadowkeyTerrainNode Node, PrimitiveBuilder Builder)> _order = [];
        private readonly ShadowkeyZoneLightProgram? _program;
        private readonly int[] _stored = new int[4];
        private readonly ShadowkeyZonePoint[] _points = new ShadowkeyZonePoint[4];
        private readonly Dictionary<(ShadowkeyTerrainNode, ShadowkeyTileQuadKind, int, int), PrimitiveBuilder>
            _primitives = [];
        private readonly int[] _us = new int[4];
        private readonly Dictionary<(int Texture, int Row), int> _variants = [];
        private readonly int[] _vs = new int[4];
        private readonly ShadowkeyZoneSet _zone;

        public TerrainBuilder(ShadowkeyZoneSet zone, ShadowkeyZoneLightProgram? program)
        {
            _zone = zone;
            _program = program;
        }

        public ShadowkeyZoneTerrainCensus Census { get; } = new();

        /// <summary>A lit build's drawn textures in first-use order: material i draws texture i of this list.</summary>
        public IReadOnlyList<int> LitTextures => _litTextures;

        /// <summary>One drawn face: its four vertices, then its two game triangles.</summary>
        public void Add(ShadowkeyTileQuad quad)
        {
            var map = _zone.Map;
            var prototypes = _zone.PrototypeTable;
            var node = NodeOf(quad, map, prototypes, _zone.Surfaces);
            Census.CountFace(node, quad.Kind);
            var surface = _zone.Surfaces[quad.Surface];
            for (var c = 0; c < 4; c++)
            {
                var corner = quad.Corner(c);
                _points[c] = ShadowkeyZoneShading.Vertex(map, prototypes, corner);
                _lights[c] = ShadowkeyZoneShading.CornerLight(map, corner.X, corner.Y);
                _stored[c] = ShadowkeyZonePaletteLight.StoredLight(map, corner.X, corner.Y);
                var (u, v) = ShadowkeyZoneShading.TexelCoordinates(surface, quad.UvMode, _points[c]);
                _us[c] = ShadowkeyZoneShading.HalfTexel(u);
                _vs[c] = HalfTexelsPerRepeat - ShadowkeyZoneShading.HalfTexel(v);
            }

            var cell = map.Cell(quad.X, quad.Y);
            var keepsInverted = (quad.IsWall && cell.IsSeeThrough) ||
                                (quad.Kind == ShadowkeyTileQuadKind.Floor && cell.DrawsFloorFromBelow);
            var k = map.Cell(quad.PassedX, quad.PassedY).LightRowOffset;
            Triangle(quad, node, surface.DrawnTextureIndex, k, keepsInverted, 0, 1, 2);
            Triangle(quad, node, surface.DrawnTextureIndex, k, keepsInverted, 0, 2, 3);
        }

        /// <summary>The primitive a lit build's triangle lands in: one per (node, texture), its material per texture.</summary>
        private PrimitiveBuilder LitPrimitive(ShadowkeyTerrainNode node, int texture)
        {
            if (!_litMaterials.TryGetValue(texture, out var material))
            {
                material = _litTextures.Count;
                _litMaterials.Add(texture, material);
                _litTextures.Add(texture);
            }

            // A lit build keys its primitives by (node, texture) alone: the kind and the row slots hold -1.
            var key = (node, (ShadowkeyTileQuadKind)(-1), texture, -1);
            if (!_primitives.TryGetValue(key, out var primitive))
            {
                primitive = new PrimitiveBuilder(ShadowkeyZonePaletteLight.PrimitiveName(texture), material, _program);
                _primitives.Add(key, primitive);
                _order.Add((node, primitive));
            }

            return primitive;
        }

        /// <summary>The node's primitives, in first-use order.</summary>
        public List<ScenePrimitive> Primitives(ShadowkeyTerrainNode node)
        {
            return _order.Where(entry => entry.Node == node).Select(static entry => entry.Builder.Build()).ToList();
        }

        private void Triangle(ShadowkeyTileQuad quad, ShadowkeyTerrainNode node, int texture, int k, bool keepsInverted,
            int i0, int i1, int i2)
        {
            switch (ShadowkeyZoneShading.Orientation(quad.Kind, quad.Edge, _points[i0], _points[i1], _points[i2]))
            {
                case ShadowkeyTriangleOrientation.Degenerate:
                    Census.CountDegenerate();
                    return;
                case ShadowkeyTriangleOrientation.Inverted when !keepsInverted:
                    Census.CountInvertedDropped();
                    return;
                case ShadowkeyTriangleOrientation.Inverted:
                    Census.CountInvertedKept(quad.Kind);
                    break;
                case ShadowkeyTriangleOrientation.EdgeOn:
                    Census.CountEdgeOn();
                    break;
                default:
                    // A front-facing triangle: drawn as stored.
                    break;
            }

            var row = ShadowkeyZoneShading.TriangleRow(_lights[i0], _lights[i1], _lights[i2], k);
            var nu = FloorDivide(Math.Min(_us[i0], Math.Min(_us[i1], _us[i2])), HalfTexelsPerRepeat);
            var nv = FloorDivide(Math.Min(_vs[i0], Math.Min(_vs[i1], _vs[i2])), HalfTexelsPerRepeat);
            if (_program is not null)
            {
                var lit = LitPrimitive(node, texture);
                // The document frame reflects the game's, so the game triangle (i0, i1, i2) is written (i2, i1, i0).
                Emit(lit, i2, nu, nv);
                Emit(lit, i1, nu, nv);
                Emit(lit, i0, nu, nv);
                lit.AddTriangle(quad.PassedX, quad.PassedY, k, row);
                Census.CountTriangle(node, quad.Kind);
                return;
            }

            if (!_variants.TryGetValue((texture, row), out var material))
            {
                material = _variants.Count;
                _variants.Add((texture, row), material);
                Census.AddVariant(texture, row);
            }

            var key = (node, quad.Kind, texture, row);
            if (!_primitives.TryGetValue(key, out var primitive))
            {
                primitive = new PrimitiveBuilder(PrimitiveName(quad.Kind, texture, row), material, null);
                _primitives.Add(key, primitive);
                _order.Add((node, primitive));
            }

            // The document frame reflects the game's, so the game triangle (i0, i1, i2) is written (i2, i1, i0).
            Emit(primitive, i2, nu, nv);
            Emit(primitive, i1, nu, nv);
            Emit(primitive, i0, nu, nv);
            Census.CountTriangle(node, quad.Kind);
        }

        private void Emit(PrimitiveBuilder primitive, int index, int nu, int nv)
        {
            primitive.Add(_points[index], _us[index] - nu * HalfTexelsPerRepeat, _vs[index] - nv * HalfTexelsPerRepeat,
                _stored[index]);
        }
    }

    /// <summary>
    ///     One primitive's unshared triangle vertices and, in a lit build (<paramref name="program" /> set), the program's
    ///     streams: per vertex its stored cell light and its face's passed cell, per triangle k and the stand-in's row.
    /// </summary>
    private sealed class PrimitiveBuilder(string name, int material, ShadowkeyZoneLightProgram? program)
    {
        private readonly List<int> _cells = [];
        private readonly List<int> _offsets = [];
        private readonly List<int> _rows = [];
        private readonly List<int> _stored = [];
        private readonly List<SceneVertex> _vertices = [];

        /// <summary>Appends a vertex at a game point with its normalized half-texel coordinates and its stored light.</summary>
        public void Add(ShadowkeyZonePoint point, int u, int v, int stored)
        {
            _vertices.Add(new SceneVertex(Position(point), Vector3.Zero, Vector4.One,
                new Vector2(u / (float)HalfTexelsPerRepeat, v / (float)HalfTexelsPerRepeat)));
            _stored.Add(stored);
        }

        /// <summary>Closes a lit build's triangle (its three vertices were just added): its passed cell, k and row.</summary>
        public void AddTriangle(int passedX, int passedY, int k, int row)
        {
            for (var corner = 0; corner < 3; corner++)
            {
                _cells.Add(passedX);
                _cells.Add(passedY);
            }

            _offsets.Add(k);
            _rows.Add(row);
        }

        /// <summary>The primitive: the vertices in order, one triangle per three.</summary>
        public ScenePrimitive Build()
        {
            var indices = Enumerable.Range(0, _vertices.Count).ToArray();
            if (program is not { } lit)
            {
                return new ScenePrimitive(name, _vertices, indices, material, normalMode: SceneNormalMode.Flat)
                {
                    NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat)
                };
            }

            var triangles = _vertices.Count / 3;
            List<SceneAttributeStream> streams = lit == ShadowkeyZoneLightProgram.VertexLight
                ?
                [
                    ShadowkeyZonePaletteLight.Stream(ShadowkeyZonePaletteLight.LightStream, SceneAttributeDomain.Vertex,
                        1, _stored),
                    ShadowkeyZonePaletteLight.Stream(ShadowkeyZonePaletteLight.CellStream, SceneAttributeDomain.Vertex,
                        2, _cells),
                    ShadowkeyZonePaletteLight.Stream(ShadowkeyZonePaletteLight.OffsetStream, SceneAttributeDomain.Face,
                        1, _offsets)
                ]
                :
                [
                    ShadowkeyZonePaletteLight.Stream(ShadowkeyZonePaletteLight.TriangleRowStream,
                        SceneAttributeDomain.Face, 1, _rows)
                ];
            return new ScenePrimitive(name, _vertices, indices, material, normalMode: SceneNormalMode.Flat)
            {
                NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat),
                Faces = new SceneFaceList(Enumerable.Repeat(3, triangles), indices),
                Attributes = streams
            };
        }
    }
}
