using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     A Redguard terrain drawn with RG.EXE's scape shading for a world view (B6, 2026-10-10,
///     docs/formats/redguard-rg-exe-scape-shading-20261010.md; <see cref="RedguardScapeShading" />): what one light request
///     (<see cref="RedguardSceneTerrainLight" />) resolves to, the world's light, SHADE table and palette and the WLD's
///     texture set, and the shaded terrain built from them.
/// </summary>
/// <remarks>
///     <para>
///         Inputs (<see cref="Prepare" />): the requested world's entry in the plan's WORLD.INI bytes
///         (<see cref="RedguardScapeLight.TryRead" />); its <c>SHADE.nnn</c>; its palette, the first that reads of the world's
///         <c>world_palette</c>, the map's <c>STEM.COL</c> and <c>art_pal.COL</c> (the order the scene reader's plan takes),
///         because a SHADE table indexes its own world's palette; and the WLD tile's texture set (TEXTURE.302 on retail).
///         They load through a companion store of the per-read allowance
///         (<see cref="RedguardSceneMemory.MeshReadCompanionAllowance" />), as a terrain read's TEXTURE files do. The world
///         that registers the map first decides the terrain (the plan's WLD); every retail world registering a map names the
///         same WLD.
///     </para>
///     <para>
///         Drawn (<see cref="Build" />): the builder's triangles keep their positions, UVs (texels 1 to 63 of each record)
///         and winding; each takes its polygon's row from its own normal, and the triangles are grouped by texture variant,
///         one per distinct (record, row) the drawn triangles use. A variant's image is the record's frame 0 remapped through
///         the SHADE row (<see cref="RedguardShadeTable.Remap" />; the raw texels at row 63 or more), written as an indexed
///         PNG over the world's palette, exactly the indices RG.EXE writes to its frame buffer; its material is unlit (the
///         image carries the light), opaque and double-sided like the unshaded terrain's. Both triangles of a quad on one
///         variant keep their four shared vertices; a quad whose triangles differ gets three per triangle. A record that
///         does not decode fails the whole shading, and the terrain is drawn unshaded with the reason.
///     </para>
///     <para>
///         Drawn by palette light programs (<see cref="BuildProgrammed" />, when the request carries a publisher,
///         <see cref="RedguardSceneTerrainLight.PublishPaletteLight" />, and the world's HAZE.nnn reads): the builder's
///         chunks as they are, four shared vertices a cell, each triangle's row in a per-triangle Face stream, one
///         programmed material per record over the record's raw frame 0 as an indexed PNG
///         (<see cref="RedguardScenePaletteLight" />), the SHADE remap and the haze done by Shared's palette light route
///         at display resolution. The environment the programs name is published before the document is returned.
///     </para>
///     <para>
///         Not drawn: the frames of the eight animated TEXTURE.302 records past frame 0; by the variants, also the haze RG.EXE
///         applies after every span (the world's HAZE.nnn by view-space depth from 3,032 to 3,800 world units), which
///         depends on the view.
///     </para>
///     <para>
///         An export (LIT-EXPORT stage 1, <see cref="Export" />) keeps the variants exactly as the world view builds them
///         and only changes their sampler to Nearest, so a viewer fetches each variant's palette colors as RG.EXE writes
///         them instead of blending neighbors; the world view's terrain keeps its sampler.
///     </para>
/// </remarks>
internal sealed class RedguardSceneTerrainShading
{
    /// <summary>The most vertices one shaded primitive holds (the terrain builder's chunk bound).</summary>
    public const int MaximumVerticesPerPrimitive = RedguardTerrainMeshBuilder.MaxQuadsPerSubMesh * 4;

    /// <summary>The stated choice for a polygon whose product wraps in RG.EXE (<see cref="RedguardScapeShade.Wrapped" />).</summary>
    public const string WrapChoice =
        "drawn unshaded, the value RG.EXE's product has without its 32-bit wrap (every wrapped polygon is past row 255); " +
        "the engine reads memory below its SHADE table there, which BMT cannot reproduce";

    /// <summary>What the shaded terrain leaves out.</summary>
    public const string HazeNote =
        "the haze is not drawn: RG.EXE remaps every span through the world's HAZE.nnn by view-space depth, linear within " +
        "the span, from 3,032 to 3,800 world units (0x35A13C, 0x35CF40, 0x353F94), which depends on the view";

    /// <summary>Why an export of a map without terrain carries no game light.</summary>
    public const string NoTerrainReason =
        "the map places no terrain, the only part whose game light BMT reads (flats are full-bright in every read; " +
        "RG.EXE's light on statics and objects was not traced)";

    /// <summary>
    ///     What an export's light row names as dropped (LIT-EXPORT stated approximation A1): the world's haze, the post a
    ///     palette light program carries (<see cref="RedguardScenePaletteLight" />), by the name Shared's bake gives a
    ///     dropped post.
    /// </summary>
    public static IReadOnlyList<string> ExportDropped { get; } =
    [
        "post IndexRemapByPointer (the world's HAZE.nnn by view depth from 3,032 to 3,800 world units)"
    ];

    private readonly DaggerfallTextureFileHeaders _headers;
    private readonly byte[] _paletteRgb;

