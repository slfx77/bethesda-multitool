using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>The ground document of a wilderness and what it draws.</summary>
/// <param name="Document">The document (always built; untextured where the ground set resolves nothing).</param>
/// <param name="Quads">The quads drawn (255 x 255).</param>
/// <param name="Records">The ground records the quads use, ascending.</param>
/// <param name="TextureReason">Why the ground set resolves none of its records, or null.</param>
internal sealed record DaggerfallWildernessGroundResult(
    ModelDocument Document,
    int Quads,
    IReadOnlyList<int> Records,
    string? TextureReason);

/// <summary>
///     Builds the ground document of a Daggerfall wilderness from the resident terrain maps (claims heights-11, heights-13,
///     surface-18, read from FALL.EXE 1.07; docs/formats/daggerfall-fall-exe-wilderness-20261027.md section 9): one
///     textured quad per map tile, at the engine's heights, textured from the climate's ground set as FALL.EXE textures a
///     terrain tile.
/// </summary>
/// <remarks>
///     <para>
///         Geometry: the 255 x 255 quads joining map vertices (r, c) and (r + 1, c + 1) for r and c 0 to 254 (approximation
///         A7: row and column 255's quads, whose far corners are the bytes after the block in flat memory, are not drawn), each
///         corner at <see cref="DaggerfallWildernessUnits.Vertex" /> of its height index (the raw byte &amp; 0x7F, the
///         renderer's view term for a raw byte being the same height with bit 7 set). Each quad is two triangles on its
///         north-west / south-east diagonal wound to face up: FALL.EXE splits a quad whose north-west vertex carries bit 7
///         there and draws any other as one polygon, which within rows and columns 0 to 254 is planar (the planarity pass
///         sets bit 7 wherever the two diagonals differ), so the split draws the same surface. Normals flat, as the RMB ground
///         (approximation A5: FALL.EXE's terrain shading was not read).
///     </para>
///     <para>
///         Texture: record t &amp; 0x3F of the ground set for the tile byte t at the quad's north-west vertex; U and V by
///         FALL.EXE's jump tables (<see cref="DaggerfallRmbSceneGround.CornerUv" />) from k = t &gt;&gt; 6 and the raw bits 0
///         and 1 of the scenery byte at the same vertex. Images and materials through the XnGine texture resolution of a
///         Daggerfall mesh, one material per record used, exactly as the RMB ground resolves its records; where the ground set
///         resolves nothing the quads keep placeholder materials and a diagnostic says why (the document is always built: the
///         walk's ground collision covers it).
///     </para>
///     <para>
///         One primitive per record and per run of at most <see cref="MaxQuadsPerPrimitive" /> quads (64,000 vertices, under
///         the viewer's 65,535; the Redguard terrain's bound); one node, in the <c>scene.terrain</c> layer set.
///     </para>
/// </remarks>
internal static class DaggerfallWildernessGround
{
    /// <summary>The ground document's source format.</summary>
    public const string GroundFormat = "bmt.daggerfall.wilderness.ground";

    /// <summary>The native row of the ground.</summary>
    public const string GroundKind = "bmt.daggerfall.wilderness.ground";

    /// <summary>The ground node's name.</summary>
    public const string NodeName = "wilderness:ground";

    /// <summary>The geometry rule.</summary>
    public const string GeometryRuleId = "bmt.daggerfall.wilderness.ground/1";

    /// <summary>The diagnostic of a ground set that resolves none of its records (the quads keep placeholder materials).</summary>
    public const string UntexturedDiagnostic = "bmt.daggerfall.scene.wilderness-ground-untextured";

    /// <summary>The most quads one primitive holds.</summary>
    public const int MaxQuadsPerPrimitive = 16_000;

    /// <summary>The quads drawn on each axis: map rows and columns 0 to 254.</summary>
    public const int QuadsPerSide = DaggerfallTerrainMaps.Side - 1;

