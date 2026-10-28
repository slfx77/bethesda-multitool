using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>The scenery chunk documents of a wilderness and what they place.</summary>
/// <param name="Chunks">The 16 chunk documents, chunk (i, j) at index 4 i + j.</param>
/// <param name="SpritesPerChunk">The flats each chunk places.</param>
/// <param name="Unresolved">The nature records named by the terrain whose sprite resolves to nothing, with the reason.</param>
internal sealed record DaggerfallWildernessSceneryResult(
    IReadOnlyList<ModelDocument> Chunks,
    IReadOnlyList<int> SpritesPerChunk,
    IReadOnlyList<string> Unresolved)
{
    /// <summary>The flats placed over every chunk.</summary>
    public int Sprites => SpritesPerChunk.Sum();
}

/// <summary>
///     Builds the nature flats of a Daggerfall wilderness from the resident scenery map (claims surface-13 and surface-18,
///     read from FALL.EXE 1.07; docs/formats/daggerfall-fall-exe-wilderness-20261027.md section 9): sixteen chunk documents,
///     each placing the flats of 64 x 64 map vertices as billboards standing on the terrain at their vertices.
/// </summary>
/// <remarks>
///     <para>
///         The rule (sub_13E69C, 0x13E6F0..0x13E6F8): a vertex whose scenery byte s has 1 &lt;= s &gt;&gt; 2 &lt;= 33 draws
///         nature record (s &gt;&gt; 2) - 1 of the climate's nature set, frame 0, mode 4 (bottom-anchored) at the vertex, at
///         the vertex's terrain height; nothing when the nature set is 1 or less. Every resident vertex is drawn, rows and
///         columns 0 to 255 (approximation A2: FALL.EXE draws a 32 x 32 vertex window and at most 512 sprites a frame). The
///         sprites are the RMB scenery's (<see cref="DaggerfallSceneFlats" /> in <see cref="DaggerfallSceneFlatStyle.RmbBlock" />,
///         one builder for all sixteen chunks, so each (archive, record) resolves and decodes once).
///     </para>
///     <para>
///         A chunk document is built directly, not composed per flat: one root node (role Transform, identity) whose children
///         are one node per flat, each its sprite's single node (its mesh and its billboard declaration) at the vertex
///         translation. The billboard is rigid and anchored at the node's origin, so this places every quad corner where a
///         composed placement of the sprite document would (a test evaluates both through Shared's billboard evaluator). The
///         sprites a chunk uses are merged into it once by Shared's composer (one placement per distinct sprite, whose
///         meshes, materials, images, samplers and palettes the chunk takes), their native rows re-targeted. Why: a composed
///         placement costs two nodes, one scene and its native row, so a block's 25,000 flats composed one by one would
///         exceed the world composition's 65,536 rows; a direct chunk costs its flat count plus its sprites' resources. The
///         chunk's root is in the <c>scene.terrain</c> layer set.
///     </para>
/// </remarks>
internal static class DaggerfallWildernessScenery
{
    /// <summary>A chunk document's source format.</summary>
    public const string ChunkFormat = "bmt.daggerfall.wilderness.scenery";

    /// <summary>A chunk's native row.</summary>
    public const string ChunkKind = "bmt.daggerfall.wilderness.scenery";

    /// <summary>The diagnostic of nature records whose sprite does not resolve.</summary>
    public const string UnresolvedDiagnostic = "bmt.daggerfall.scene.wilderness-scenery-unresolved";

    /// <summary>The scenery rule.</summary>
    public const string SceneryRuleId = "bmt.daggerfall.wilderness.scenery/1";