    private RedguardSceneTerrainShading(RedguardSceneTerrainLight request, RedguardScapeLight light,
        RedguardShadeTable shade, XnGineCompanionFile shadeFile, XnGineCompanionFile paletteFile, byte[] paletteRgb,
        XnGineCompanionFile textureFile, DaggerfallTextureFileHeaders headers,
        (RedguardShadeTable Table, XnGineCompanionFile File)? haze, string? paletteLightReason)
    {
        Request = request;
        Light = light;
        Shade = shade;
        ShadeFile = shadeFile;
        PaletteFile = paletteFile;
        _paletteRgb = paletteRgb;
        TextureFile = textureFile;
        _headers = headers;
        Haze = haze?.Table;
        HazeFile = haze?.File;
        PaletteLightReason = paletteLightReason;
    }

    /// <summary>The request the shading answers.</summary>
    public RedguardSceneTerrainLight Request { get; }

    /// <summary>The requested world's light.</summary>
    public RedguardScapeLight Light { get; }

    /// <summary>The world's SHADE table.</summary>
    public RedguardShadeTable Shade { get; }

    /// <summary>The SHADE table's companion.</summary>
    public XnGineCompanionFile ShadeFile { get; }

    /// <summary>The palette the variants are drawn over.</summary>
    public XnGineCompanionFile PaletteFile { get; }

    /// <summary>The WLD's texture set.</summary>
    public XnGineCompanionFile TextureFile { get; }

    /// <summary>The world's HAZE table, read only when the request carries a palette light publisher; else null.</summary>
    public RedguardShadeTable? Haze { get; }

    /// <summary>The HAZE table's companion, or null.</summary>
    public XnGineCompanionFile? HazeFile { get; }

    /// <summary>Why a requested palette light terrain cannot be drawn (the HAZE table does not read), or null.</summary>
    public string? PaletteLightReason { get; }

    /// <summary>Whether the terrain is drawn by palette light programs (<see cref="BuildProgrammed" />).</summary>
    public bool CanProgram => Request.PublishPaletteLight is not null && Haze is not null;

    /// <summary>Resolves a light request's inputs (see the type remarks), or says why the terrain cannot be shaded.</summary>
    /// <param name="request">The request.</param>
    /// <param name="plan">The map's companion plan, whose WORLD.INI bytes name the world.</param>
    /// <param name="map">The map occurrence on whose behalf the companions are resolved.</param>
    /// <param name="context">The map's read context.</param>
    /// <param name="textureSet">The WLD tile's texture set (302 on retail).</param>
    /// <param name="reason">Why the terrain cannot be shaded, or null.</param>
    /// <param name="cancellationToken">Cancels resolution and reads.</param>
    /// <returns>The shading, or null with <paramref name="reason" />.</returns>
    public static RedguardSceneTerrainShading? Prepare(RedguardSceneTerrainLight request, RedguardSceneCompanionPlan plan,
        ModelSourceItem map, ModelReadContext context, int textureSet, out string? reason,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(context);
        var culture = CultureInfo.InvariantCulture;
        if (World(plan, request.WorldIndex, out reason) is not { } world ||
            RedguardScapeLight.TryRead(world, out reason) is not { } light)
        {
            return null;
        }

        var store = new XnGineCompanionFiles(map, context, RedguardSceneMemory.MeshReadCompanionAllowance,
            cancellationToken);
        var shadeFile = store.TryRead(light.ShadeFileName, out var shadeReason);
        if (shadeFile is null)
        {
            reason = string.Create(culture, $"world {light.WorldIndex}'s {light.ShadeFileName} does not load: {shadeReason}");
            return null;
        }

        RedguardShadeTable shade;
        try
        {
            shade = RedguardShadeTable.Parse(shadeFile.Bytes, shadeFile.FileName);
        }
        catch (InvalidDataException error)
        {
            reason = error.Message;
            return null;
        }

        var stem = Path.GetFileNameWithoutExtension(map.Reference.Path);
        if (ReadPalette(world, stem, store, out reason) is not { } palette)
        {
            return null;
        }

        var textureName = "TEXTURE." + textureSet.ToString("D3", culture);
        var textureFile = store.TryRead(textureName, out var textureReason);
        if (textureFile is null)
        {
            reason = string.Create(culture, $"the terrain's {textureName} does not load: {textureReason}");
            return null;
        }

        DaggerfallTextureFileHeaders headers;
        try
        {
            headers = DaggerfallTextureFile.ReadHeaders(textureFile.Bytes, textureFile.FileName);
        }
        catch (InvalidDataException error)
        {
            reason = textureFile.FileName + " does not read: " + error.Message;
            return null;
        }

        (RedguardShadeTable, XnGineCompanionFile)? haze = null;
        string? paletteLightReason = null;
        if (request.PublishPaletteLight is not null)
        {
            haze = ReadHaze(world, store, out paletteLightReason);
        }

        reason = null;
        return new RedguardSceneTerrainShading(request, light, shade, shadeFile, palette.File, palette.Rgb, textureFile,
            headers, haze, paletteLightReason);
    }

