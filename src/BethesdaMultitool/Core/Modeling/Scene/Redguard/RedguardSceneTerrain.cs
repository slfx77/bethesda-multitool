using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     Builds the terrain document of a Redguard map (cut-2 SCENE-3D plan, slice S2, "the WLD terrain as a mesh document
///     at identity"): the WLD the companion plan names, read whole (<see cref="RedguardSceneTerrainSource" />), triangulated
///     by the legacy builder and re-stated in the cut-1c document frame.
/// </summary>
/// <remarks>
///     <para>
///         Geometry: <see cref="RedguardTerrainMeshBuilder.Build" />, which follows RG.EXE's scape window (FUN_0035F9D6:
///         vertex (cx, cz) at x = 256 cx, z = 65,536 - 256 cz, height minus the height table's entry; also validated
///         against the statics standing on ISLAND and NECRISLE), in world units with Y down; each position is multiplied by
///         256 into native units and mapped by the scene frame Q = diag(1, -1, -1) (<see cref="RedguardSceneUnits.FrameEvidence" />),
///         which is exact in float32 (every coordinate is an integer of magnitude at most 2^24). The builder's corner order
///         gives each triangle a normal along native +Y (down), which Q, a half turn about X, carries to document -Y, so
///         every triangle's corner order is reversed to keep the surface facing up (+Y). Every quad splits on its
///         (cx, cz)-(cx+1, cz+1) diagonal, exactly as RG.EXE draws it (FUN_003600E5: a flagged quad is two triangles on
///         that diagonal, an unflagged one a planar quad; the loader ORs the flag into every nonplanar quad and never
///         clears it, FUN_0034FCD7 at 0x34FD63) and walks it (the ground height FUN_00351128). Normals are Flat: a WLD
///         stores none, and RG.EXE's scape shading was not read, a stated choice the document reports.
///     </para>
///     <para>
///         Texture: every cell's record of the tile's texture set (302 on retail)
///         spans texels 1 to 63 of the record (UV 1/64 to 63/64), as RG.EXE steps a cell (one texel in, 62 texels across:
///         0x360532/0x360564, 0x3604A1/0x3604BC), turned by its quarter turn exactly as the engine's per-cell tables do
///         (0x334E38/0x334E58, the builder's uv[(rotation + k) &amp; 3]) (<see cref="Inset" />), and goes through the
///         resolution a mesh plane's key takes (<see cref="XnGineModelTextures" />) with the map's palette, one material per
///         distinct record. The document is placed at identity and is the one member of the default-off
///         <c>scene.terrain</c> layer set.
///     </para>
///     <para>
///         Scatter: layer 1 names, in bits 2-7, a billboard RG.EXE draws at the cell from the texture set the tile header's
///         u16 at +4 names, and only when that word exceeds 1 (FUN_0035F7AA returns at once otherwise; the word is 0 on all
///         16 retail tile headers, and the surface set 302 is the word at +6) (<see cref="RedguardWldFile.ScatterKindAt" />).
///         The scene places none; all four retail WLDs leave the layer zero, so on retail nothing is missing, and a WLD that
///         names any scatter flat is reported with its cell count (<see cref="RedguardSceneDiagnostics.TerrainScatterUnplaced" />)
///         and the count is kept in the terrain row.
///     </para>
/// </remarks>
internal static class RedguardSceneTerrain
{
    /// <summary>The source format of a terrain document (an intermediate the composition re-states).</summary>
    public const string TerrainFormat = "bmt.redguard.rgm.terrain";

    /// <summary>The native row kind of a terrain.</summary>
    public const string TerrainKind = "bmt.redguard.rgm.terrain";

    /// <summary>The geometry rule the terrain follows.</summary>
    public const string GeometryRule = "bmt.redguard.wld.terrain/2";

    /// <summary>The geometry evidence the terrain row carries.</summary>
    public const string GeometryEvidence =
        "RedguardTerrainMeshBuilder, as RG.EXE's scape window reads the WLD (FUN_0035F9D6): cell column cx at x = 256 cx, " +
        "row cz at z = 65,536 - 256 cz (world units), corner height minus HeightTable[layer 0 & 0x7F]; positions x 256 " +
        "into native units under the scene frame Q = diag(1, -1, -1) (Y and Z negated), each triangle's corner order " +
        "reversed so it still faces up; each cell split on its (cx, cz)-(cx+1, cz+1) diagonal as RG.EXE draws every " +
        "quad (FUN_003600E5 0x36013A..0x3604C7; the flag is ORed into every nonplanar quad at 0x34FD63 and never cleared) " +
        "and as its ground height walks it (FUN_00351128: 28,680/28,680 emulated ISLAND samples); texels 1 to 63 of each " +
        "64 x 64 record per cell (0x360532, 0x3604A1), turned by the per-cell tables (0x334E38/0x334E58); normals Flat " +
        "(a stated choice: RG.EXE's scape shading was not read)";

    /// <summary>
    ///     RG.EXE's per-cell texel span: each cell starts one texel in and steps 62 texels of its 64-texel record
    ///     (0x360532/0x360564 start +0x100 and 0x3604A1/0x3604BC step 0x3E00 in 8.8 fixed point; a reversed axis starts at
    ///     0x4000 minus the origin), so the builder's unit-square corner t (0 or 1, texel size (1, 1)) maps to
    ///     (1 + 62 t) / 64. Exact for the retail TEXTURE.302 records, which are all 64 x 64; 1/64 and 63/64 are exact in
    ///     float32.
    /// </summary>
    /// <param name="corner">The builder's corner coordinate on the unit square.</param>
    /// <returns>The texture coordinate RG.EXE samples there.</returns>
    internal static Vector2 Inset(Vector2 corner) => new((1f + 62f * corner.X) / 64f, (1f + 62f * corner.Y) / 64f);

    /// <summary>Reads the plan's terrain through the scene's companion store and builds its document.</summary>
    /// <param name="map">The map occurrence on whose behalf the TEXTURE files and palette are resolved.</param>
    /// <param name="context">The map's read context (resolver and purpose).</param>
    /// <param name="codec">The scene-wide pixel codec.</param>
    /// <param name="store">The scene's companion store.</param>
    /// <param name="plan">The map's companion plan.</param>
    /// <param name="facts">The facts naming the map's ROB for the palette rule, or null.</param>
    /// <param name="cancellationToken">Cancels resolution, reading and building.</param>
    /// <returns>The terrain outcome.</returns>
    public static RedguardSceneTerrainResult Read(ModelSourceItem map, ModelReadContext context, IXnGineTextureCodec codec,
        XnGineCompanionFiles store, RedguardSceneCompanionPlan plan, ClassicContainerFacts? facts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(codec);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.TerrainCandidate is not { } name)
        {
            return RedguardSceneTerrainResult.None;
        }

        var file = store.TryRead(name, out var reason);
        cancellationToken.ThrowIfCancellationRequested();
        if (file is null)
        {
            return new RedguardSceneTerrainResult(name, plan.TerrainIsOptional, null, null, null, null, 0, reason);
        }

        RedguardSceneTerrainSource source;
        try
        {
            using var stream = new MemoryStream(file.Bytes, false);
            source = RedguardSceneTerrainSource.Read(stream, file.FileName, cancellationToken);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return new RedguardSceneTerrainResult(name, plan.TerrainIsOptional, file, null, null, null, 0,
                file.FileName + " does not read as a stored WLD: " + error.Message);
        }

        var (document, quads) = Build(map, context, codec, facts, file, source, cancellationToken);
        return new RedguardSceneTerrainResult(name, plan.TerrainIsOptional, file, source, document,
            RedguardSceneMeshes.PlacementShape(document), quads, null);
    }

    /// <summary>The terrain document of a parsed WLD (see the type remarks).</summary>
    /// <param name="map">The map occurrence on whose behalf the TEXTURE files and palette are resolved.</param>
    /// <param name="context">The map's read context.</param>
    /// <param name="codec">The scene-wide pixel codec.</param>
    /// <param name="facts">The facts naming the map's ROB for the palette rule, or null.</param>
    /// <param name="file">The WLD companion.</param>
    /// <param name="source">The owned WLD bytes and stored tiles.</param>
    /// <param name="cancellationToken">Cancels building.</param>
    /// <returns>The document and its quad count.</returns>
    public static (ModelDocument Document, int Quads) Build(ModelSourceItem map, ModelReadContext context,
        IXnGineTextureCodec codec, ClassicContainerFacts? facts, XnGineCompanionFile file,
        RedguardSceneTerrainSource source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(codec);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        var mesh = RedguardTerrainMeshBuilder.Build(source.World, static (_, _) => (1, 1));
        var keys = new List<XnGineTextureKey>();
        var keyIndex = new Dictionary<int, int>();
        foreach (var subMesh in mesh.SubMeshes)
        {
            var packed = subMesh.TextureArchive * 128 + subMesh.TextureRecord;
            if (keyIndex.TryAdd(packed, keys.Count))
            {
                keys.Add(new XnGineTextureKey((uint)packed, subMesh.TextureArchive, subMesh.TextureRecord));
            }
        }

        var textures = XnGineModelTextures.Resolve(new XnGineTextureRequest(map, context, BethesdaGame.Redguard, facts,
            keys, XnGineTextureMode.BindImages, codec, RedguardSceneMemory.MeshReadCompanionAllowance), cancellationToken);
        var primitives = new List<ScenePrimitive>(mesh.SubMeshes.Count);
        var quads = 0;
        foreach (var subMesh in mesh.SubMeshes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var vertices = new SceneVertex[subMesh.Vertices.Count];
            for (var k = 0; k < vertices.Length; k++)
            {
                var vertex = subMesh.Vertices[k];
                vertices[k] = new SceneVertex(
                    new Vector3(vertex.Position.X * 256f, vertex.Position.Y * -256f, vertex.Position.Z * -256f),
                    Vector3.Zero, Vector4.One, Inset(vertex.TexelUv));
            }

            // Q is a half turn about X: the builder's corner order faces native +Y (down), which Q carries to document -Y,
            // so each triangle is written (i0, i2, i1) to keep the surface facing up.
            var indices = new int[subMesh.Indices.Count];
            for (var k = 0; k + 2 < indices.Length; k += 3)
            {
                indices[k] = subMesh.Indices[k];
                indices[k + 1] = subMesh.Indices[k + 2];
                indices[k + 2] = subMesh.Indices[k + 1];
            }

            var index = keyIndex[subMesh.TextureArchive * 128 + subMesh.TextureRecord];
            primitives.Add(new ScenePrimitive(keys[index].MaterialName, vertices, indices, materialIndex: index,
                normalMode: SceneNormalMode.Flat)
            {
                NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat)
            });
            quads += subMesh.Indices.Count / 6;
        }

        var name = Path.GetFileName(file.Item.Reference.Path);
        var node = new SceneNode(name, Matrix4x4.Identity, meshIndex: 0) { Role = SceneNodeRole.Transform };
        var diagnostics = new List<SceneDiagnostic>(textures.Diagnostics)
        {
            RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.TerrainAssumed, string.Create(
                CultureInfo.InvariantCulture,
                $"terrain {name}: {quads} quads of {RedguardWldFile.MapSize - 1} x {RedguardWldFile.MapSize - 1} cells, " +
                $"each split on its (cx, cz)-(cx+1, cz+1) diagonal as RG.EXE draws and walks it (FUN_003600E5, " +
                $"FUN_00351128), texels 1 to 63 of each 64 x 64 record per cell as RG.EXE steps them; still approximate: " +
                $"Flat normals (RG.EXE's scape shading was not read), frame 0 of animated surface records, and the whole " +
                $"grid where the engine draws a 31 x 31-quad window around the camera; the terrain is the default-off " +
                $"scene.terrain layer"))
        };
        var scatter = ScatterCells(source.World, cancellationToken);
        if (scatter > 0)
        {
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.TerrainScatterUnplaced,
                string.Create(CultureInfo.InvariantCulture,
                    $"terrain {name}: {scatter} cells name a scatter flat (WLD layer 1, bits 2-7: a billboard RG.EXE draws " +
                    $"at the cell from the texture set the tile header's u16 at +4 names, and only when that word exceeds 1, " +
                    $"FUN_0035F7AA), and the scene places none of them; every retail WLD leaves this layer zero and that " +
                    $"word 0")));
        }

        var native = new List<SceneNativeState>(textures.NativeStates)
        {
            Row(file, source, quads, scatter, keys, context.NativeDetail)
        };
        var document = new ModelDocument(TerrainFormat, name, [new SceneDefinition(name, [0])], [node],
            [new SceneMesh(name, primitives)], materials: XnGineModelMaterials.Build(textures.Resolutions),
            images: textures.Images, samplers: textures.Samplers, diagnostics: diagnostics,
            units: RedguardSceneUnits.Units, sourceBasis: RedguardSceneUnits.Basis, nativeStates: native,
            palettes: textures.Palettes)
        {
            SourceProvenance = new SceneSourceProvenance(file.Item.Reference.Path, source.Sha256)
        };
        return (document, quads);
    }

    /// <summary>
    ///     The cells whose scatter kind (<see cref="RedguardWldFile.ScatterKindAt" />, layer 1 bits 2-7) is not zero: each
    ///     names a billboard the scene does not place (see the type remarks).
    /// </summary>
    /// <param name="world">The parsed WLD.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>The cell count, 0 on every retail WLD.</returns>
    internal static int ScatterCells(RedguardWldFile world, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(world);
        var cells = 0;
        for (var z = 0; z < RedguardWldFile.MapSize; z++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var x = 0; x < RedguardWldFile.MapSize; x++)
            {
                if (world.ScatterKindAt(x, z) != 0)
                {
                    cells++;
                }
            }
        }

        return cells;
    }

    private static SceneNativeState Row(XnGineCompanionFile file, RedguardSceneTerrainSource source, int quads,
        int scatter, IReadOnlyList<XnGineTextureKey> keys, ModelNativeDetail detail)
    {
        var world = source.World;
        var tiles = new JsonArray();
        foreach (var tile in world.Tiles)
        {
            tiles.Add((JsonNode)new JsonObject
            {
                ["index"] = tile.Index,
                ["offset"] = tile.Offset,
                ["textureSet"] = tile.TextureSet,
                ["levelIndex"] = tile.LevelIndex,
                ["flags"] = tile.Flags,
                ["headerHex"] = Convert.ToHexStringLower(tile.RawHeader)
            });
        }

        var payload = new JsonObject
        {
            ["wld"] = Path.GetFileName(file.Item.Reference.Path),
            ["requested"] = file.RequestedName,
            ["companion"] = file.Identity,
            ["length"] = source.Bytes.Length,
            ["sha256"] = source.Sha256,
            ["header"] = new JsonArray(world.Header.Select(static value => (JsonNode?)value).ToArray()),
            ["tiles"] = tiles,
            ["textureSet"] = world.TextureSet,
            ["cells"] = RedguardWldFile.MapSize,
            ["quads"] = quads,
            ["scatterCells"] = scatter,
            ["records"] = new JsonArray(keys.Select(static key => (JsonNode?)key.Record).ToArray()),
            ["rule"] = GeometryRule,
            ["evidence"] = GeometryEvidence,
            ["placement"] = "identity; the positions are already native units under Q = diag(1, -1, -1) (Y and Z negated)"
        };
        var location = new SceneSourceLocation(file.Identity, "wld", 0, source.Bytes.Length, file.Item.Reference);
        return detail == ModelNativeDetail.Full
            ? new SceneNativeState(new SceneElementRef(SceneElementKind.Document), TerrainKind, 1, payload.ToJsonString(),
                location, source.Bytes)
            : new SceneNativeState(new SceneElementRef(SceneElementKind.Document), TerrainKind, 1, payload.ToJsonString(),
                location);
    }
}