    /// <summary>The evidence of <see cref="SceneryRuleId" />.</summary>
    public const string SceneryEvidence =
        "read from FALL.EXE 1.07 (claims surface-13, surface-18, verified 2026-10-27): sub_13E69C draws nature record " +
        "(s >> 2) - 1 for a vertex's scenery byte s with 1 <= s >> 2 <= 33 (0x13E6F0..0x13E6F8: cmp ecx, 1; jl; cmp ecx, " +
        "0x21; jg), frame 0, mode 4 with the scale base 0x100 (sub_154DA5), at the vertex on the terrain, from the nature " +
        "set [0xC287D], nothing when that word is 1 or less; at most 512 sprites a frame (BMT draws every resident sprite, " +
        "approximation A2)";

    /// <summary>Chunks along each axis.</summary>
    public const int ChunksPerSide = 4;

    /// <summary>Map vertices a chunk spans on each axis.</summary>
    public const int ChunkSide = DaggerfallTerrainMaps.Side / ChunksPerSide;

    /// <summary>The chunks of a wilderness.</summary>
    public const int ChunkCount = ChunksPerSide * ChunksPerSide;

    /// <summary>The largest scenery value FALL.EXE draws (s &gt;&gt; 2).</summary>
    public const int LastDrawnValue = 33;

    /// <summary>Whether FALL.EXE draws a flat for a scenery byte: 1 &lt;= s &gt;&gt; 2 &lt;= 33.</summary>
    /// <param name="scenery">The scenery byte.</param>
    /// <returns>True when a flat is drawn.</returns>
    public static bool IsDrawn(byte scenery)
    {
        return scenery >> 2 is >= 1 and <= LastDrawnValue;
    }

    /// <summary>The nature record a drawn scenery byte names: (s &gt;&gt; 2) - 1.</summary>
    /// <param name="scenery">A scenery byte <see cref="IsDrawn" /> accepts.</param>
    /// <returns>The record.</returns>
    public static int Record(byte scenery)
    {
        return (scenery >> 2) - 1;
    }

    /// <summary>The name of a chunk's flat node: <c>scenery:&lt;row&gt;,&lt;column&gt;</c> of its map vertex.</summary>
    /// <param name="mapRow">The map row.</param>
    /// <param name="mapColumn">The map column.</param>
    /// <returns>The name.</returns>
    public static string NodeName(int mapRow, int mapColumn)
    {
        return string.Create(CultureInfo.InvariantCulture, $"scenery:{mapRow},{mapColumn}");
    }

    /// <summary>Builds the sixteen chunks (see the type remarks).</summary>
    /// <param name="owner">The occurrence the nature set's TEXTURE file resolves for.</param>
    /// <param name="context">The read context (companion resolver, purpose).</param>
    /// <param name="codec">The pixel codec.</param>
    /// <param name="maps">The resident terrain after the arrival.</param>
    /// <param name="natureArchive">The climate's nature TEXTURE set.</param>
    /// <param name="name">The wilderness's name, the prefix of each chunk's name.</param>
    /// <param name="sceneRow">
    ///     The wilderness's own facts for each chunk's row (the scenario it shows and its approximations), or null.
    /// </param>
    /// <param name="cancellationToken">Cancels resolution and building.</param>
    /// <returns>The chunks.</returns>
    public static DaggerfallWildernessSceneryResult Build(ModelSourceItem owner, ModelReadContext context,
        IXnGineTextureCodec codec, DaggerfallTerrainMaps maps, int natureArchive, string name, JsonObject? sceneRow,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(codec);
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var flats = natureArchive > 1
            ? new DaggerfallSceneFlats(owner, context, codec,
                DaggerfallSceneMemory.TextureFileBound + DaggerfallSceneMemory.PaletteAllowance,
                DaggerfallSceneFlatStyle.RmbBlock, cancellationToken)
            : null;
        var chunks = new List<ModelDocument>(ChunkCount);
        var counts = new List<int>(ChunkCount);
        var unresolved = new SortedDictionary<string, string>(StringComparer.Ordinal);
        for (var chunk = 0; chunk < ChunkCount; chunk++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (document, placed) = Chunk(chunk, maps, flats, natureArchive, name, sceneRow, unresolved,
                cancellationToken);
            chunks.Add(document);
            counts.Add(placed);
        }

        return new DaggerfallWildernessSceneryResult(chunks, counts,
            unresolved.Select(static pair => pair.Key + " (" + pair.Value + ")").ToArray());
    }