    /// <summary>
    ///     Draws the terrain by palette light programs (see the type remarks): the builder's chunks with their row streams,
    ///     one programmed material and one raw index image per record, and the environment they name.
    /// </summary>
    /// <param name="mesh">The terrain builder's mesh of <paramref name="world" />.</param>
    /// <param name="world">The terrain.</param>
    /// <param name="codec">The scene-wide pixel codec.</param>
    /// <param name="reason">Why the programs cannot be built (no HAZE table, a record that does not decode or encode), or null.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The programmed terrain, its <see cref="RedguardSceneShadedTerrain.PaletteLight" /> set, or null with <paramref name="reason" />.</returns>
    public RedguardSceneShadedTerrain? BuildProgrammed(XnGineTriangleMesh mesh, RedguardWldFile world,
        IXnGineTextureCodec codec, out string? reason, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(codec);
        if (Haze is not { } haze || HazeFile is not { } hazeFile)
        {
            reason = PaletteLightReason ?? "the terrain light carries no palette light publisher";
            return null;
        }

        var records = new SortedDictionary<int, (byte[] Png, string Digest, ScenePaletteIndexImage Image)>();
        foreach (var subMesh in mesh.SubMeshes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (subMesh.TextureArchive != world.TextureSet)
            {
                reason = string.Create(CultureInfo.InvariantCulture,
                    $"a terrain sub-mesh names TEXTURE.{subMesh.TextureArchive:D3}, not the tile's set {world.TextureSet}");
                return null;
            }

            if (records.ContainsKey(subMesh.TextureRecord))
            {
                continue;
            }

            if (Decode(subMesh.TextureRecord, codec, out reason) is not { } decoded)
            {
                return null;
            }

            var name = RecordName(world.TextureSet, subMesh.TextureRecord);
            try
            {
                var png = codec.EncodeIndexedPng(decoded.Width, decoded.Height, decoded.Indices, _paletteRgb,
                    ReadOnlySpan<byte>.Empty);
                records.Add(subMesh.TextureRecord,
                    (png, Convert.ToHexStringLower(SHA256.HashData(png)), ScenePaletteIndexImage.Decode(png)));
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException)
            {
                reason = name + " does not encode as an index image: " + error.Message;
                return null;
            }
        }

        var environmentId = RedguardScenePaletteLight.EnvironmentId(ShadeFile.Sha256, hazeFile.Sha256,
            PaletteFile.Sha256, records.Values.Select(static record => record.Digest));
        ScenePaletteLightEnvironment environment;
        try
        {
            environment = RedguardScenePaletteLight.Environment(environmentId, Shade, ShadeFile, haze, hazeFile,
                PaletteFile, records.Values.Select(static record => record.Image));
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException)
        {
            reason = "the terrain's palette light environment does not build: " + error.Message;
            return null;
        }

        var materials = new List<SceneMaterial>(records.Count);
        var images = new List<SceneImage>(records.Count);
        var materialOf = new Dictionary<int, int>(records.Count);
        foreach (var (record, (png, digest, _)) in records)
        {
            var name = RecordName(world.TextureSet, record);
            materialOf.Add(record, materials.Count);
            images.Add(new SceneImage(name, png, ProgrammedImageExtras(world.TextureSet, record)));
            materials.Add(ScenePaletteLightMaterials.Create(name, new SceneTextureBinding(materials.Count, 0),
                RedguardScenePaletteLight.Program(environmentId, digest), doubleSided: true));
        }

        var triangleRows = new int[RedguardScapeShading.UnshadedRow + 1];
        var primitives = new List<ScenePrimitive>(mesh.SubMeshes.Count);
        foreach (var subMesh in mesh.SubMeshes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var triangles = subMesh.Indices.Count / 3;
            var rows = new int[triangles];
            for (var t = 0; t < triangles; t++)
            {
                rows[t] = ShadeOf(subMesh, t).VariantRow;
                triangleRows[rows[t]]++;
            }

            // Q is a rotation: the builder's corner order still faces up, so the indices are the builder's, and the face
            // list is exactly the triangle list the Face stream is indexed by.
            var indices = subMesh.Indices.ToArray();
            primitives.Add(new ScenePrimitive(RecordName(world.TextureSet, subMesh.TextureRecord),
                subMesh.Vertices.Select(RedguardSceneTerrain.DocumentVertex).ToArray(), indices,
                materialIndex: materialOf[subMesh.TextureRecord], normalMode: SceneNormalMode.Flat)
            {
                NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat),
                Faces = new SceneFaceList(Enumerable.Repeat(3, triangles), indices),
                Attributes = [RedguardScenePaletteLight.RowStreamOf(rows)]
            });
        }

