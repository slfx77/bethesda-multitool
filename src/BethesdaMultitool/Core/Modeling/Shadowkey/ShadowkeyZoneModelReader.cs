using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Scene;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Shadowkey;

/// <summary>The world view's zone geometry and, when its terrain draws a palette light program, that program's environment.</summary>
/// <param name="Document">
///     The zone geometry (<see cref="ShadowkeyZoneModelReader.ReadGeometry(ModelSourceItem, ModelReadContext, ShadowkeyZoneLightRequest, CancellationToken)" />).
/// </param>
/// <param name="Environment">The terrain's palette light environment, or null for the light-row variants.</param>
internal sealed record ShadowkeyZoneGeometry(ModelDocument Document, ScenePaletteLightEnvironment? Environment);

/// <summary>
///     The Shadowkey zone reader, <c>bmt.shadowkey.zone</c> (cut-2 plan <c>docs/design/cut2-shadowkey-reader-plan-20260928.md</c>,
///     section 4): one zone, read from its <c>.zmp</c> with its companions and the pack, as one composed document of the
///     terrain, the sky and every placed mesh.
/// </summary>
/// <remarks>
///     <para>
///         Reading: the game option must be absent, <c>auto</c> or Shadowkey; the <c>.zmp</c> is read under
///         <see cref="MaximumSourceBytes" /> and the zone set through the context's companion resolver
///         (<see cref="ShadowkeyZoneSet" />); the terrain (<see cref="ShadowkeyZoneTerrain" />), the sky (the <c>.zsk</c>
///         payload through <see cref="ShadowkeyMesh.Parse" /> with its detected texture-header variant, the Sky shape of
///         <see cref="ShadowkeyMeshDocumentBuilder" />) and the placements, each in the state its Init script sets
///         (<see cref="ShadowkeyZoneSet.ResolveStates" />, docs/formats/shadowkey-6r51-script-state-20261028.md), are composed
///         by <see cref="ShadowkeyZoneComposition" />. The world view reads
///         <see cref="ReadGeometry(ModelSourceItem, ModelReadContext, ShadowkeyZoneLightRequest, CancellationToken)" /> instead: the
///         terrain and the sky alone, every placement being its own scene instance there.
///     </para>
///     <para>
///         The document: the composition re-stated under this reader's format id and the zone name, with the zone's
///         units and basis (<see cref="ShadowkeyModelUnits" />), the <c>.zmp</c> path and SHA-256 as its provenance, the
///         composed native rows and diagnostics followed by the zone's own (<see cref="ShadowkeyModelNativeState.Zone(ShadowkeyZoneSet, IReadOnlyList{ShadowkeyZonePlacement}, IReadOnlyList{ShadowkeyPlacementState}, ModelNativeDetail, ShadowkeyZoneTerrainResult, int)" />,
///         <see cref="ShadowkeyModelDiagnostics" />), the composed layer sets followed by the terrain's roofs and sky lids
///         (<see cref="ShadowkeyZoneTerrain.LayerSets" />, declared here so the composer's placement scoping does not
///         rename them; their members are the terrain placement's node offset plus the terrain's local index), and the
///         composition's extras (each placement's source and index ranges) unchanged. The per-item cache scope is not used.
///     </para>
///     <para>
///         Inspection (<see cref="ModelReadPurpose.Inspection" />) builds the same document as conversion, standard PNG
///         payloads included, and that is a recorded deviation from the plan (section 2 puts PNG encoding on conversion
///         reads only; cut-2 review finding 7). No codec is decoded: the <c>.ztx</c> indices, the palette and the 0x0RGB
///         words of the sky and of every placed record's skin 0 (its displayed texels, keyed: the mesh reader's rule) are
///         read as the integers they are stored as, and each PNG is an unfiltered deflate of them (for a 0x0RGB skin,
///         after a pass that lists its distinct texels). The
///         payloads stay because Shared's GLB planner
///         (<c>ModelGltfImages.PlanCore</c> at 2e7af70) plans an image only from a PNG, DDS or TGA representation, so an
///         inspection read without them would make <c>mesh info</c>'s writer plans report every image unsupported,
///         a census that conversion contradicts.
///     </para>
///     <para>
///         The export light (LIT-EXPORT design 2026-11-11, stage 1): this reader's document already is the game's static
///         light (each triangle through its <c>.zlu</c> row at zero view distance), so <c>--light game</c> and a read
///         without <see cref="ClassicExportLight.AppOption" /> are the same read. <c>--light none</c>
///         (<see cref="ClassicExportLightMode.None" />) asks for the unlit export: the terrain draws each texture's base
///         image (its indices through the zone's <c>.pal</c>, a file 6r51.app never opens) and no light-row variant is
///         built (<see cref="UnlitTerrain" />). The world view's
///         <see cref="ReadGeometry(ModelSourceItem, ModelReadContext, ShadowkeyZoneLightRequest, CancellationToken)" />
///         does not read the option.
///     </para>
/// </remarks>
public sealed class ShadowkeyZoneModelReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <summary>The largest <c>.zmp</c> the reader loads (Assumed; the largest retail file is 48,524 bytes).</summary>
    public const int MaximumSourceBytes = ShadowkeyModelFormatMetadata.MaximumZoneBytes;

    /// <inheritdoc />
    public string FormatId => ShadowkeyModelFormatMetadata.ZoneFormatId;

    /// <inheritdoc />
    public bool SupportsInspectionWithoutPixelDecoding => true;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => ShadowkeyModelFormatMetadata.Zone;

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        return ShadowkeyZoneModelProbe.Probe(candidate);
    }

    /// <inheritdoc />
    public ModelReadResult Read(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        if (item.Reference != context.Item.Reference || !ReferenceEquals(item.Source, context.Item.Source))
        {
            throw new ArgumentException("The reader and context must borrow the same source occurrence.", nameof(item));
        }

        cancellationToken.ThrowIfCancellationRequested();
        ShadowkeyModelUnits.RequireShadowkey(context.AppOptions);
        // The export light choice (LIT-EXPORT stage 1): game, or no option, is the read as it was; none is the unlit
        // export. Any other value throws here, before the zone is read.
        var unlit = ClassicExportLight.ModeOf(context.AppOptions) == ClassicExportLightMode.None;
        if (item.Length > MaximumSourceBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The .zmp declares {item.Length} bytes, more than the reader's {MaximumSourceBytes}-byte budget."));
        }

        var zmp = ShadowkeyMeshModelReader.ReadBytes(context.Input, MaximumSourceBytes, cancellationToken);
        var zone = ShadowkeyZoneSet.Read(item, context, zmp, true, cancellationToken);
        var placements = zone.Resolve();
        var states = zone.ResolveStates(placements);
        var terrain = ShadowkeyZoneTerrain.Build(zone, cancellationToken);
        IReadOnlyList<int>? unlitTextures = null;
        if (unlit)
        {
            (terrain, unlitTextures) = UnlitTerrain(terrain, cancellationToken);
        }

        var sky = Sky(zone, context.NativeDetail, cancellationToken);
        var composition = ShadowkeyZoneComposition.Compose(zone, placements, states, terrain.Document, sky.Document,
            cancellationToken);
        var composed = composition.Document;
        var terrainOffset = composition.Placements[0].NodeOffset;

        var name = zone.Map.ZoneName.Length > 0 ? zone.Map.ZoneName : zone.Stem;
        var diagnostics = composed.Diagnostics
            .Concat(Diagnostics(zone, placements, sky.Mesh, terrain.Census, unlitExport: unlit))
            .Concat(ScriptDiagnostics(zone, placements, states)).ToList();
        var zoneRows = ShadowkeyModelNativeState.Zone(zone, placements, states, context.NativeDetail, terrain,
            terrainOffset);
        var native = composed.NativeStates.Concat(unlitTextures is null
            ? zoneRows
            : UnlitTerrainRows(zoneRows, unlitTextures));
        var layerSets = composed.LayerSets.Concat(ShadowkeyZoneTerrain.LayerSets(terrain, terrainOffset,
            cancellationToken)).Concat(ShadowkeyZoneComposition.HiddenLayerSets(composed, placements, states,
            cancellationToken));
        var document = new ModelDocument(FormatId, name, composed.Scenes, composed.Nodes, composed.Meshes,
            composed.Materials, composed.Images, composed.Samplers, composed.Animations, composed.DefaultSceneIndex,
            item.Reference.ToString(), composed.ExtrasJson, composed.Skins, diagnostics, ShadowkeyModelUnits.Units,
            ShadowkeyModelUnits.ZoneBasis, native, layerSets, composed.Palettes)
        {
            SourceProvenance = new SceneSourceProvenance(item.Reference.Path, zone.ZmpSha256),
            ReflectedFaces = composed.ReflectedFaces
        };
        var coverage = ShadowkeyModelCoverage.Zone(item.Reference, zone.TextureBytes.Count, placements,
            zone.Sta is not null,
            ShadowkeyModelCoverage.HasUnplacedPrototypes(zone.Map, zone.Prototypes.Count),
            zone.Surfaces.Any(static surface => surface.ScrollsU || surface.ScrollsV), LoadedScripts(states),
            cancellationToken);
        return new ModelReadResult(document, coverage);
    }

    /// <summary>
    ///     The world view's zone instance (<c>ShadowkeyWorldSource</c>): the same zone set, terrain and sky as
    ///     <see cref="Read" />, composed with no placement (<see cref="ShadowkeyZoneComposition.ComposeGeometry" />), the
    ///     zone's own native rows (the placements' rows as stored) and the terrain's layer sets. No script is read (review
    ///     D-10): the world source resolves each row's state itself and places it as its own instance.
    /// </summary>
    internal static ModelDocument ReadGeometry(ModelSourceItem item, ModelReadContext context,
        CancellationToken cancellationToken)
    {
        return ReadGeometry(item, context, null, cancellationToken).Document;
    }

    /// <summary>
    ///     The world view's zone instance as <see cref="ReadGeometry(ModelSourceItem, ModelReadContext, CancellationToken)" />
    ///     reads it, its terrain drawn by the palette light program <paramref name="light" /> asks for (palette light
    ///     adoption 7.3, <see cref="ShadowkeyZonePaletteLight" />). The composed document is checked against Shared's rules
    ///     (<see cref="ScenePaletteLightValidation.CheckDocument" />) before the environment is returned; a document that
    ///     fails them is read again with the light-row variants, and its terrain row names the problems
    ///     (<see cref="ShadowkeyZoneTerrainResult.PaletteLightRefusal" />). A null request reads the variants.
    /// </summary>
    internal static ShadowkeyZoneGeometry ReadGeometry(ModelSourceItem item, ModelReadContext context,
        ShadowkeyZoneLightRequest? light, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();
        ShadowkeyModelUnits.RequireShadowkey(context.AppOptions);
        if (item.Length > MaximumSourceBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The .zmp declares {item.Length} bytes, more than the reader's {MaximumSourceBytes}-byte budget."));
        }

        var zmp = ShadowkeyMeshModelReader.ReadBytes(context.Input, MaximumSourceBytes, cancellationToken);
        var zone = ShadowkeyZoneSet.Read(item, context, zmp, false, cancellationToken);
        var placements = zone.Resolve();
        var sky = Sky(zone, context.NativeDetail, cancellationToken);
        var terrain = ShadowkeyZoneTerrain.Build(zone, light, cancellationToken);
        var document = Geometry(item, context, zone, placements, terrain, sky, cancellationToken);
        if (terrain.PaletteLight is not { } lit)
        {
            return new ShadowkeyZoneGeometry(document, null);
        }

        var environment = lit.Environment;
        var problems = ScenePaletteLightValidation.CheckDocument(document,
            id => string.Equals(id, environment.Id, StringComparison.Ordinal) ? environment : null);
        if (problems.Count == 0)
        {
            return new ShadowkeyZoneGeometry(document, environment);
        }

        var unlit = ShadowkeyZoneTerrain.Build(zone, null, cancellationToken) with
        {
            PaletteLightRefusal = string.Join(" ", problems)
        };
        return new ShadowkeyZoneGeometry(Geometry(item, context, zone, placements, unlit, sky, cancellationToken),
            null);
    }

    /// <summary>Composes the world view's zone document from its built terrain and sky (the lit geometry read above).</summary>
    private static ModelDocument Geometry(ModelSourceItem item, ModelReadContext context, ShadowkeyZoneSet zone,
        IReadOnlyList<ShadowkeyZonePlacement> placements, ShadowkeyZoneTerrainResult terrain,
        (ModelDocument Document, ShadowkeyMesh Mesh) sky, CancellationToken cancellationToken)
    {
        var composition = ShadowkeyZoneComposition.ComposeGeometry(zone, terrain.Document, sky.Document,
            cancellationToken);
        var composed = composition.Document;
        var terrainOffset = composition.Placements[0].NodeOffset;
        var name = zone.Map.ZoneName.Length > 0 ? zone.Map.ZoneName : zone.Stem;
        var diagnostics = composed.Diagnostics
            .Concat(Diagnostics(zone, [], sky.Mesh, terrain.Census, terrain.PaletteLight)).ToList();
        var native = composed.NativeStates.Concat(ShadowkeyModelNativeState.Zone(zone, placements, null,
            context.NativeDetail, terrain, terrainOffset));
        var layerSets = composed.LayerSets.Concat(ShadowkeyZoneTerrain.LayerSets(terrain, terrainOffset,
            cancellationToken));
        return new ModelDocument(ShadowkeyModelFormatMetadata.ZoneFormatId, name, composed.Scenes, composed.Nodes,
            composed.Meshes, composed.Materials, composed.Images, composed.Samplers, composed.Animations,
            composed.DefaultSceneIndex, item.Reference.ToString(), composed.ExtrasJson, composed.Skins, diagnostics,
            ShadowkeyModelUnits.Units, ShadowkeyModelUnits.ZoneBasis, native, layerSets, composed.Palettes)
        {
            SourceProvenance = new SceneSourceProvenance(item.Reference.Path, zone.ZmpSha256),
            ReflectedFaces = composed.ReflectedFaces
        };
    }

    /// <summary>
    ///     The terrain of an unlit export (<c>--light none</c>, LIT-EXPORT stage 1) from the light-row build
    ///     (<see cref="ShadowkeyZoneTerrain.Build(ShadowkeyZoneSet, CancellationToken)" />): the same nodes, meshes,
    ///     primitives, vertices and triangles, each primitive bound to one material per drawn texture instead of its
    ///     (texture, row) variant; the base images alone (the variants are dropped); the sampler, palette, units and basis
    ///     as built.
    /// </summary>
    /// <remarks>
    ///     Material i, named as its base image (<c>&lt;stem&gt;.ztxNN</c>), opaque, unlit and single-sided like the variant
    ///     materials, binds base image <c>Textures[i]</c> with the build's one sampler (Repeat, Nearest); the textures are
    ///     in the variants' first-use order, so the first texture a triangle draws is material 0. The primitives keep their
    ///     names (<c>kind/ztxNN/rRR</c>), which still state the row each triangle's light would take. The census is the
    ///     build's: it counts the variants the light would have made.
    /// </remarks>
    /// <param name="terrain">The light-row build.</param>
    /// <param name="cancellationToken">Cancels the rebuild.</param>
    /// <returns>The unlit terrain and the texture each of its materials draws, in material order.</returns>
    /// <exception cref="InvalidOperationException">The build is a palette light build (it has no variant to replace).</exception>
    internal static (ShadowkeyZoneTerrainResult Terrain, IReadOnlyList<int> Textures) UnlitTerrain(
        ShadowkeyZoneTerrainResult terrain, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        if (terrain.PaletteLight is not null)
        {
            throw new InvalidOperationException("An unlit export replaces the light-row variants; a palette light build has none.");
        }

        var source = terrain.Document;
        var variants = terrain.Census.Variants;
        var textures = new List<int>();
        var materialOfTexture = new Dictionary<int, int>();
        var materialOfVariant = new int[variants.Count];
        for (var i = 0; i < variants.Count; i++)
        {
            var texture = variants[i].Texture;
            if (!materialOfTexture.TryGetValue(texture, out var material))
            {
                material = textures.Count;
                materialOfTexture.Add(texture, material);
                textures.Add(texture);
            }

            materialOfVariant[i] = material;
        }

        var materials = textures.Select(texture => new SceneMaterial(source.Images[texture].Name, Vector4.One,
            new SceneTextureBinding(texture, 0), SceneAlphaMode.Opaque, 0.5f, doubleSided: false, unlit: true)).ToList();
        var meshes = new List<SceneMesh>(source.Meshes.Count);
        foreach (var mesh in source.Meshes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            meshes.Add(new SceneMesh(mesh.Name, mesh.Primitives.Select(primitive => primitive.MaterialIndex is { } variant
                ? primitive.WithMaterialIndex(materialOfVariant[variant])
                : primitive).ToList(), mesh.ExtrasJson, mesh.MorphWeights));
        }

        var document = new ModelDocument(source.SourceFormat, source.Name, source.Scenes, source.Nodes, meshes,
            materials, source.Images.Take(terrain.BaseImageCount).ToList(), source.Samplers, source.Animations,
            source.DefaultSceneIndex, source.SourceIdentity, source.ExtrasJson, source.Skins, source.Diagnostics,
            source.Units, source.SourceBasis, source.NativeStates, source.LayerSets, source.Palettes, source.Cameras)
        {
            SourceProvenance = source.SourceProvenance,
            ReflectedFaces = source.ReflectedFaces
        };
        return (terrain with { Document = document }, textures.AsReadOnly());
    }

    /// <summary>
    ///     The zone rows of an unlit export: the terrain row (<see cref="ShadowkeyModelNativeState.ZoneTerrainKind" />)
    ///     without its variant list, which names images and materials the unlit document does not hold, and with an
    ///     <c>unlitExport</c> object (the reason, and the texture each terrain material draws, in material order); every
    ///     other row as it was.
    /// </summary>
    internal static IReadOnlyList<SceneNativeState> UnlitTerrainRows(IEnumerable<SceneNativeState> rows,
        IReadOnlyList<int> textures)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(textures);
        var result = new List<SceneNativeState>();
        foreach (var row in rows)
        {
            if (!string.Equals(row.Kind, ShadowkeyModelNativeState.ZoneTerrainKind, StringComparison.Ordinal))
            {
                result.Add(row);
                continue;
            }

            var facts = JsonNode.Parse(row.PayloadJson)!.AsObject();
            facts.Remove("variantFields");
            facts.Remove("variants");
            facts["unlitExport"] = new JsonObject
            {
                ["reason"] = ClassicExportLight.UnlitExportReason,
                ["textures"] = new JsonArray(textures.Select(static texture => (JsonNode?)JsonValue.Create(texture))
                    .ToArray()),
                ["note"] = "material i of the terrain draws .ztx texture textures[i] through the zone's .pal (its base " +
                           "image, terrain image textures[i]); no (texture, row) variant is built, so the game's .zlu " +
                           "rows are not drawn; the primitive names keep the row each triangle's light would take"
            };
            result.Add(new SceneNativeState(row.Target, row.Kind, row.Version, facts.ToJsonString(),
                row.SourceLocation, row.HasRawContent ? (ReadOnlyMemory<byte>?)row.CopyRawContent() : null));
        }

        return result.AsReadOnly();
    }

    /// <summary>The distinct normalized paths of the scripts the created rows load, ordinal order.</summary>
    internal static IReadOnlyList<string> LoadedScripts(IReadOnlyList<ShadowkeyPlacementState> states)
    {
        ArgumentNullException.ThrowIfNull(states);
        return states.Where(static state => state.ScriptStatus == ShadowkeyScriptStatus.Loaded)
            .Select(static state => state.ScriptPath!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .ToList().AsReadOnly();
    }

    /// <summary>
    ///     The diagnostics of the rows' script state (docs/formats/shadowkey-6r51-script-state-20261028.md), each code at
    ///     most once.
    /// </summary>
    internal static IReadOnlyList<SceneDiagnostic> ScriptDiagnostics(ShadowkeyZoneSet zone,
        IReadOnlyList<ShadowkeyZonePlacement> placements, IReadOnlyList<ShadowkeyPlacementState> states)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(placements);
        ArgumentNullException.ThrowIfNull(states);
        var culture = CultureInfo.InvariantCulture;
        var diagnostics = new List<SceneDiagnostic>();
        var composed = Enumerable.Range(0, Math.Min(placements.Count, states.Count))
            .Where(i => placements[i].IsComposed && states[i].Slot is not null).Select(i => states[i]).ToList();
        var multiSkin = composed.Where(state => zone.Pack.GetMesh(state.Slot!.Value)!.Textures.Skins.Count > 1).ToList();
        if (multiSkin.Count > 0)
        {
            var skinned = composed.Count(static state => state.Init?.Skin is not null);
            var unset = multiSkin.Count(static state => state.Init?.Skin is null);
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.PlacedSkinScripted,
                string.Create(culture,
                    $"{skinned} placements show the skin their Init's SetSkin sets (0-based, the drawer's +0xCA, entity " +
                    $"case 46 0x1006374C); {unset} placements of multi-skin slots set none and show skin 0, the assumed " +
                    $"creation value (+0xCA at creation is not read)")));
        }

        var unknownScale = composed.Count(static state => state.Init?.ScaleExpression is not null);
        if (unknownScale > 0)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.ScriptScaleUnknown,
                string.Create(culture,
                    $"{unknownScale} placements' Init sets a scale that is not a literal (SetScale(Random(...))); the " +
                    $"game's random scale is not known, so the .ent scale is drawn")));
        }

        var absent = states.Count(static state => state.ScriptStatus == ShadowkeyScriptStatus.Absent);
        if (absent > 0)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.ScriptAbsent,
                string.Create(culture, $"{absent} created rows: {ShadowkeyScriptFiles.AbsentNote}"),
                SceneDiagnosticSeverity.Information));
        }

        var loaded = LoadedScripts(states);
        var tolerated = loaded.Where(path => zone.Scripts[path].IsTolerated).ToList();
        if (tolerated.Count > 0)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.ScriptTolerated,
                "scripts " + string.Join(", ", tolerated) + " are malformed (a missing ']' or '}' or a body that runs to " +
                "the end of the file) and are read to the end of the file", SceneDiagnosticSeverity.Information));
        }

        var unparsed = states.Where(static state => state.ScriptStatus == ShadowkeyScriptStatus.Unparsed)
            .Select(static state => state.ScriptPath!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .ToList();
        if (unparsed.Count > 0)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.ScriptUnparsed,
                "scripts " + string.Join(", ", unparsed.Select(path =>
                    path + " (" + (zone.Scripts.TryGetValue(path, out var script) ? script.Refusal : null) + ")")) +
                " yield no method; their rows keep the .ent state"));
        }

        var hidden = composed.Count(static state => state.Hidden);
        if (hidden > 0)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.HiddenAtLoad,
                string.Create(culture,
                    $"{hidden} placements' Init calls ShowEntity(false) (entity case 14, vtable +0x58 0x100A2148 sets bit " +
                    $"0 of +0x60, which the entity draw skips at 0x10065008: read in the staging run, one reader, not " +
                    $"independently verified); they sit in the layer set " +
                    $"{ShadowkeyZoneComposition.HiddenLayerSetId}, off by default"),
                SceneDiagnosticSeverity.Information));
        }

        return diagnostics;
    }

    /// <summary>
    ///     The zone's sky: the <c>.zsk</c> payload as a mesh record in the Sky shape, with its parse. Every location it
    ///     states indexes the inflated payload, so its element names the file: <c>inflated:&lt;stem&gt;.zsk:record</c>,
    ///     <c>...:positions</c>, <c>...:sequences</c>, <c>...:skin:0</c> (cut-2 review finding 6; the terrain's are
    ///     <c>inflated:&lt;stem&gt;.&lt;ext&gt;</c>, <see cref="ShadowkeyZoneSet.InflatedLocation" />). Its image is the
    ///     window the game's sky drawer shows, so <c>...:skin:0</c> locates <see cref="ShadowkeyMesh.SkyTexelBlock" />
    ///     (<see cref="ShadowkeyMesh.SkyTexels" />).
    /// </summary>
    /// <exception cref="InvalidDataException">The payload does not parse, or is too short to hold the sky window.</exception>
    internal static (ModelDocument Document, ShadowkeyMesh Mesh) Sky(ShadowkeyZoneSet zone, ModelNativeDetail detail,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var payload = zone.Inflated(".zsk");
        var name = zone.Stem + ".zsk";
        var mesh = ShadowkeyMesh.Parse(payload, name, ShadowkeyMesh.DetectTextureHeader(payload, name));
        var reference = zone.Reference(name);
        var source = new ShadowkeyMeshDocumentSource(zone.Stem + " sky", name, null, reference?.SourceId, reference, 0,
            SkyElementPrefix(zone.Stem));
        return (ShadowkeyMeshDocumentBuilder.Build(mesh, payload, ShadowkeyMeshDocumentShape.Sky, source, detail,
            cancellationToken), mesh);
    }

    /// <summary>The element prefix of every sky location: <c>inflated:&lt;stem&gt;.zsk:</c>.</summary>
    internal static string SkyElementPrefix(string stem)
    {
        ArgumentNullException.ThrowIfNull(stem);
        return "inflated:" + stem + ".zsk:";
    }

    /// <summary>
    ///     The zone's own diagnostics (plan section 4.6), each code at most once; a terrain drawn by a palette light program
    ///     (<paramref name="paletteLight" />) states that program's stand-ins instead of the light-row variants', and an
    ///     unlit export's terrain (<paramref name="unlitExport" />, <see cref="UnlitTerrain" />) states that it draws no light.
    /// </summary>
    internal static IReadOnlyList<SceneDiagnostic> Diagnostics(ShadowkeyZoneSet zone,
        IReadOnlyList<ShadowkeyZonePlacement> placements, ShadowkeyMesh sky, ShadowkeyZoneTerrainCensus terrain,
        ShadowkeyZonePaletteLightResult? paletteLight = null, bool unlitExport = false)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(placements);
        ArgumentNullException.ThrowIfNull(sky);
        ArgumentNullException.ThrowIfNull(terrain);
        var culture = CultureInfo.InvariantCulture;
        var diagnostics = new List<SceneDiagnostic>
        {
            ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.StaticFaceSelection,
                "the terrain is the static union of the faces 6r51.app picks per view: every floor, ceiling underside, " +
                "ceiling top and wall, each single-sided, so back-face culling makes the game's eye-height and " +
                "camera-side choice for flat faces (a sloped face straddling its reference differs); interior cells " +
                "only (the caster never lists a border cell); every interior blocked cell's top and walls drawn (the " +
                "game lists blocked cells near the camera or with flag 0x08 only); the ceiling tops of open cells sit in " +
                "the layer sets shadowkey.zone.roofs and shadowkey.zone.sky-lids, on by default, so an eye above a " +
                "cell's ceiling sees its top as a ground-textured cap")
        };
        if (paletteLight is { Program: ShadowkeyZoneLightProgram.VertexLight })
        {
            // What is drawn under its own code; view-terms-not-drawn keeps only what is not drawn.
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyZonePaletteLight.DrawnDiagnostic,
                "the terrain draws 6r51.app's vertex light through Shared's palette light program " +
                "(" + ShadowkeyZonePaletteLight.RuleId + "): the stored cell light, minus half the view depth, plus the " +
                "player light by Chebyshev cell distance (camera +0x228 in its default state, Assumed), clamped once to " +
                "[0x400, 0x3F00], the .zlu row (L >> 8) + k and the .zfg fog per pixel; rows inside a triangle are " +
                "interpolated per pixel, where the game draws a span whose end lights differ by at most 0x800 at one " +
                "row (Emulated)",
                SceneDiagnosticSeverity.Information));
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.ViewTermsNotDrawn,
                "the terrain draws the depth falloff, the player light and the .zfg fog (" +
                ShadowkeyZonePaletteLight.DrawnDiagnostic + "); not drawn: the texel mask by depth, the far " +
                "rasterizers' affine spans, the placed meshes' light and fog, entity flicker, the full-bright and " +
                "quarter-light states and the .sur scroll (4/256 tile per rendered frame)"));
            return Placed(diagnostics, zone, placements, sky, terrain);
        }

        if (unlitExport)
        {
            // The unlit export (--light none, LIT-EXPORT stage 1): no row is drawn, so neither the per-triangle row nor
            // the zero-view-distance statement applies; the not-applied light row itself is the workflow's.
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.ViewTermsNotDrawn,
                string.Create(culture,
                    $"the terrain is the unlit export ({ClassicExportLight.UnlitExportReason}): each triangle shows its " +
                    $"texture's base image, the indices through the zone's .pal, which 6r51.app never opens (it draws " +
                    $"every texel through a .zlu row); not drawn: the stored cell light and the light-row offset k, the " +
                    $"depth falloff, the player light, the .zfg fog, the texel mask by depth, the far rasterizers' affine " +
                    $"spans, entity flicker, the full-bright and quarter-light states and the .sur scroll; " +
                    $"{terrain.Variants.Count} (texture, row) variants are not built")));
            return Placed(diagnostics, zone, placements, sky, terrain);
        }

        if (paletteLight is { Program: ShadowkeyZoneLightProgram.TriangleRow })
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.LightPerTriangle,
                "each triangle is drawn at one .zlu row, its centroid light's, by a Constant palette light program " +
                "(" + ShadowkeyZonePaletteLight.RuleId + ", the October 26 stand-in); the game draws a scanline span at " +
                "one row (L_left + L_right) >> 9 when its end lights differ by at most 0x800 and steps the row per pixel " +
                "otherwise, so its rows follow the view"));
        }
        else if (terrain.KeptTriangles > 0)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.LightPerTriangle,
                string.Create(culture,
                    $"each triangle is drawn at one .zlu row, its centroid light's, through {terrain.Variants.Count} " +
                    $"(texture, row) variant images; the game draws a scanline span at one row (L_left + L_right) >> 9 " +
                    $"when its end lights differ by at most 0x800 and steps the row per pixel otherwise, so its rows " +
                    $"follow the view; against a per-pixel Gouraud model the mean error over the 21 retail zones is " +
                    $"0.64 to 3.21 of 255 per channel. An indexed light-table material in Shared would let the row vary " +
                    $"inside a triangle")));
        }

        diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.ViewTermsNotDrawn,
            "drawn at zero view distance: the game's light falls one row per two tiles of view depth and its .zfg fog " +
            "rises 4/3 of a level per tile (15 from 11.25 tiles), and neither is drawn; nor the texel mask by depth, " +
            "the far rasterizers' affine spans, the player light, entity flicker, the full-bright and quarter-light " +
            "states and the .sur scroll (4/256 tile per rendered frame)"));
        return Placed(diagnostics, zone, placements, sky, terrain);
    }

    /// <summary>The diagnostics after the light: the folds, the placed composite and the sky (see <see cref="Diagnostics" />).</summary>
    private static IReadOnlyList<SceneDiagnostic> Placed(List<SceneDiagnostic> diagnostics, ShadowkeyZoneSet zone,
        IReadOnlyList<ShadowkeyZonePlacement> placements, ShadowkeyMesh sky, ShadowkeyZoneTerrainCensus terrain)
    {
        var culture = CultureInfo.InvariantCulture;
        if (terrain.Degenerate + terrain.InvertedDropped + terrain.InvertedKeptTotal > 0)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.FoldedTriangles,
                string.Create(culture,
                    $"{terrain.InvertedDropped} triangles wound against their face's front are dropped (the game culls " +
                    $"them from every side it draws the face from), {terrain.InvertedKeptTotal} are kept as stored (the " +
                    $"walls of a see-through cell, flag 0x08, and floors drawn from below, flag 0x04) and " +
                    $"{terrain.Degenerate} zero-area triangles are dropped; {terrain.EdgeOn} triangles edge-on to their " +
                    $"face's front axis are kept")));
        }

        // The placed composite (6r51.app, read 2026-10-27; docs/formats/shadowkey-6r51-entity-composite-20261027.md).
        var resolved = placements.Where(static placement => placement.IsComposed).ToList();
        if (resolved.Count > 0)
        {
            var tilted = resolved.Count(static placement =>
                unchecked((short)placement.Entity.Angle0) != 0 || unchecked((short)placement.Entity.Angle1) != 0);
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.PlacementComposite,
                string.Create(culture,
                    $"{resolved.Count} placements drawn as 6r51.app's mesh drawer composes them (0x10056EB0): " +
                    $"E = Ry(Angle2 + 0x8000) Rx(Angle0) Rz(-Angle1) (0x10073A70) on the record mirrored in x, " +
                    $"translation (x, y, z - 64) (0x10057190); {tilted} carry Angle0 or Angle1; rotations are exact " +
                    $"sines rounded once to float32, not the game's 8.8 sine table and its truncated products; the entity " +
                    $"flags +0x86 that drop angles are taken as clear (Inferred: never set at load); no placement is " +
                    $"settled (the mob floor clamp runs only while a mob moves, Read)"),
                SceneDiagnosticSeverity.Information));
        }

        var cameraStarts = placements.Count(static placement => placement.IsCameraStart);
        if (cameraStarts > 0)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.CameraStartRows,
                string.Create(culture,
                    $"{cameraStarts} rows with entity id 1 are the camera start InitLevel reads (0x10025C64), not " +
                    $"entities; they are not composed and stay in bmt.shadowkey.zone.placements"),
                SceneDiagnosticSeverity.Information));
        }

        var uncreated = placements.Count(static placement => !placement.IsCreated && !placement.IsCameraStart);
        if (uncreated > 0)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.UncreatedRows,
                string.Create(culture,
                    $"{uncreated} rows have an entity id below 1 read signed; InitLevel creates nothing for them " +
                    $"(0x10025C64), so they are not composed and stay in bmt.shadowkey.zone.placements"),
                SceneDiagnosticSeverity.Information));
        }

        var reflected = resolved.Count(static placement => unchecked((short)placement.Entity.RawScale) < 0);
        if (reflected > 0)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.ReflectedPlacements,
                string.Create(culture,
                    $"{reflected} placements carry an 8.8 scale with bit 15 set; the drawer reads +0x5E signed " +
                    $"(0x10057284), so they are drawn reflected, as the game draws them; a presenter's culling of a " +
                    $"reflected node is not checked against the game's screen-winding cull")));
        }

        var animated = resolved.Count(placement => zone.Pack.GetMesh(placement.Slot!.Value)!.FrameCount > 1);
        if (animated > 0)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.StaticPlacements,
                string.Create(culture,
                    $"{animated} placements resolve to animated records and are shown before the first tick: at the " +
                    $"frame an Init PlayAnimation sets (its sequence's start, entity case 47 0x100637B8), else frame 0 " +
                    $"(the creation frame +0x70 is not read); PlayAnimationOffset and SetIdleAnimation play only from " +
                    $"the first tick (0x1006598C) and are not run; their clips are in the records' own documents")));
        }

        if (sky.TextureHeader == ShadowkeyTextureHeader.Uncounted)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.SkyTextureHeader,
                "the sky payload's texture header has no skin count (width and height only, one skin); read as the " +
                "uncounted variant, as all 9 interior skies are. The sky drawer ignores the header and shows its fixed " +
                "256 x 256 window, which on this variant is the stored texels two words later"));
        }

        var reversed = resolved.Select(static placement => placement.Slot!.Value).Distinct()
            .Where(slot => ShadowkeyMeshModelGeometry.Winding(zone.Pack.GetMesh(slot)!).IsReversed).Order().ToList();
        if (reversed.Count > 0)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.PlacedReversedWinding,
                "placed slots " + string.Join(", ", reversed.Select(slot => slot.ToString(culture))) +
                " are closed surfaces wound clockwise seen from outside as stored; 6r51.app draws their insides " +
                "(its unconditional screen-winding cull, 0x100566D0), and so does the zone",
                SceneDiagnosticSeverity.Information));
        }

        var tall = resolved.Select(static placement => placement.Slot!.Value).Distinct()
            .Where(slot => zone.Pack.GetMesh(slot)!.Textures is { } textures && textures.Height > textures.Width)
            .Order().ToList();
        if (tall.Count > 0)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.PlacedRowsNeverShown,
                "placed slots " + string.Join(", ", tall.Select(slot => slot.ToString(culture))) +
                " have skins taller than wide; each shows its first width rows, as 6r51.app's rasterizers mask v with " +
                "the width's mask (0x1005116C)",
                SceneDiagnosticSeverity.Information));
        }

        var unresolved = placements.Count(static placement => placement.IsCreated && !placement.IsResolved);
        if (unresolved > 0)
        {
            diagnostics.Add(ShadowkeyModelDiagnostics.Create(ShadowkeyModelDiagnostics.PlacementUnresolved,
                string.Create(culture,
                    $"{unresolved} placements resolve to no resident mesh and are kept in bmt.shadowkey.zone.placements only")));
        }

        return diagnostics;
    }
}