    /// <summary>The evidence of <see cref="GeometryRuleId" />.</summary>
    public const string GeometryEvidence =
        "read from FALL.EXE 1.07 (claims heights-11, heights-13, surface-18, verified 2026-10-27): the renderer draws a " +
        "32 x 32 vertex window around the camera, the view terms of -T[i] stored at i and i + 128 so a raw byte with bit 7 " +
        "indexes the same height; a quad whose north-west vertex has bit 7 is two triangles sharing its north-west and " +
        "south-east corners, else one polygon; its texture is the tile byte at its north-west vertex, record & 0x3F of the " +
        "ground archive, U and V through the jump tables 0x138538 / 0x138558 by k = tile >> 6 and scenery bits 0 and 1 " +
        "(RE-31's table); BMT draws every resident quad of rows and columns 0 to 254 (approximation A2), flat normals " +
        "(approximation A5)";

    /// <summary>Builds the ground document (see the type remarks).</summary>
    /// <param name="owner">The occurrence the ground set's TEXTURE file resolves for.</param>
    /// <param name="context">The read context (companion resolver, purpose).</param>
    /// <param name="codec">The pixel codec.</param>
    /// <param name="maps">The resident terrain after the arrival.</param>
    /// <param name="groundArchive">The climate's ground TEXTURE set.</param>
    /// <param name="name">The document's name.</param>
    /// <param name="sceneRow">The wilderness's own facts for the ground row (scenario, pixels, rules), or null.</param>
    /// <param name="cancellationToken">Cancels resolution and building.</param>
    /// <returns>The ground.</returns>
    public static DaggerfallWildernessGroundResult Build(ModelSourceItem owner, ModelReadContext context,
        IXnGineTextureCodec codec, DaggerfallTerrainMaps maps, int groundArchive, string name, JsonObject? sceneRow,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(codec);
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var records = new SortedSet<int>();
        for (var row = 0; row < QuadsPerSide; row++)
        {
            for (var column = 0; column < QuadsPerSide; column++)
            {
                records.Add(maps.Tile(row, column) & 0x3F);
            }
        }

        var keys = records.Select(record => new XnGineTextureKey((uint)(groundArchive * 128 + record), groundArchive,
            record)).ToList();
        var textures = XnGineModelTextures.Resolve(new XnGineTextureRequest(owner, context, BethesdaGame.Daggerfall, null,
            keys, XnGineTextureMode.BindImages, new DaggerfallSceneTextureCodec(codec, cancellationToken),
            DaggerfallSceneMemory.TextureFileBound), cancellationToken);
        var diagnostics = new List<SceneDiagnostic>(textures.Diagnostics);
        string? reason = null;
        if (textures.Resolutions.All(static resolution => resolution.Kind == XnGineTextureResolutionKind.Missing))
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"the ground set TEXTURE.{groundArchive:D3} resolves none of its {keys.Count} record(s): {textures.Resolutions[0].Reason}");
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(UntexturedDiagnostic,
                "the wilderness ground is drawn with placeholder materials: " + reason));
        }

        var materialOf = new Dictionary<int, int>();
        for (var i = 0; i < keys.Count; i++)
        {
            materialOf.Add(keys[i].Record, i);
        }

        var primitives = Primitives(maps, keys, materialOf, cancellationToken);
        var node = new SceneNode(NodeName, Matrix4x4.Identity, meshIndex: 0) { Role = SceneNodeRole.Transform };
        var layerSets = SceneLayerKinds.CreateLayerSets(kind =>
            string.Equals(kind, SceneLayerKinds.Terrain, StringComparison.Ordinal) ? new[] { 0 } : Array.Empty<int>());
        var native = new List<SceneNativeState>(textures.NativeStates)
        {
            Row(groundArchive, keys, sceneRow, reason)
        };
        var document = new ModelDocument(GroundFormat, name, [new SceneDefinition(name, [0])], [node],
            [new SceneMesh(name, primitives)], materials: XnGineModelMaterials.Build(textures.Resolutions),
            images: textures.Images, samplers: textures.Samplers, diagnostics: diagnostics,
            units: DaggerfallWildernessUnits.Units, sourceBasis: DaggerfallSceneUnits.Basis, nativeStates: native,
            layerSets: layerSets, palettes: textures.Palettes);
        return new DaggerfallWildernessGroundResult(document, QuadsPerSide * QuadsPerSide, records.ToArray(), reason);
    }

    /// <summary>The quads of every record, in record order then raster order, split into runs (see the type remarks).</summary>
    private static List<ScenePrimitive> Primitives(DaggerfallTerrainMaps maps, List<XnGineTextureKey> keys,
        Dictionary<int, int> materialOf, CancellationToken cancellationToken)
    {
        var byRecord = new SortedDictionary<int, List<(int Row, int Column)>>();
        for (var row = 0; row < QuadsPerSide; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var column = 0; column < QuadsPerSide; column++)
            {
                var record = maps.Tile(row, column) & 0x3F;
                if (!byRecord.TryGetValue(record, out var quads))
                {
                    quads = [];
                    byRecord.Add(record, quads);
                }

                quads.Add((row, column));
            }
        }

        var primitives = new List<ScenePrimitive>();
        foreach (var (record, quads) in byRecord)
        {
            var material = materialOf[record];
            for (var start = 0; start < quads.Count; start += MaxQuadsPerPrimitive)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var count = Math.Min(MaxQuadsPerPrimitive, quads.Count - start);
                var vertices = new SceneVertex[4 * count];
                var indices = new int[6 * count];
                for (var q = 0; q < count; q++)
                {
                    var (row, column) = quads[start + q];
                    var tile = maps.Tile(row, column);
                    var flips = (byte)(maps.SceneryByte(row, column) & 3);
                    var first = 4 * q;
                    for (var south = 0; south < 2; south++)
                    {
                        for (var east = 0; east < 2; east++)
                        {
                            var position = DaggerfallWildernessUnits.Vertex(row + south, column + east,
                                maps.HeightIndex(row + south, column + east));
                            vertices[first + 2 * south + east] = new SceneVertex(position, Vector3.Zero, Vector4.One,
                                DaggerfallRmbSceneGround.CornerUv(tile, flips, east, south));
                        }
                    }

                    // Corners north-west, north-east, south-west, south-east; the north-west / south-east diagonal, wound to
                    // face document +Y (up), as the RMB ground.
                    indices[6 * q] = first;
                    indices[6 * q + 1] = first + 2;
                    indices[6 * q + 2] = first + 3;
                    indices[6 * q + 3] = first;
                    indices[6 * q + 4] = first + 3;
                    indices[6 * q + 5] = first + 1;
                }

                var primitiveName = string.Create(CultureInfo.InvariantCulture,
                    $"{keys[material].MaterialName} quads {start} to {start + count - 1}");
                primitives.Add(new ScenePrimitive(primitiveName, vertices, indices, materialIndex: material,
                    normalMode: SceneNormalMode.Flat)
                {
                    NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat)
                });
            }
        }

        return primitives;
    }

    private static SceneNativeState Row(int groundArchive, List<XnGineTextureKey> keys, JsonObject? sceneRow,
        string? reason)
    {
        var payload = new JsonObject
        {
            ["groundArchive"] = groundArchive,
            ["records"] = new JsonArray(keys.Select(static key => (JsonNode?)key.Record).ToArray()),
            ["quads"] = QuadsPerSide * QuadsPerSide,
            ["drawnRows"] = "map rows and columns 0 to 254 (approximation A7)",
            ["textureReason"] = reason,
            ["rule"] = GeometryRuleId,
            ["evidence"] = GeometryEvidence,
            ["uvRule"] = DaggerfallRmbSceneGround.UvRule,
            ["frameRule"] = DaggerfallWildernessUnits.FrameRuleId,
            ["frameEvidence"] = DaggerfallWildernessUnits.FrameEvidence
        };
        if (sceneRow is not null)
        {
            payload["wilderness"] = sceneRow.DeepClone();
        }

        return new SceneNativeState(new SceneElementRef(SceneElementKind.Document), GroundKind,
            DaggerfallSceneNativeState.PayloadVersion, payload.ToJsonString());
    }
}