        var census = RedguardScapeShadeCensus.Measure(world, Light, cancellationToken);
        reason = null;
        return new RedguardSceneShadedTerrain(primitives, materials, images,
            [new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat)], [], census, triangleRows,
            environment);
    }

    /// <summary>A programmed record's material and image name.</summary>
    /// <param name="archive">The TEXTURE set.</param>
    /// <param name="record">The record.</param>
    /// <returns>For example <c>TEXTURE.302#1 scape light</c>.</returns>
    public static string RecordName(int archive, int record)
    {
        return string.Create(CultureInfo.InvariantCulture, $"TEXTURE.{archive:D3}#{record} scape light");
    }

    /// <summary>
    ///     Shades a terrain mesh (see the type remarks): its triangles grouped into one primitive per variant and chunk, the
    ///     variants' unlit materials and images, and the census.
    /// </summary>
    /// <param name="mesh">The terrain builder's mesh of <paramref name="world" />.</param>
    /// <param name="world">The terrain.</param>
    /// <param name="codec">The scene-wide pixel codec.</param>
    /// <param name="reason">Why the terrain cannot be shaded (a record that does not decode or encode), or null.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The shaded terrain, or null with <paramref name="reason" />.</returns>
    public RedguardSceneShadedTerrain? Build(XnGineTriangleMesh mesh, RedguardWldFile world, IXnGineTextureCodec codec,
        out string? reason, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(codec);
        var texels = new Dictionary<int, (int Width, int Height, byte[] Indices)>();
        foreach (var subMesh in mesh.SubMeshes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (subMesh.TextureArchive != world.TextureSet)
            {
                reason = string.Create(CultureInfo.InvariantCulture,
                    $"a terrain sub-mesh names TEXTURE.{subMesh.TextureArchive:D3}, not the tile's set {world.TextureSet}");
                return null;
            }

            if (texels.ContainsKey(subMesh.TextureRecord))
            {
                continue;
            }

            if (Decode(subMesh.TextureRecord, codec, out reason) is not { } decoded)
            {
                return null;
            }

            texels.Add(subMesh.TextureRecord, decoded);
        }

        var triangleRows = new int[RedguardScapeShading.UnshadedRow + 1];
        var groups = new SortedDictionary<(int Record, int Row), Group>();
        foreach (var subMesh in mesh.SubMeshes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assign(subMesh, groups, triangleRows);
        }

        var primitives = new List<ScenePrimitive>();
        var materials = new List<SceneMaterial>(groups.Count);
        var images = new List<SceneImage>(groups.Count);
        var variants = new List<(int Record, int Row)>(groups.Count);
        foreach (var ((record, row), group) in groups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (width, height, indices) = texels[record];
            var name = VariantName(world.TextureSet, record, row);
            byte[] png;
            try
            {
                png = codec.EncodeIndexedPng(width, height, Shade.Remap(indices, row), _paletteRgb,
                    ReadOnlySpan<byte>.Empty);
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException)
            {
                reason = name + " does not encode: " + error.Message;
                return null;
            }

            var variant = materials.Count;
            images.Add(new SceneImage(name, png, ImageExtras(world.TextureSet, record, row)));
            materials.Add(new SceneMaterial(name, Vector4.One, new SceneTextureBinding(variant, 0),
                alphaMode: SceneAlphaMode.Opaque, alphaCutoff: 0.5f, doubleSided: true, unlit: true)
            {
                LightingModel = SceneLightingModel.MetallicRoughness,
                MetallicFactor = 0f,
                RoughnessFactor = 1f
            });
            variants.Add((record, row));
            foreach (var (vertices, chunkIndices) in group.Chunks())
            {
                primitives.Add(new ScenePrimitive(name, vertices, chunkIndices, materialIndex: variant,
                    normalMode: SceneNormalMode.Flat)
                {
                    NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat)
                });
            }
        }

        var census = RedguardScapeShadeCensus.Measure(world, Light, cancellationToken);
        reason = null;
        return new RedguardSceneShadedTerrain(primitives, materials, images,
            [new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat)], variants, census, triangleRows);
    }

    /// <summary>The scene note of a shaded terrain: the world, its light, the census, the wrap choice and what is left out.</summary>
    /// <param name="terrainName">The WLD's name.</param>
    /// <param name="shaded">The shaded terrain.</param>
    /// <param name="paletteLightReason">Why palette light programs were requested and not drawn, or null.</param>
    /// <returns>The note.</returns>
    public string Note(string terrainName, RedguardSceneShadedTerrain shaded, string? paletteLightReason = null)
    {
        ArgumentNullException.ThrowIfNull(terrainName);
        ArgumentNullException.ThrowIfNull(shaded);
        var census = shaded.Census;
        var drawn = shaded.PaletteLight is { } environment
            ? string.Create(CultureInfo.InvariantCulture,
                $"{shaded.Materials.Count:N0} palette light materials, one per record (environment {environment.Id}: " +
                $"each triangle's row through {ShadeFile.FileName}, raw texels from row 63, then {HazeFile?.FileName}); " +
                $"on a sloped polygon the engine's row can differ by one with the camera view; " +
                $"{RedguardScenePaletteLight.HazeDrawnNote}")
            : string.Create(CultureInfo.InvariantCulture,
                $"{shaded.Materials.Count:N0} texture variants, one unlit material per drawn (record, row); on a sloped " +
                $"polygon the engine's row can differ by one with the camera view; {HazeNote}");
        if (paletteLightReason is not null)
        {
            drawn += "; palette light programs were requested and are not drawn: " + paletteLightReason;
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"terrain {terrainName} shaded as RG.EXE shades the scape, under {Light.Describe()} ({Request.Basis}), over " +
            $"{PaletteFile.FileName}: {RedguardScapeShading.RuleText}; {census.Polygons:N0} polygons as RG.EXE draws them " +
            $"(a planar unflagged quad is one), {census.FacingSun:N0} facing the sun, rows {census.DescribeRows()}; " +
            $"{census.Wrapped:N0} wrap RG.EXE's 32-bit product and are {WrapChoice}; {drawn}");
    }

    /// <summary>
    ///     An export's terrain and light row (LIT-EXPORT stage 1, design 2.3 and 5.5): a terrain the reader shaded under
    ///     <paramref name="light" /> comes back with every sampler Nearest (each variant's image and material unchanged) and
    ///     the baked row naming the world, its SHADE table and its palette; a terrain that is absent or could not be shaded
    ///     comes back as it is, with the not-applied row and why.
    /// </summary>
    /// <param name="terrain">The terrain the reader read under <paramref name="light" />.</param>
    /// <param name="plan">The map's companion plan, whose WORLD.INI bytes name the world.</param>
    /// <param name="light">The export's world: a Maps entry's own, else the map's plan world.</param>
    /// <param name="stem">The map's stem.</param>
    /// <param name="cancellationToken">Cancels the triangle count.</param>
    /// <returns>The terrain and the row.</returns>
    /// <exception cref="ArgumentException">The light carries a palette light publisher (an export draws no program).</exception>
    /// <exception cref="InvalidOperationException">A shaded terrain's world or shading row does not read back.</exception>
    /// <remarks>
    ///     The counts: every terrain triangle is exact (one SHADE row per polygon is a Constant row, exact as one variant per
    ///     (record, row); the closed form is the static state, where RG.EXE's view-space fixed point can move a sloped
    ///     polygon's row by one with the camera), but for the triangles of polygons whose 32-bit product wraps: those draw
    ///     unshaded by <see cref="WrapChoice" />, where RG.EXE reads memory BMT cannot reproduce, so they are counted without
    ///     a proved bound and the row's observed difference (0) is not a measurement (the description says so).
    /// </remarks>
    public static (RedguardSceneTerrainResult Terrain, SceneDiagnostic Row) Export(RedguardSceneTerrainResult terrain,
        RedguardSceneCompanionPlan plan, RedguardSceneTerrainLight light, string stem,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(light);
        ArgumentNullException.ThrowIfNull(stem);
        if (light.PublishPaletteLight is not null)
        {
            throw new ArgumentException(
                "An export's terrain light draws the per-(record, row) variants and carries no palette light publisher.",
                nameof(light));
        }

        var culture = CultureInfo.InvariantCulture;
        if (terrain.Document is not { } document || terrain.Source is not { } source)
        {
            return (terrain, ClassicExportLight.NotAppliedRow(terrain.RequestedName is null
                ? NoTerrainReason
                : string.Create(culture, $"the terrain {terrain.RequestedName} is not placed ({terrain.Reason})")));
        }

        if (!document.Diagnostics.Any(static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.TerrainShaded))
        {
            return (terrain, ClassicExportLight.NotAppliedRow(string.Create(culture,
                $"the light of WORLD.INI world {light.WorldIndex} cannot be applied to the terrain (the " +
                $"{RedguardSceneDiagnostics.TerrainShadeUnavailable} diagnostic says why)")));
        }

        if (World(plan, light.WorldIndex, out var reason) is not { } world ||
            RedguardScapeLight.TryRead(world, out reason) is not { } scape)
        {
            throw new InvalidOperationException(string.Create(culture,
                $"The shaded terrain's world {light.WorldIndex} does not read back: {reason}"));
        }

        var (terrainName, shadeName, paletteName) = ShadedNames(document);
        var mesh = RedguardTerrainMeshBuilder.Build(source.World, static (_, _) => (1, 1));
        var triangles = 0;
        var wrapped = 0;
        foreach (var subMesh in mesh.SubMeshes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var t = 0; t < subMesh.TriangleCount; t++)
            {
                triangles++;
                if (ShadeOf(scape, subMesh, t).Wrapped)
                {
                    wrapped++;
                }
            }
        }

        var description = string.Create(culture,
            $"Redguard {stem} under WORLD.INI world {light.WorldIndex} ({light.Basis}), {shadeName}, {paletteName}: the " +
            $"terrain {terrainName} as RG.EXE shades the scape, one SHADE row per polygon by the closed form and raw " +
            $"texels from row 63, one variant per (record, row) (on a sloped polygon the engine's row can move by one " +
            $"with the camera, which a file has none of); {wrapped:N0} triangles of polygons whose 32-bit product wraps " +
            $"are drawn unshaded, a stated choice where RG.EXE reads memory below its SHADE table, so the observed " +
            $"difference below is not a measurement; flats full-bright as in every read; statics and objects keep their " +
            $"read materials (RG.EXE's model light was not traced); one world per file");
        var nearest = WithNearestSamplers(document);
        return (terrain with { Document = nearest, Placement = RedguardSceneMeshes.PlacementShape(nearest) },
            ClassicExportLight.BakedRow(RedguardScenePaletteLight.StateId, description, ExportDropped,
                triangles - wrapped, 0, wrapped, 0, 0));
    }

    /// <summary>The native row's <c>shading</c> object (see <see cref="RedguardSceneTerrain" />).</summary>
    /// <param name="shaded">The shaded terrain.</param>
    /// <returns>The object.</returns>
    public JsonObject Row(RedguardSceneShadedTerrain shaded)
    {
        ArgumentNullException.ThrowIfNull(shaded);
        var census = shaded.Census;
        return new JsonObject
        {
            ["rule"] = RedguardScapeShading.RuleId,
            ["ruleText"] = RedguardScapeShading.RuleText,
            ["world"] = Light.WorldIndex,
            ["basis"] = Request.Basis,
            ["ambient"] = Light.Ambient,
            ["sun"] = new JsonArray(JsonValue.Create(Light.SunX), JsonValue.Create(Light.SunY), JsonValue.Create(Light.SunZ)),
            ["brightness"] = Light.Brightness,
            ["shade"] = Companion(ShadeFile),
            ["palette"] = Companion(PaletteFile),
            ["texture"] = Companion(TextureFile),
            ["polygons"] = census.Polygons,
            ["facingSun"] = census.FacingSun,
            ["wrapped"] = census.Wrapped,
            ["wrappedChoice"] = WrapChoice,
            ["unshaded"] = census.Unshaded,
            ["polygonRows"] = Histogram(census.Rows),
            ["triangles"] = shaded.TriangleRows.Sum(),
            ["triangleRows"] = Histogram(shaded.TriangleRows),
            ["variants"] = shaded.Variants.Count,
            ["materials"] = shaded.Materials.Count,
            ["haze"] = shaded.PaletteLight is null ? HazeNote : RedguardScenePaletteLight.HazeDrawnNote,
            ["paletteLight"] = shaded.PaletteLight is { } environment && HazeFile is { } hazeFile
                ? RedguardScenePaletteLight.Row(environment, hazeFile)
                : null
        };
    }

    /// <summary>A variant's material and image name: the record and its row, or <c>unshaded</c>.</summary>
    /// <param name="archive">The TEXTURE set.</param>
    /// <param name="record">The record.</param>
    /// <param name="row">The variant row (<see cref="RedguardScapeShading.UnshadedRow" /> for unshaded).</param>
    /// <returns>For example <c>TEXTURE.302#1 row 61</c> or <c>TEXTURE.302#1 unshaded</c>.</returns>
    public static string VariantName(int archive, int record, int row)
    {
        return row >= RedguardScapeShading.UnshadedRow
            ? string.Create(CultureInfo.InvariantCulture, $"TEXTURE.{archive:D3}#{record} unshaded")
            : string.Create(CultureInfo.InvariantCulture, $"TEXTURE.{archive:D3}#{record} row {row}");
    }

    /// <summary>The requested world in the plan's WORLD.INI bytes, or why there is none.</summary>
    private static RedguardWorld? World(RedguardSceneCompanionPlan plan, int index, out string? reason)
    {
        var culture = CultureInfo.InvariantCulture;
        if (plan.RegistryBytes.IsEmpty)
        {
            reason = string.Create(culture, $"WORLD.INI is unavailable, so world {index}'s light is unknown");
            return null;
        }

        RedguardWorldIni registry;
        try
        {
            registry = RedguardWorldIni.Parse(Encoding.Latin1.GetString(plan.RegistryBytes.Span));
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        {
            reason = "WORLD.INI holds a world index that does not parse: " + error.Message;
            return null;
        }

        var world = registry.Worlds.FirstOrDefault(candidate => candidate.Index == index);
        reason = world is null ? string.Create(culture, $"WORLD.INI declares no world {index}") : null;
        return world;
    }

    /// <summary>The first palette that reads of the world's own, the map's same-stem one and the default.</summary>
    private static (XnGineCompanionFile File, byte[] Rgb)? ReadPalette(RedguardWorld world, string stem,
        XnGineCompanionFiles store, out string? reason)
    {
        var candidates = new List<string>(3);
        if (world.PalettePath is { } declared && Basename(declared) is { Length: > 0 } name)
        {
            candidates.Add(name);
        }

        candidates.Add(stem + ".COL");
        candidates.Add(RedguardSceneCompanionPlan.DefaultPaletteName);
        var reasons = new List<string>(candidates.Count);
        foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var file = store.TryRead(candidate, out var missing);
            if (file is null)
            {
                reasons.Add(missing ?? candidate + " was not read");
                continue;
            }

            try
            {
                _ = Palette.LoadDaggerfallCol(file.Bytes);
            }
            catch (InvalidDataException error)
            {
                reasons.Add(error.Message);
                continue;
            }

            reason = null;
            return (file, file.Bytes.AsSpan(8, Palette.RgbByteCount).ToArray());
        }

        reason = string.Create(CultureInfo.InvariantCulture,
            $"no palette for world {world.Index} reads: {string.Join("; ", reasons)}");
        return null;
    }

    /// <summary>
    ///     The world's HAZE table (WORLD.INI <c>world_haze</c>, absent 0, <c>3dart\HAZE.nnn</c>, as the sky reads it), or why
    ///     it does not read; then the terrain keeps its variants and says why.
    /// </summary>
    private static (RedguardShadeTable Table, XnGineCompanionFile File)? ReadHaze(RedguardWorld world,
        XnGineCompanionFiles store, out string? reason)
    {
        if (!RedguardSkySettings.TryReadHazeNumber(world, out var number, out reason))
        {
            return null;
        }

        var name = RedguardShadeTable.HazeFileName(number);
        var file = store.TryRead(name, out var missing);
        if (file is null)
        {
            reason = string.Create(CultureInfo.InvariantCulture,
                $"world {world.Index}'s {name} does not load: {missing}");
            return null;
        }

        try
        {
            return (RedguardShadeTable.Parse(file.Bytes, file.FileName), file);
        }
        catch (InvalidDataException error)
        {
            reason = error.Message;
            return null;
        }
    }

    /// <summary>The last segment of a registry path such as <c>3DART\island.COL</c>.</summary>
    private static string Basename(string path)
    {
        var normalized = path.Replace('\\', '/').Trim();
        return normalized[(normalized.LastIndexOf('/') + 1)..];
    }

    private static JsonObject Companion(XnGineCompanionFile file)
    {
        return new JsonObject
        {
            ["name"] = file.FileName,
            ["requested"] = file.RequestedName,
            ["companion"] = file.Identity,
            ["sha256"] = file.Sha256,
            ["length"] = file.Bytes.Length
        };
    }

    /// <summary>A row histogram as a JSON object: the rows below 63 by number, then <c>unshaded</c>.</summary>
    private static JsonObject Histogram(IReadOnlyList<int> rows)
    {
        var histogram = new JsonObject();
        for (var row = 0; row < RedguardScapeShading.UnshadedRow; row++)
        {
            if (rows[row] > 0)
            {
                histogram[row.ToString(CultureInfo.InvariantCulture)] = rows[row];
            }
        }

        histogram["unshaded"] = rows[RedguardScapeShading.UnshadedRow];
        return histogram;
    }

    private string ImageExtras(int archive, int record, int row)
    {
        return new JsonObject
        {
            ["rule"] = RedguardScapeShading.RuleId,
            ["texture"] = string.Create(CultureInfo.InvariantCulture, $"TEXTURE.{archive:D3}"),
            ["record"] = record,
            ["row"] = row >= RedguardScapeShading.UnshadedRow ? null : JsonValue.Create(row),
            ["unshaded"] = row >= RedguardScapeShading.UnshadedRow,
            ["world"] = Light.WorldIndex,
            ["shade"] = ShadeFile.FileName,
            ["palette"] = PaletteFile.FileName
        }.ToJsonString();
    }

    private string ProgrammedImageExtras(int archive, int record)
    {
        return new JsonObject
        {
            ["rule"] = RedguardScenePaletteLight.RuleId,
            ["texture"] = string.Create(CultureInfo.InvariantCulture, $"TEXTURE.{archive:D3}"),
            ["record"] = record,
            ["frame"] = 0,
            ["indices"] = "raw frame 0; the SHADE row and the HAZE level are applied by the palette light program",
            ["world"] = Light.WorldIndex,
            ["shade"] = ShadeFile.FileName,
            ["haze"] = HazeFile?.FileName,
            ["palette"] = PaletteFile.FileName
        }.ToJsonString();
    }

    /// <summary>Frame 0 of one record of the texture set, or why it cannot be drawn.</summary>
    private (int Width, int Height, byte[] Indices)? Decode(int record, IXnGineTextureCodec codec, out string? reason)
    {
        var culture = CultureInfo.InvariantCulture;
        if (record < 0 || record >= _headers.Records.Count)
        {
            reason = string.Create(culture,
                $"{TextureFile.FileName} holds {_headers.Records.Count} records; the terrain names record {record}");
            return null;
        }

        var header = _headers.Records[record];
        if (header.Form is DaggerfallTextureRecordForm.Empty or DaggerfallTextureRecordForm.Solid || header.Width <= 0 ||
            header.Height <= 0)
        {
            reason = string.Create(culture,
                $"{TextureFile.FileName} record {record} holds no drawable image (form {header.Form}, {header.Width}x{header.Height})");
            return null;
        }

        try
        {
            var indices = codec.DecodeTextureRecordFrame0(TextureFile.Bytes, TextureFile.FileName, record,
                BethesdaGame.Redguard);
            reason = null;
            return (header.Width, header.Height, indices);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException)
        {
            reason = string.Create(culture, $"{TextureFile.FileName} record {record} does not decode: {error.Message}");
            return null;
        }
    }

    /// <summary>
    ///     Puts a sub-mesh's triangles in their variants' groups, two at a time: the builder writes each quad as two
    ///     consecutive triangles, which stay one four-vertex quad when they share a variant.
    /// </summary>
    private void Assign(XnGineSubMesh subMesh, SortedDictionary<(int Record, int Row), Group> groups, int[] triangleRows)
    {
        var triangles = subMesh.Indices.Count / 3;
        for (var t = 0; t < triangles; t += 2)
        {
            var first = ShadeOf(subMesh, t).VariantRow;
            triangleRows[first]++;
            if (t + 1 == triangles)
            {
                GroupOf(groups, subMesh.TextureRecord, first).Add(subMesh, 3 * t, 3);
                break;
            }

            var second = ShadeOf(subMesh, t + 1).VariantRow;
            triangleRows[second]++;
            if (first == second)
            {
                GroupOf(groups, subMesh.TextureRecord, first).Add(subMesh, 3 * t, 6);
            }
            else
            {
                GroupOf(groups, subMesh.TextureRecord, first).Add(subMesh, 3 * t, 3);
                GroupOf(groups, subMesh.TextureRecord, second).Add(subMesh, 3 * t + 3, 3);
            }
        }
    }

    /// <summary>
    ///     A triangle's shade from its corners in drawn order: the builder's positions are RG.EXE's world-unit corners
    ///     (integers below 2^17 in magnitude, exact in float32), so the normal is the engine's exactly.
    /// </summary>
    private RedguardScapeShade ShadeOf(XnGineSubMesh subMesh, int triangle)
    {
        return ShadeOf(Light, subMesh, triangle);
    }

    /// <summary>A triangle's shade under a light (see the instance overload).</summary>
    private static RedguardScapeShade ShadeOf(RedguardScapeLight light, XnGineSubMesh subMesh, int triangle)
    {
        var p0 = Point(subMesh.Vertices[subMesh.Indices[3 * triangle]].Position);
        var p1 = Point(subMesh.Vertices[subMesh.Indices[3 * triangle + 1]].Position);
        var p2 = Point(subMesh.Vertices[subMesh.Indices[3 * triangle + 2]].Position);
        return RedguardScapeShading.Shade(light, RedguardScapeShading.Normal(p0, p1, p2));
    }

    /// <summary>A shaded terrain's WLD, SHADE table and palette names, as its native row records them.</summary>
    private static (string Terrain, string Shade, string Palette) ShadedNames(ModelDocument document)
    {
        var state = document.NativeStates.FirstOrDefault(static candidate =>
                        string.Equals(candidate.Kind, RedguardSceneTerrain.TerrainKind, StringComparison.Ordinal)) ??
                    throw new InvalidOperationException("The shaded terrain carries no terrain row.");
        var payload = JsonNode.Parse(state.PayloadJson);
        var terrain = payload?["wld"]?.GetValue<string>();
        var shade = payload?["shading"]?["shade"]?["name"]?.GetValue<string>();
        var palette = payload?["shading"]?["palette"]?["name"]?.GetValue<string>();
        return terrain is not null && shade is not null && palette is not null
            ? (terrain, shade, palette)
            : throw new InvalidOperationException("The shaded terrain's row names no WLD, SHADE table or palette.");
    }

    /// <summary>A copy of a document with every sampler Nearest (wrap kept, no anisotropy) and every other member kept.</summary>
    private static ModelDocument WithNearestSamplers(ModelDocument source)
    {
        var samplers = source.Samplers.Select(static sampler => sampler with
        {
            MinFilter = SceneTextureFilter.Nearest,
            MagFilter = SceneTextureFilter.Nearest,
            Anisotropy = null
        }).ToArray();
        return new ModelDocument(source.SourceFormat, source.Name, source.Scenes, source.Nodes, source.Meshes,
            materials: source.Materials, images: source.Images, samplers: samplers, animations: source.Animations,
            defaultSceneIndex: source.DefaultSceneIndex, sourceIdentity: source.SourceIdentity,
            extrasJson: source.ExtrasJson, skins: source.Skins, diagnostics: source.Diagnostics, units: source.Units,
            sourceBasis: source.SourceBasis, nativeStates: source.NativeStates, layerSets: source.LayerSets,
            palettes: source.Palettes, cameras: source.Cameras)
        {
            SourceProvenance = source.SourceProvenance,
            ReflectedFaces = source.ReflectedFaces
        };
    }

    private static (long X, long Y, long Z) Point(Vector3 position)
    {
        return ((long)position.X, (long)position.Y, (long)position.Z);
    }

    private static Group GroupOf(SortedDictionary<(int Record, int Row), Group> groups, int record, int row)
    {
        if (!groups.TryGetValue((record, row), out var group))
        {
            group = new Group();
            groups.Add((record, row), group);
        }

        return group;
    }

    /// <summary>One variant's triangles, in chunks of at most <see cref="MaximumVerticesPerPrimitive" /> vertices.</summary>
    private sealed class Group
    {
        private readonly List<(List<SceneVertex> Vertices, List<int> Indices)> _chunks = [];

        /// <summary>Appends <paramref name="count" /> indices of a sub-mesh from <paramref name="start" />, sharing their vertices.</summary>
        public void Add(XnGineSubMesh subMesh, int start, int count)
        {
            var distinct = new List<int>(count);
            for (var k = start; k < start + count; k++)
            {
                if (!distinct.Contains(subMesh.Indices[k]))
                {
                    distinct.Add(subMesh.Indices[k]);
                }
            }

            if (_chunks.Count == 0 || _chunks[^1].Vertices.Count + distinct.Count > MaximumVerticesPerPrimitive)
            {
                _chunks.Add((new List<SceneVertex>(), new List<int>()));
            }

            var (vertices, indices) = _chunks[^1];
            var first = vertices.Count;
            foreach (var source in distinct)
            {
                vertices.Add(RedguardSceneTerrain.DocumentVertex(subMesh.Vertices[source]));
            }

            for (var k = start; k < start + count; k++)
            {
                indices.Add(first + distinct.IndexOf(subMesh.Indices[k]));
            }
        }

        /// <summary>The chunks, in order.</summary>
        public IEnumerable<(IReadOnlyList<SceneVertex> Vertices, IReadOnlyList<int> Indices)> Chunks()
        {
            return _chunks.Select(static chunk => ((IReadOnlyList<SceneVertex>)chunk.Vertices,
                (IReadOnlyList<int>)chunk.Indices));
        }
    }
}
