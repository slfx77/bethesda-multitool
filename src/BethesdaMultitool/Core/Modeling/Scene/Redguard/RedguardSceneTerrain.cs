using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     Builds the terrain document of a Redguard map (cut-2 SCENE-3D plan, slice S2, "the WLD terrain as a mesh document
///     at identity"): the WLD the companion plan names, read whole (<see cref="RedguardSceneTerrainSource" />), triangulated
///     by the legacy builder and re-stated in the cut-1c document frame, drawn with its raw texels or, for a world view,
///     shaded as RG.EXE shades it (<see cref="RedguardSceneTerrainShading" />).
/// </summary>
/// <remarks>
///     <para>
///         Geometry: <see cref="RedguardTerrainMeshBuilder.Build" />, which follows RG.EXE's scape window (FUN_0035F9D6:
///         vertex (cx, cz) at x = 256 cx, z = 65,536 - 256 cz, height minus the height table's entry; also validated
///         against the statics standing on ISLAND and NECRISLE), in world units with Y down; each position is multiplied by
///         256 into native units and mapped by the scene frame Q = diag(1, -1, -1) (<see cref="RedguardSceneUnits.FrameEvidence" />),
///         which is exact in float32 (every coordinate is an integer of magnitude at most 2^24). The builder splits every
///         quad on its (cx, cz)-(cx+1, cz+1) diagonal and winds both triangles exactly as RG.EXE draws them (FUN_003600E5:
///         a flagged quad is the window triangles (i, i+0x180, i+0x18C) and (i, i+0x18C, i+0xC), an unflagged one a planar
///         quad; the loader ORs the flag into every nonplanar quad and never clears it, FUN_0034FCD7 at 0x34FD63), the
///         diagonal the ground height walks (FUN_00351128), so each triangle's normal points along native -Y (up). Q, a half
///         turn about X, is a rotation: the builder's corner order is kept and every triangle faces document +Y (up).
///         Normals are Flat: a WLD stores none, and RG.EXE lights the scape by one SHADE row per polygon rather than by a
///         normal-lit material (B6, <see cref="RedguardScapeShading" />).
///     </para>
///     <para>
///         Texture: every cell's record of the tile's texture set (302 on retail)
///         spans texels 1 to 63 of the record (UV 1/64 to 63/64), as RG.EXE steps a cell (one texel in, 62 texels across:
///         0x360532/0x360564, 0x3604A1/0x3604BC), turned by its quarter turn exactly as the engine's per-cell tables do
///         (0x334E38/0x334E58, the builder's uv[(rotation + k) &amp; 3]). The builder applies the span at the texture size
///         this reader passes, (1, 1), so its texel UVs are the document's UVs, exact in float32. Without a light, each
///         record goes through the resolution a mesh plane's key takes (<see cref="XnGineModelTextures" />) with the map's
///         palette, one material per distinct record: the raw texels, which a conversion keeps unless it is an export
///         with <c>bmt.light=game</c> (its world from <see cref="RedguardSceneModelReader.ForExport" /> or
///         <see cref="RedguardSceneModelReader.PlanWorldLight" />). With a light (<see cref="RedguardSceneTerrainLight" />,
///         which the world view passes on a Preview read and an export read passes for its world), the same
///         triangles are grouped by texture variant, one unlit material and one image per distinct (record, SHADE row)
///         (<see cref="RedguardSceneTerrainShading" />); a light that cannot be resolved leaves the raw texels and says why
///         (<see cref="RedguardSceneDiagnostics.TerrainShadeUnavailable" />). A light that carries a palette light publisher
///         (<see cref="RedguardSceneTerrainLight.PublishPaletteLight" />, the world view attached to a registry) draws the
///         terrain by Shared palette light programs instead (<see cref="RedguardSceneTerrainShading.BuildProgrammed" />:
///         the SHADE row and the HAZE post at display resolution), checked with
///         <see cref="ScenePaletteLightValidation.CheckDocument" /> before its environment is published; a program that
///         cannot be built or checked leaves the variants and the scene note says why. The document is placed at identity
///         and is the one member of the default-off <c>scene.terrain</c> layer set.
///     </para>
///     <para>
///         Until the owner's 2026-10-07 ruling this reader reversed each triangle and inset each UV on top of the builder,
///         which then wound native +Y (down) and spanned the whole texture for the legacy exports. The builder now applies
///         both rules for every consumer, and this reader's output is unchanged to the bit.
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
        "row cz at z = 65,536 - 256 cz (world units), corner height minus HeightTable[layer 0 & 0x7F]; each cell split on " +
        "its (cx, cz)-(cx+1, cz+1) diagonal and wound as RG.EXE draws every quad, the window triangles (i, i+0x180, " +
        "i+0x18C) and (i, i+0x18C, i+0xC) facing up (FUN_003600E5 0x36013A..0x3604C7; the flag is ORed into every " +
        "nonplanar quad at 0x34FD63 and never cleared), and as its ground height walks it (FUN_00351128: 28,680/28,680 " +
        "emulated ISLAND samples); texels 1 to 63 of each 64 x 64 record per cell (0x360532, 0x3604A1), turned by the " +
        "per-cell tables (0x334E38/0x334E58), both applied by the builder; positions x 256 into native units under the " +
        "scene frame Q = diag(1, -1, -1) (Y and Z negated), a rotation that keeps each triangle's corner order facing " +
        "up; normals Flat (a WLD stores none; RG.EXE lights the scape by one SHADE row per polygon, B6, which a world " +
        "view bakes into unlit texture variants and a conversion leaves out)";

    /// <summary>Reads the plan's terrain through the scene's companion store and builds its document.</summary>
    /// <param name="map">The map occurrence on whose behalf the TEXTURE files and palette are resolved.</param>
    /// <param name="context">The map's read context (resolver and purpose).</param>
    /// <param name="codec">The scene-wide pixel codec.</param>
    /// <param name="store">The scene's companion store.</param>
    /// <param name="plan">The map's companion plan.</param>
    /// <param name="facts">The facts naming the map's ROB for the palette rule, or null.</param>
    /// <param name="light">The world whose light shades the terrain (a world view's Preview read), or null for the raw texels.</param>
    /// <param name="cancellationToken">Cancels resolution, reading and building.</param>
    /// <param name="fxArt">The active hardware art bank for a 3dfx world.</param>
    /// <returns>The terrain outcome.</returns>
    public static RedguardSceneTerrainResult Read(ModelSourceItem map, ModelReadContext context, IXnGineTextureCodec codec,
        XnGineCompanionFiles store, RedguardSceneCompanionPlan plan, ClassicContainerFacts? facts,
        RedguardSceneTerrainLight? light, CancellationToken cancellationToken, RedguardFxSceneArt? fxArt = null)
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

        var (document, quads) = Build(map, context, codec, facts, file, source, plan, light, cancellationToken, fxArt);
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
    /// <param name="plan">The map's companion plan, whose WORLD.INI bytes name the light's world.</param>
    /// <param name="light">The world whose light shades the terrain, or null for the raw texels.</param>
    /// <param name="cancellationToken">Cancels building.</param>
    /// <param name="fxArt">The active hardware art bank for a 3dfx world.</param>
    /// <returns>The document and its quad count.</returns>
    public static (ModelDocument Document, int Quads) Build(ModelSourceItem map, ModelReadContext context,
        IXnGineTextureCodec codec, ClassicContainerFacts? facts, XnGineCompanionFile file,
        RedguardSceneTerrainSource source, RedguardSceneCompanionPlan plan, RedguardSceneTerrainLight? light,
        CancellationToken cancellationToken, RedguardFxSceneArt? fxArt = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(codec);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(plan);
        cancellationToken.ThrowIfCancellationRequested();

        // A texture size of (1, 1) makes the builder's texel UVs RG.EXE's span as UVs: 1/64 and 63/64.
        var mesh = RedguardTerrainMeshBuilder.Build(source.World, static (_, _) => (1, 1));
        var name = Path.GetFileName(file.Item.Reference.Path);
        var quads = mesh.SubMeshes.Sum(static subMesh => subMesh.Indices.Count / 6);
        var records = mesh.SubMeshes.Select(static subMesh => subMesh.TextureRecord).Distinct().ToArray();
        var scatter = ScatterCells(source.World, cancellationToken);
        string? unshadedReason = null;
        if (fxArt is null && light is not null)
        {
            var shading = RedguardSceneTerrainShading.Prepare(light, plan, map, context, source.World.TextureSet,
                out unshadedReason, cancellationToken);
            if (shading is not null)
            {
                var paletteLightReason = shading.PaletteLightReason;
                if (shading.CanProgram && light.PublishPaletteLight is { } publish)
                {
                    if (shading.BuildProgrammed(mesh, source.World, codec, out paletteLightReason, cancellationToken) is
                        { PaletteLight: { } environment } programmed)
                    {
                        var document = Shaded(file, source, name, quads, scatter, records, shading, programmed,
                            context.NativeDetail, null);
                        var problems = ScenePaletteLightValidation.CheckDocument(document,
                            id => string.Equals(id, environment.Id, StringComparison.Ordinal) ? environment : null);
                        if (problems.Count == 0)
                        {
                            publish(environment);
                            return (document, quads);
                        }

                        paletteLightReason = string.Join(" ", problems);
                    }
                }

                if (shading.Build(mesh, source.World, codec, out unshadedReason, cancellationToken) is { } shaded)
                {
                    return (Shaded(file, source, name, quads, scatter, records, shading, shaded, context.NativeDetail,
                        paletteLightReason), quads);
                }
            }
        }

        // RGFX opens TEXBSI.302 and builds its D02nnn table regardless of the WLD header's set.
        var textureSet = fxArt is null ? source.World.TextureSet : 302;
        var keys = records.Select(record =>
                new XnGineTextureKey((uint)(textureSet * 128 + record), textureSet, record))
            .ToList();
        var primitives = new List<ScenePrimitive>(mesh.SubMeshes.Count);
        foreach (var subMesh in mesh.SubMeshes)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Q is a half turn about X, a rotation: the builder's corner order, which faces native -Y (up) as RG.EXE draws
            // it, still faces up (document +Y), so the indices are copied as they are.
            var index = Array.IndexOf(records, subMesh.TextureRecord);
            primitives.Add(new ScenePrimitive(keys[index].MaterialName,
                subMesh.Vertices.Select(DocumentVertex).ToArray(), subMesh.Indices.ToArray(), materialIndex: index,
                normalMode: SceneNormalMode.Flat)
            {
                NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat)
            });
        }

        if (fxArt is not null)
        {
            // RGFX's table uses the low six bits of the WLD surface number to look up a named TEXBSI image.
            var art = fxArt.Bind(records.Select(record => (textureSet, record)).ToArray(), cancellationToken);
            var notes = new List<SceneDiagnostic>(art.Diagnostics)
            {
                Assumed(name, quads, "3dfx TEXBSI frame zero with the software terrain texel span, rotation and diagonal. Hardware lighting, chroma key and fog are unmeasured.")
            };
            AddScatter(notes, name, scatter);
            return (Document(file, source, name, primitives, art.Materials, art.Images, art.Samplers, notes,
                [Row(file, source, quads, scatter, records, null, context.NativeDetail)], []), quads);
        }

        var textures = XnGineModelTextures.Resolve(new XnGineTextureRequest(map, context, BethesdaGame.Redguard, facts,
            keys, XnGineTextureMode.BindImages, codec, RedguardSceneMemory.MeshReadCompanionAllowance), cancellationToken);
        var diagnostics = new List<SceneDiagnostic>(textures.Diagnostics)
        {
            Assumed(name, quads,
                "no shading (RG.EXE shades each polygon by its WORLD.INI world's sun through SHADE.nnn, B6, which only " +
                "the world view draws), frame 0 of animated surface records, and the whole grid where the engine draws a " +
                "31 x 31-quad window around the camera")
        };
        if (light is not null)
        {
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.TerrainShadeUnavailable,
                string.Create(CultureInfo.InvariantCulture,
                    $"terrain {name} is drawn with its raw texels: the light of WORLD.INI world {light.WorldIndex} " +
                    $"({light.Basis}) cannot be applied: {unshadedReason}")));
        }

        AddScatter(diagnostics, name, scatter);
        var native = new List<SceneNativeState>(textures.NativeStates)
        {
            Row(file, source, quads, scatter, records, null, context.NativeDetail)
        };
        return (Document(file, source, name, primitives, XnGineModelMaterials.Build(textures.Resolutions),
            textures.Images, textures.Samplers, diagnostics, native, textures.Palettes), quads);
    }

    /// <summary>
    ///     A builder vertex in the document frame: the world-unit position times 256 into native units under
    ///     Q = diag(1, -1, -1), exact in float32; normal zero (the primitives are Flat), color white, the texel UV as it is.
    /// </summary>
    /// <param name="vertex">The builder's vertex.</param>
    /// <returns>The document vertex.</returns>
    internal static SceneVertex DocumentVertex(XnGineVertex vertex)
    {
        return new SceneVertex(
            new Vector3(vertex.Position.X * 256f, vertex.Position.Y * -256f, vertex.Position.Z * -256f),
            Vector3.Zero, Vector4.One, vertex.TexelUv);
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

    /// <summary>The terrain document of a shaded terrain (see the type remarks).</summary>
    private static ModelDocument Shaded(XnGineCompanionFile file, RedguardSceneTerrainSource source, string name,
        int quads, int scatter, IReadOnlyList<int> records, RedguardSceneTerrainShading shading,
        RedguardSceneShadedTerrain shaded, ModelNativeDetail detail, string? paletteLightReason)
    {
        var diagnostics = new List<SceneDiagnostic>
        {
            Assumed(name, quads, shaded.PaletteLight is null
                ? "frame 0 of animated surface records, the whole grid where the engine draws a 31 x 31-quad window " +
                  "around the camera, and no haze"
                : "frame 0 of animated surface records, the whole grid where the engine draws a 31 x 31-quad window " +
                  "around the camera, and the haze by each pixel's own view depth instead of RG.EXE's span rule"),
            RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.TerrainShaded,
                shading.Note(name, shaded, paletteLightReason))
        };
        AddScatter(diagnostics, name, scatter);
        var native = new List<SceneNativeState> { Row(file, source, quads, scatter, records, shading.Row(shaded), detail) };
        return Document(file, source, name, shaded.Primitives, shaded.Materials, shaded.Images, shaded.Samplers,
            diagnostics, native, []);
    }

    private static ModelDocument Document(XnGineCompanionFile file, RedguardSceneTerrainSource source, string name,
        IReadOnlyList<ScenePrimitive> primitives, IReadOnlyList<SceneMaterial> materials, IReadOnlyList<SceneImage> images,
        IReadOnlyList<SceneSampler> samplers, IReadOnlyList<SceneDiagnostic> diagnostics,
        IReadOnlyList<SceneNativeState> native, IReadOnlyList<ScenePalette> palettes)
    {
        var node = new SceneNode(name, Matrix4x4.Identity, meshIndex: 0) { Role = SceneNodeRole.Transform };
        return new ModelDocument(TerrainFormat, name, [new SceneDefinition(name, [0])], [node],
            [new SceneMesh(name, primitives)], materials: materials, images: images, samplers: samplers,
            diagnostics: diagnostics, units: RedguardSceneUnits.Units, sourceBasis: RedguardSceneUnits.Basis,
            nativeStates: native, palettes: palettes)
        {
            SourceProvenance = new SceneSourceProvenance(file.Item.Reference.Path, source.Sha256)
        };
    }

    /// <summary>The geometry note every terrain carries, with what stays approximate.</summary>
    private static SceneDiagnostic Assumed(string name, int quads, string approximate)
    {
        return RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.TerrainAssumed, string.Create(
            CultureInfo.InvariantCulture,
            $"terrain {name}: {quads} quads of {RedguardWldFile.MapSize - 1} x {RedguardWldFile.MapSize - 1} cells, " +
            $"each split on its (cx, cz)-(cx+1, cz+1) diagonal as RG.EXE draws and walks it (FUN_003600E5, " +
            $"FUN_00351128) and wound as RG.EXE draws it, texels 1 to 63 of each 64 x 64 record per cell as RG.EXE " +
            $"steps them (both applied by the shared terrain builder, as in the legacy exports); still approximate: " +
            $"{approximate}; the terrain is the default-off scene.terrain layer"));
    }

    private static void AddScatter(List<SceneDiagnostic> diagnostics, string name, int scatter)
    {
        if (scatter > 0)
        {
            diagnostics.Add(RedguardSceneDiagnostics.Create(RedguardSceneDiagnostics.TerrainScatterUnplaced,
                string.Create(CultureInfo.InvariantCulture,
                    $"terrain {name}: {scatter} cells name a scatter flat (WLD layer 1, bits 2-7: a billboard RG.EXE draws " +
                    $"at the cell from the texture set the tile header's u16 at +4 names, and only when that word exceeds 1, " +
                    $"FUN_0035F7AA), and the scene places none of them; every retail WLD leaves this layer zero and that " +
                    $"word 0")));
        }
    }

    private static SceneNativeState Row(XnGineCompanionFile file, RedguardSceneTerrainSource source, int quads,
        int scatter, IReadOnlyList<int> records, JsonObject? shading, ModelNativeDetail detail)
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
            ["records"] = new JsonArray(records.Select(static record => (JsonNode?)record).ToArray()),
            ["rule"] = GeometryRule,
            ["evidence"] = GeometryEvidence,
            ["placement"] = "identity; the positions are already native units under Q = diag(1, -1, -1) (Y and Z negated)"
        };
        if (shading is not null)
        {
            payload["shading"] = shading;
        }

        var location = new SceneSourceLocation(file.Identity, "wld", 0, source.Bytes.Length, file.Item.Reference);
        return detail == ModelNativeDetail.Full
            ? new SceneNativeState(new SceneElementRef(SceneElementKind.Document), TerrainKind, 1, payload.ToJsonString(),
                location, source.Bytes)
            : new SceneNativeState(new SceneElementRef(SceneElementKind.Document), TerrainKind, 1, payload.ToJsonString(),
                location);
    }
}
