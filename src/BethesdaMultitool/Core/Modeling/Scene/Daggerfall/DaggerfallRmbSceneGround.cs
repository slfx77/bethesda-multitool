using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     Builds the ground an RMB exterior scene draws (RE-31, read from FALL.EXE 1.07 and the 1.0 CD and independently
///     verified, 2026-10-08): one document holding, per placed block, a node of that block's 16 x 16 ground tiles, each a
///     textured quad of the climate's ground set (<see cref="DaggerfallRmbClimate.GroundArchive" />) oriented as the engine
///     orients it; and the rules of the scenery flats the same grid names (<see cref="SceneryEvidence" />), which the scene
///     resolves through its block flat builder.
/// </summary>
/// <remarks>
///     <para>
///         Geometry (<see cref="GeometryEvidence" />): tile (row, column), row 0 north and column 0 west, is the quad whose
///         north-west corner is the engine point (256 column, H, Z0 - 1 - 256 row) and whose sides are 256 block units,
///         flat at the block document's ground plane H = 0 (<see cref="DaggerfallRmbSceneUnits.TileVertexPosition" />), in
///         document units 256 (256 (column + e), 0, 1 + 256 (row + s)) for its corners e, s in {0, 1}; each quad is split on
///         its north-west / south-east diagonal and wound to face up (document +Y), its normals Flat. A placed block's node
///         carries <see cref="DaggerfallRmbSceneUnits.BlockOffset" /> of its grid cell; a block placed at several cells is
///         one mesh placed by several nodes.
///     </para>
///     <para>
///         Texture (<see cref="UvRule" />): record t &amp; 0x3F of the ground set; U and V from FALL.EXE's two jump tables
///         indexed 2k + b0 and 2k + b1 (k = t &gt;&gt; 6, b0 and b1 bits 0 and 1 of the scenery byte at the same vertex):
///         each names an axis, east or west, south or north, along which the texel coordinate grows from 1 at the tile's
///         edge to 63 at the opposite edge; the UV is the coordinate / 64 (every retail ground record is 64 x 64). The images
///         and materials come from the XnGine texture resolution of a Daggerfall mesh (<see cref="XnGineModelTextures" />,
///         ART_PAL.COL, opaque, lit, double-sided), one material per distinct record over the scene.
///     </para>
///     <para>
///         State (<see cref="StateRule" />): the stamp's state at city entry. Not drawn (stated, never guessed): the tiles
///         the stamp leaves to the generated terrain, the autotiler's re-tiling, the terrain around the block and the
///         location's absolute height. A ground set whose TEXTURE file does not resolve draws no ground (the scene says why).
///     </para>
/// </remarks>
internal static class DaggerfallRmbSceneGround
{
    /// <summary>The source format of the ground document (an intermediate the composition re-states).</summary>
    public const string GroundFormat = "bmt.daggerfall.rmb.ground";

    /// <summary>The native row kind of the ground.</summary>
    public const string GroundKind = "bmt.daggerfall.rmb.ground";

    /// <summary>The placement identity of the ground document (one placement per scene).</summary>
    public const string PlacementIdentity = "ground";

    /// <summary>The name of a block's ground node, after the block's identity prefix.</summary>
    public const string NodeSuffix = "ground:tiles";

    /// <summary>The identity prefix of a scenery flat inside its block.</summary>
    public const string SceneryPrefix = "scenery:";

    /// <summary>The ground geometry rule.</summary>
    public const string GeometryRuleId = "bmt.daggerfall.rmb.ground/1";

    /// <summary>The scenery rule.</summary>
    public const string SceneryRuleId = "bmt.daggerfall.rmb.scenery/1";

    /// <summary>Records of a ground set the stamp accepts: t &amp; 0x3F below 0x38.</summary>
    public const int GroundRecordLimit = 0x38;

    /// <summary>Scenery values (byte &gt;&gt; 2) the stamp accepts: below 0x21.</summary>
    public const int SceneryValueLimit = 0x21;

    /// <summary>The texel edge a ground record is drawn at (every retail ground record is 64 x 64).</summary>
    public const int TextureSize = 64;

    /// <summary>The texel coordinate at a tile's edge on a growing axis.</summary>
    public const int FirstTexel = 1;

    /// <summary>The texels a tile spans (texture origins step by 0x3E00 per tile, 62 in 8.8 fixed point).</summary>
    public const int TexelSpan = 62;

    /// <summary>The evidence of the ground's geometry and texture.</summary>
    public const string GeometryEvidence =
        "read from FALL.EXE 1.07 and the 1.0 CD (RE-31, 2026-10-08, independently verified V17-V20): sub_88551 " +
        "(0x886A1..0x88700) stamps a block's ground byte t into the terrain's tile map when t != 0xFF and (t & 0x3F) < " +
        "0x38, ground row 0 at the north edge, onto the 256-unit terrain grid one block unit south of the block's far edge " +
        "Z0; project_ground_vertices (0x13EAA3..0x13EABC) textures the quad (r, c)-(r+1, c+1) with record t & 0x3F of the " +
        "climate's ground set [0x1A94CC], U from the jump table 0x138538 and V from 0x138558 indexed 2k + b0 and 2k + b1 " +
        "(k = t >> 6, b0/b1 bits 0/1 of the scenery byte; 1.0 0x136A38/0x136A58), axis A the view image of world +X " +
        "(east) and axis B of world -Z (south) (sub_137657, sub_13e744), a growing axis running texels 1 to 63 across " +
        "the tile from its north-west corner and a falling one 63 to 1 (neg, +0x4000, 0x13F51C..0x13F550); measured " +
        "(verifier, 149,903 edges between tiles of different records): the rule's mean texel-line difference 20.758 on " +
        "TEXTURE.302 against 27.873 with k ignored, 28.203 and 28.288 with V or U reversed, 28.685 with the rotation " +
        "sense flipped and 35.734 turned 180 deg; the quad's diagonal follows the height function's north-west / " +
        "south-east split (sub_14b45b; the draw's split was not read and the quad is planar)";

    /// <summary>The UV rule of a tile.</summary>
    public const string UvRule =
        "k = t >> 6; U axis = [east, west, north, south, west, west, south, south][2k + b0], V axis = [south, north, east, " +
        "west, north, south, west, east][2k + b1]; a corner's texel coordinate on an axis growing east (or south) is " +
        "1 + 62 e (or 1 + 62 s), on one growing west (or north) 63 - 62 e (or 63 - 62 s), e and s 0 at the west and north " +
        "edges; UV = (U, V) / 64";

    /// <summary>The engine state the ground shows.</summary>
    public const string StateRule =
        "the stamp's state at city entry: b0 and b1 from the RMB scenery byte, 0 for a byte of 0xFF (the terrain's own " +
        "bits, which the autotiler clears); the autotiler sub_c3efe, which re-tiles mixed base-class patches on the next " +
        "terrain stream, is not applied; tiles the stamp leaves to the generated terrain (0xFF, or a record of 56 or " +
        "more; 5,383 of 235,520 retail tiles) are not drawn (that terrain is not reproduced); the 47 locations with 8 " +
        "block rows, whose northmost row's ground the stamp moves one tile south dropping its last row, are not shifted " +
        "(a block document does not know its row); the ground lies at H = 0, in the default-off scene.terrain layer set";

    /// <summary>The evidence of the scenery flats.</summary>
    public const string SceneryEvidence =
        "read from FALL.EXE (RE-31, verified V17/V21): sub_88551 keeps a scenery byte s when s != 0xFF and (s >> 2) < " +
        "0x21; sub_13e69c (0x13E6DB..0x13E72B) draws nature record (s >> 2) - 1 when s >> 2 >= 1, frame 0, mode 4 with the " +
        "scale base 0x100 (sub_154da5), standing on the terrain at the tile's north-west vertex, from the climate's " +
        "nature set [0xC287D] (REGFLAT.BIN, + 1 in winter); measured (verifier): the automap value 251 lies at that " +
        "vertex's pixel for 14,650 of the 15,040 retail scenery tiles (north-east 1,947, south-west 2,006, south-east " +
        "158, centre 206); drawn in the RMB block flat style (not lifted, lit), in the default-off scene.terrain layer set";

    private static readonly GroundAxis[] UAxes =
    [
        GroundAxis.East, GroundAxis.West, GroundAxis.North, GroundAxis.South, GroundAxis.West, GroundAxis.West,
        GroundAxis.South, GroundAxis.South
    ];

    private static readonly GroundAxis[] VAxes =
    [
        GroundAxis.South, GroundAxis.North, GroundAxis.East, GroundAxis.West, GroundAxis.North, GroundAxis.South,
        GroundAxis.West, GroundAxis.East
    ];

    /// <summary>The direction a texel coordinate grows across a tile.</summary>
    private enum GroundAxis
    {
        East,
        West,
        South,
        North
    }

    /// <summary>Whether the stamp writes a ground byte, so FALL.EXE textures the tile from the ground set.</summary>
    /// <param name="tile">The ground byte.</param>
    /// <returns>True for a byte other than 0xFF whose record (low 6 bits) is below 56.</returns>
    public static bool IsDrawn(byte tile)
    {
        return tile != 0xFF && (tile & 0x3F) < GroundRecordLimit;
    }

    /// <summary>Whether a scenery byte draws a nature flat: stamped (not 0xFF, value below 0x21) and a value of 1 or more.</summary>
    /// <param name="scenery">The scenery byte.</param>
    /// <returns>True when FALL.EXE draws a flat at the vertex.</returns>
    public static bool IsScenery(byte scenery)
    {
        return scenery != 0xFF && scenery >> 2 is >= 1 and < SceneryValueLimit;
    }

    /// <summary>The nature record a scenery byte names: (byte &gt;&gt; 2) - 1.</summary>
    /// <param name="scenery">A scenery byte <see cref="IsScenery" /> accepts.</param>
    /// <returns>The record.</returns>
    public static int SceneryRecord(byte scenery)
    {
        return (scenery >> 2) - 1;
    }

    /// <summary>
    ///     The UV of one corner of a tile (see <see cref="UvRule" />): the corner's texel coordinates on the tile's U and V
    ///     axes, divided by 64.
    /// </summary>
    /// <param name="tile">The ground byte.</param>
    /// <param name="scenery">The scenery byte at the same vertex (its bits 0 and 1 are b0 and b1; 0xFF gives 0 and 0).</param>
    /// <param name="east">0 at the tile's west edge, 1 at its east edge.</param>
    /// <param name="south">0 at the tile's north edge, 1 at its south edge.</param>
    /// <returns>The UV.</returns>
    public static Vector2 CornerUv(byte tile, byte scenery, int east, int south)
    {
        var k = tile >> 6;
        var b0 = scenery == 0xFF ? 0 : scenery & 1;
        var b1 = scenery == 0xFF ? 0 : (scenery >> 1) & 1;
        var u = Coordinate(UAxes[2 * k + b0], east, south);
        var v = Coordinate(VAxes[2 * k + b1], east, south);
        return new Vector2((float)u / TextureSize, (float)v / TextureSize);
    }

    /// <summary>Builds the ground of a scene's placed blocks (see the type remarks).</summary>
    /// <param name="owner">The scene occurrence whose companions are resolved.</param>
    /// <param name="context">The scene's read context (resolver and purpose).</param>
    /// <param name="codec">The pixel codec (a conversion read only).</param>
    /// <param name="climate">The scene's climate set (the ground set).</param>
    /// <param name="placed">Every placed block.</param>
    /// <param name="cancellationToken">Cancels resolution and building.</param>
    /// <returns>The ground, or why it is not drawn.</returns>
    public static DaggerfallRmbSceneGroundResult Build(ModelSourceItem owner, ModelReadContext context,
        IXnGineTextureCodec codec, DaggerfallRmbClimate climate, IReadOnlyList<DaggerfallRmbScenePlacedBlock> placed,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(codec);
        ArgumentNullException.ThrowIfNull(climate);
        ArgumentNullException.ThrowIfNull(placed);
        var distinct = new List<DaggerfallRmbSceneBlock>();
        var seen = new HashSet<DaggerfallRmbSceneBlock>(ReferenceEqualityComparer.Instance);
        var records = new SortedSet<int>();
        int drawnTiles = 0, terrainTiles = 0;
        foreach (var cell in placed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var drawn = cell.Block.Block.GroundTiles.Count(static tile => IsDrawn(tile.Raw));
            drawnTiles += drawn;
            terrainTiles += cell.Block.Block.GroundTiles.Count - drawn;
            if (drawn > 0 && seen.Add(cell.Block))
            {
                distinct.Add(cell.Block);
                records.UnionWith(cell.Block.Block.GroundTiles.Where(static tile => IsDrawn(tile.Raw))
                    .Select(static tile => tile.TextureRecord));
            }
        }

        var empty = new HashSet<DaggerfallRmbSceneBlock>(ReferenceEqualityComparer.Instance);
        if (distinct.Count == 0)
        {
            return new DaggerfallRmbSceneGroundResult(null, null, empty, drawnTiles, terrainTiles, null);
        }

        var archive = climate.GroundArchive;
        var keys = records.Select(record => new XnGineTextureKey((uint)(archive * 128 + record), archive, record))
            .ToList();
        var textures = XnGineModelTextures.Resolve(new XnGineTextureRequest(owner, context, BethesdaGame.Daggerfall, null,
            keys, XnGineTextureMode.BindImages, new DaggerfallSceneTextureCodec(codec, cancellationToken),
            DaggerfallSceneMemory.TextureFileBound), cancellationToken);
        if (textures.Resolutions.All(static resolution => resolution.Kind == XnGineTextureResolutionKind.Missing))
        {
            return new DaggerfallRmbSceneGroundResult(null, null, empty, drawnTiles, terrainTiles, string.Create(
                CultureInfo.InvariantCulture,
                $"the ground set TEXTURE.{archive:D3} resolves none of its {keys.Count} record(s): {textures.Resolutions[0].Reason}"));
        }

        var materialOf = new Dictionary<int, int>();
        for (var i = 0; i < keys.Count; i++)
        {
            materialOf.Add(keys[i].Record, i);
        }

        var meshes = new List<SceneMesh>(distinct.Count);
        var meshOf = new Dictionary<DaggerfallRmbSceneBlock, int>(ReferenceEqualityComparer.Instance);
        foreach (var block in distinct)
        {
            cancellationToken.ThrowIfCancellationRequested();
            meshOf.Add(block, meshes.Count);
            meshes.Add(Mesh(block, keys, materialOf));
        }

        var nodes = new List<SceneNode>();
        foreach (var cell in placed.Where(candidate => meshOf.ContainsKey(candidate.Block)))
        {
            nodes.Add(new SceneNode(cell.IdentityPrefix + NodeSuffix,
                DaggerfallRmbSceneUnits.BlockOffset(cell.Column, cell.Row), meshIndex: meshOf[cell.Block])
            {
                Role = SceneNodeRole.Transform
            });
        }

        var native = new List<SceneNativeState>(textures.NativeStates)
        {
            Row(climate, placed, meshOf, drawnTiles, terrainTiles, keys)
        };
        var document = new ModelDocument(GroundFormat, PlacementIdentity,
            [new SceneDefinition(PlacementIdentity, Enumerable.Range(0, nodes.Count).ToArray())], nodes, meshes,
            materials: XnGineModelMaterials.Build(textures.Resolutions), images: textures.Images,
            samplers: textures.Samplers, diagnostics: textures.Diagnostics, units: DaggerfallSceneUnits.Units,
            sourceBasis: DaggerfallSceneUnits.Basis, nativeStates: native, palettes: textures.Palettes);
        return new DaggerfallRmbSceneGroundResult(document, Bs6SceneMeshes.PlacementShape(document),
            new HashSet<DaggerfallRmbSceneBlock>(distinct, ReferenceEqualityComparer.Instance), drawnTiles, terrainTiles,
            null);
    }

    /// <summary>One block's ground mesh: per record, the quads of its tiles (see the type remarks).</summary>
    private static SceneMesh Mesh(DaggerfallRmbSceneBlock block, List<XnGineTextureKey> keys,
        Dictionary<int, int> materialOf)
    {
        var parsed = block.Block;
        var byRecord = new SortedDictionary<int, (List<SceneVertex> Vertices, List<int> Indices)>();
        for (var index = 0; index < parsed.GroundTiles.Count; index++)
        {
            var tile = parsed.GroundTiles[index].Raw;
            if (!IsDrawn(tile))
            {
                continue;
            }

            var record = tile & 0x3F;
            if (!byRecord.TryGetValue(record, out var lists))
            {
                lists = ([], []);
                byRecord.Add(record, lists);
            }

            var scenery = parsed.GroundScenery[index].Raw;
            var row = index / DaggerfallRmbBlock.TilesPerSide;
            var column = index % DaggerfallRmbBlock.TilesPerSide;
            var first = lists.Vertices.Count;
            for (var south = 0; south < 2; south++)
            {
                for (var east = 0; east < 2; east++)
                {
                    lists.Vertices.Add(new SceneVertex(Corner(row, column, east, south), Vector3.Zero, Vector4.One,
                        CornerUv(tile, scenery, east, south)));
                }
            }

            // Corners north-west, north-east, south-west, south-east; the north-west / south-east diagonal, wound to face
            // document +Y (up).
            lists.Indices.AddRange([first, first + 2, first + 3, first, first + 3, first + 1]);
        }

        var primitives = new List<ScenePrimitive>(byRecord.Count);
        foreach (var (record, lists) in byRecord)
        {
            var material = materialOf[record];
            primitives.Add(new ScenePrimitive(keys[material].MaterialName, lists.Vertices, lists.Indices.ToArray(),
                materialIndex: material, normalMode: SceneNormalMode.Flat)
            {
                NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat)
            });
        }

        return new SceneMesh(block.Name + " ground", primitives);
    }

    /// <summary>
    ///     A tile corner in the block document's native units: 256 (256 (column + east), 0, 1 + 256 (row + south)), the
    ///     engine point (256 (column + east), H, Z0 - 1 - 256 (row + south)) under the scene frame.
    /// </summary>
    private static Vector3 Corner(int row, int column, int east, int south)
    {
        var (x, y, z) = DaggerfallRmbSceneUnits.TileVertexPosition(row + south, column + east);
        return DaggerfallRmbSceneUnits.Translation(x, y, z, 0, 0);
    }

    private static int Coordinate(GroundAxis axis, int east, int south)
    {
        return axis switch
        {
            GroundAxis.East => FirstTexel + TexelSpan * east,
            GroundAxis.West => FirstTexel + TexelSpan - TexelSpan * east,
            GroundAxis.South => FirstTexel + TexelSpan * south,
            _ => FirstTexel + TexelSpan - TexelSpan * south
        };
    }

    private static SceneNativeState Row(DaggerfallRmbClimate climate, IReadOnlyList<DaggerfallRmbScenePlacedBlock> placed,
        Dictionary<DaggerfallRmbSceneBlock, int> meshOf, int drawnTiles, int terrainTiles, List<XnGineTextureKey> keys)
    {
        var blocks = new JsonArray();
        foreach (var cell in placed)
        {
            var parsed = cell.Block.Block;
            var drawn = parsed.GroundTiles.Where(static tile => IsDrawn(tile.Raw)).ToList();
            blocks.Add((JsonNode)new JsonObject
            {
                ["cell"] = cell.Cell is { } index ? JsonValue.Create(index) : null,
                ["block"] = cell.Block.Name,
                ["grid"] = new JsonArray(cell.Column, cell.Row),
                ["node"] = meshOf.ContainsKey(cell.Block) ? cell.IdentityPrefix + NodeSuffix : null,
                ["drawnTiles"] = drawn.Count,
                ["terrainTiles"] = parsed.GroundTiles.Count - drawn.Count,
                ["records"] = new JsonArray(drawn.Select(static tile => tile.TextureRecord).Distinct().Order()
                    .Select(static record => (JsonNode?)record).ToArray())
            });
        }

        var payload = new JsonObject
        {
            ["climate"] = climate.Token,
            ["groundArchive"] = climate.GroundArchive,
            ["records"] = new JsonArray(keys.Select(static key => (JsonNode?)key.Record).ToArray()),
            ["drawnTiles"] = drawnTiles,
            ["terrainTiles"] = terrainTiles,
            ["blocks"] = blocks,
            ["rule"] = GeometryRuleId,
            ["evidence"] = GeometryEvidence,
            ["uvRule"] = UvRule,
            ["state"] = StateRule,
            ["climateRule"] = DaggerfallRmbClimate.RuleId
        };
        return new SceneNativeState(new SceneElementRef(SceneElementKind.Document), GroundKind, 1,
            payload.ToJsonString());
    }
}