    /// <summary>The map rows and columns a chunk spans: rows 64 i to 64 i + 63, columns 64 j to 64 j + 63.</summary>
    /// <param name="chunk">The chunk, 4 i + j.</param>
    /// <returns>The first row and column.</returns>
    public static (int Row, int Column) ChunkOrigin(int chunk)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(chunk);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(chunk, ChunkCount);
        return (chunk / ChunksPerSide * ChunkSide, chunk % ChunksPerSide * ChunkSide);
    }

    private static (ModelDocument Document, int Placed) Chunk(int chunk, DaggerfallTerrainMaps maps,
        DaggerfallSceneFlats? flats, int natureArchive, string name, JsonObject? sceneRow,
        SortedDictionary<string, string> unresolved, CancellationToken cancellationToken)
    {
        var (firstRow, firstColumn) = ChunkOrigin(chunk);
        var chunkName = string.Create(CultureInfo.InvariantCulture, $"{name} scenery {chunk}");
        var placements = new List<(int Row, int Column, DaggerfallSceneFlat Sprite)>();
        var sprites = new List<DaggerfallSceneFlat>();
        var spriteIndex = new Dictionary<DaggerfallSceneFlat, int>(ReferenceEqualityComparer.Instance);
        var records = new SortedDictionary<int, int>();
        var missing = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (flats is not null)
        {
            for (var row = firstRow; row < firstRow + ChunkSide; row++)
            {
                for (var column = firstColumn; column < firstColumn + ChunkSide; column++)
                {
                    var value = maps.SceneryByte(row, column);
                    if (!IsDrawn(value))
                    {
                        continue;
                    }

                    var record = Record(value);
                    records[record] = records.GetValueOrDefault(record) + 1;
                    var sprite = flats.Resolve(natureArchive, record);
                    if (!sprite.IsResolved)
                    {
                        missing.TryAdd(sprite.Name, sprite.Reason ?? "unresolved");
                        unresolved.TryAdd(sprite.Name, sprite.Reason ?? "unresolved");
                        continue;
                    }

                    if (spriteIndex.TryAdd(sprite, sprites.Count))
                    {
                        sprites.Add(sprite);
                    }

                    placements.Add((row, column, sprite));
                }
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        ModelCompositionResult? library = sprites.Count == 0
            ? null
            : ModelSceneComposer.Compose(chunkName + " sprites",
                sprites.Select((sprite, index) => new ModelScenePlacement(
                    string.Create(CultureInfo.InvariantCulture, $"sprite:{index}"), sprite.Placement!,
                    Matrix4x4.Identity)), DaggerfallWildernessUnits.Units, DaggerfallSceneUnits.Basis, null,
                cancellationToken);
        var nodes = new List<SceneNode>(placements.Count + 1)
        {
            new(chunkName, Matrix4x4.Identity, Enumerable.Range(1, placements.Count)) { Role = SceneNodeRole.Transform }
        };
        foreach (var (row, column, sprite) in placements)
        {
            var source = sprite.Placement!.Nodes[0];
            var mesh = library!.Placements[spriteIndex[sprite]].MeshOffset + (source.MeshIndex ?? 0);
            var position = DaggerfallWildernessUnits.Vertex(row, column, maps.HeightIndex(row, column));
            nodes.Add(new SceneNode(NodeName(row, column), Matrix4x4.CreateTranslation(position), meshIndex: mesh)
            {
                Role = SceneNodeRole.Transform,
                Billboard = source.Billboard
            });
        }

        var native = new List<SceneNativeState>
        {
            Row(chunk, firstRow, firstColumn, natureArchive, placements.Count, records, sprites, sceneRow)
        };
        var diagnostics = new List<SceneDiagnostic>();
        for (var index = 0; index < sprites.Count; index++)
        {
            var document = sprites[index].Document;
            if (document is null)
            {
                continue;
            }

            var map = library!.Placements[index];
            native.AddRange(document.NativeStates.Select(state =>
                DaggerfallSceneNativeState.Retarget(state, map.Map(state.Target))));
            diagnostics.AddRange(document.Diagnostics);
        }

        if (missing.Count > 0)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(UnresolvedDiagnostic, string.Create(
                CultureInfo.InvariantCulture,
                $"nature record(s) named by the chunk's terrain whose sprite resolves to nothing, not drawn: {string.Join("; ", missing.Take(16).Select(static pair => pair.Key + " (" + pair.Value + ")"))}")));
        }

        var layerSets = SceneLayerKinds.CreateLayerSets(kind =>
            string.Equals(kind, SceneLayerKinds.Terrain, StringComparison.Ordinal) ? new[] { 0 } : Array.Empty<int>());
        var composed = library?.Document;
        var documentOut = new ModelDocument(ChunkFormat, chunkName, [new SceneDefinition(chunkName, [0])], nodes,
            composed?.Meshes ?? [], materials: composed?.Materials, images: composed?.Images,
            samplers: composed?.Samplers, diagnostics: Bound(diagnostics), units: DaggerfallWildernessUnits.Units,
            sourceBasis: DaggerfallSceneUnits.Basis, nativeStates: native, layerSets: layerSets,
            palettes: composed?.Palettes);
        return (documentOut, placements.Count);
    }

    /// <summary>Keeps a chunk's diagnostics inside the document's bound, aggregating by code when they would exceed it.</summary>
    private static List<SceneDiagnostic> Bound(List<SceneDiagnostic> diagnostics)
    {
        if (diagnostics.Count <= ModelDocument.MaximumDiagnostics)
        {
            return diagnostics;
        }

        return diagnostics.GroupBy(static diagnostic => diagnostic.Code, StringComparer.Ordinal)
            .Select(static group => new SceneDiagnostic(group.Key, DocumentText.Raw(string.Create(
                CultureInfo.InvariantCulture, $"{group.Count()} diagnostic(s) of the chunk's sprites (aggregated)")),
                group.Max(static diagnostic => diagnostic.Severity)))
            .ToList();
    }

    private static SceneNativeState Row(int chunk, int firstRow, int firstColumn, int natureArchive, int placed,
        SortedDictionary<int, int> records, List<DaggerfallSceneFlat> sprites, JsonObject? sceneRow)
    {
        var histogram = new JsonObject();
        foreach (var (record, count) in records)
        {
            histogram[record.ToString(CultureInfo.InvariantCulture)] = count;
        }

        var payload = new JsonObject
        {
            ["chunk"] = chunk,
            ["rows"] = new JsonArray(firstRow, firstRow + ChunkSide - 1),
            ["columns"] = new JsonArray(firstColumn, firstColumn + ChunkSide - 1),
            ["natureArchive"] = natureArchive,
            ["flats"] = placed,
            ["records"] = histogram,
            ["sprites"] = new JsonArray(sprites.Select(static sprite => (JsonNode?)sprite.Name).ToArray()),
            ["rule"] = SceneryRuleId,
            ["evidence"] = SceneryEvidence,
            ["placement"] =
                "one node per flat, the sprite's own node (mesh and billboard) at the vertex's translation, under the " +
                "chunk's root; the sprites merged once by Shared's composer"
        };
        if (sceneRow is not null)
        {
            payload["wilderness"] = sceneRow.DeepClone();
        }

        return new SceneNativeState(new SceneElementRef(SceneElementKind.Document), ChunkKind,
            DaggerfallSceneNativeState.PayloadVersion, payload.ToJsonString());
    }
}
