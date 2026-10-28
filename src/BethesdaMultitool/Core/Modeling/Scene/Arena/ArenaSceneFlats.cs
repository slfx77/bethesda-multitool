using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     Draws an Arena scene's flats (slice B11): one camera-plane billboard node per flat the game draws, placed, sized,
///     anchored and faced by the rules read from ACD.EXE (<see cref="ArenaFlatRules" />), the entity markers and FLOR
///     deletions kept as marker rows, in the document frame of <see cref="ArenaSceneUnits" />.
/// </summary>
/// <remarks>
///     <para>
///         Per level (<see cref="Place" />): the declarations of <see cref="ArenaFlatRules.Declarations" /> over the level's
///         planes with the ITEM table of its .INF (<see cref="ArenaFlatItems" />), the .INF the voxel faces resolve through
///         (for an exterior, the climate and weather .INF: <see cref="ArenaFlatRules.VariantRule" />). A drawn flat is the
///         @FLATS entry of its index; its image comes from <see cref="ArenaSceneFlatSprites" />.
///     </para>
///     <para>
///         The node stands at the flat's anchor (<see cref="ArenaFlatRules.NativeAnchor" /> mapped by
///         <see cref="ArenaSceneUnits.FromNative" />): the voxel's centre, at the height the flat stands on less its Y
///         byte. Its mesh is a quad built from that bottom-centre anchor, w x s by h x s native units
///         (<see cref="ArenaFlatRules.Scale" />), standing up +Y, its readable side facing +Z, two triangles wound
///         counter-clockwise seen from +Z, normals flat; UVs run (0, 0) top-left to (1, 1) bottom-right, u along +X (the
///         camera's right), v down. One mesh per (material, size), shared by every flat that draws it.
///     </para>
///     <para>
///         Billboard (<see cref="Billboard" />): camera-plane aim locked about document +Y, the declaration the Battlespire
///         and Daggerfall flats carry (Shared has no legacy presentation mode for it, so the node carries the exact typed
///         billboard and no presentation: Shared's presentation workspace evaluates it, the GLB writer keeps the rest pose
///         (Degraded) with the declaration in its extras).
///     </para>
///     <para>
///         Material: the image through PAL.COL with index 0 transparent (masked at 0.5), sampled nearest and clamped to the
///         edge, double-sided, metallic 0, roughness 1; unlit for F bit 3 and for every flat of an exterior in the default
///         day, clear state (<see cref="ArenaFlatRules.ShadingRule" />), lit otherwise. The default state is day in clear
///         weather: a city exterior draws its night lamps 0x801D as flat 30 (<see cref="ArenaFlatRules.LampRule" />).
///     </para>
///     <para>
///         Lit reads (palette light adoption 7.2, <see cref="EnablePaletteLight" />): a flat whose sprite carries its
///         indexed PNG takes a programmed material instead (named after the sprite and <c>light</c>, <c>(unlit) light</c>
///         for F bit 3), bound to a legacy-PNG copy of its image (<see cref="PrepareLegacyImages" />, the copies follow the
///         sprite images) and given its program by <see cref="FinishPaletteLight" />: one row at the node's origin through
///         the flats' table, as ACD.EXE lights a flat at its anchor (0000:C832..C870). Every placement also records the
///         light it registers (<see cref="LightSources" />): a MAP1 0x80xx flat's S: light (S &lt;&lt; 8) and a city lamp's
///         0x380 (a stored 0x801D or 0x801E in a city exterior: 2294:02B4 swaps every 0x801E back to 0x801D at night and
///         lights it). The copies are charged to the flats' pixel budget (<see cref="ArenaSceneMemory.FlatWorkingAllowance" />,
///         less what the sprites' decodes charged); a copy that does not fit names why in <see cref="PaletteLightRefusal" />,
///         which reads the document again unlit.
///     </para>
/// </remarks>
internal sealed class ArenaSceneFlats
{
    /// <summary>The payload version of a <see cref="ArenaSceneNativeState.FlatsKind" /> row: 2, one row per level, flats drawn.</summary>
    public const int FlatsPayloadVersion = 2;

    /// <summary>The payload version of a markers or rules row.</summary>
    public const int PayloadVersion = 1;

    /// <summary>The columns of a drawn flat in a level's flats row.</summary>
    public static IReadOnlyList<string> FlatColumns { get; } =
    [
        "source", "column", "row", "word", "flat", "sprite", "node", "anchor", "width", "height", "scale", "f", "y",
        "s", "unlit", "dayLamp"
    ];

    /// <summary>The columns of a flat that draws nothing in a level's flats row.</summary>
    public static IReadOnlyList<string> UnresolvedColumns { get; } =
        ["source", "column", "row", "word", "flat", "sprite", "reason"];

    /// <summary>The columns of a marker in a level's markers row.</summary>
    public static IReadOnlyList<string> MarkerColumns { get; } =
        ["kind", "source", "column", "row", "word", "flat", "items", "sprite", "position"];

    private readonly CancellationToken _cancellationToken;
    private readonly ArenaSceneFlatCensus _census = new();
    private readonly int _materialBase;
    private readonly Dictionary<(int? Image, bool Unlit, string Name), int> _materialsByKey = [];
    private readonly Dictionary<int, List<int>> _materialsByImage = [];
    private readonly List<SceneMaterial> _materials = [];
    private readonly int _meshBase;
    private readonly Dictionary<(int Material, int Width, int Height), int> _meshesByKey = [];
    private readonly List<SceneMesh> _meshes = [];
    private readonly Dictionary<int, int> _placementsByImage = [];
    private readonly Dictionary<(string Inf, int Flat), Quirk> _quirks = [];
    private readonly int _samplerIndex;
    private readonly ArenaSceneFlatSprites _sprites;
    private readonly List<(string Name, string Reason)> _unresolved = [];
    private readonly List<(string Name, string Reason)> _untextured = [];
    private readonly int _imageBase;
    private readonly List<ArenaSceneLightSource> _lightSources = [];
    private readonly List<LitFlat> _pending = [];
    private readonly Dictionary<int, int> _legacyBySprite = [];
    private readonly List<SceneImage> _legacyImages = [];
    private readonly List<string> _legacyDigests = [];
    private long _legacyCharged;
    private bool _lit;

    /// <summary>Creates the flats of one scene read, appended after the voxel geometry's elements.</summary>
    /// <param name="context">The scene's read context (its purpose).</param>
    /// <param name="store">The scene's companion store.</param>
    /// <param name="codec">The pixel codec.</param>
    /// <param name="imageBase">The document index of the first flat image.</param>
    /// <param name="materialBase">The document index of the first flat material.</param>
    /// <param name="paletteBase">The document index of the flats' palette.</param>
    /// <param name="samplerIndex">The document index of the flats' sampler.</param>
    /// <param name="meshBase">The document index of the first flat mesh.</param>
    /// <param name="cancellationToken">Cancels resolution and placement.</param>
    public ArenaSceneFlats(ModelReadContext context, XnGineCompanionFiles store, IArenaSceneTextureCodec codec,
        int imageBase, int materialBase, int paletteBase, int samplerIndex, int meshBase,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(materialBase);
        ArgumentOutOfRangeException.ThrowIfNegative(samplerIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(meshBase);
        _sprites = new ArenaSceneFlatSprites(context, store, codec, imageBase, paletteBase, cancellationToken);
        _imageBase = imageBase;
        _materialBase = materialBase;
        _samplerIndex = samplerIndex;
        _meshBase = meshBase;
        _cancellationToken = cancellationToken;
    }

    /// <summary>The billboard every flat declares: camera-plane aim locked about document +Y.</summary>
    public static SceneBillboard Billboard { get; } = new(SceneBillboardAim.CameraPlane, Vector3.UnitY, true,
        Vector3.Zero, Vector3.Zero, null, Vector3.UnitZ, Vector3.UnitY, null, SceneBillboardAxisFrame.Document,
        facingProvenance: SceneValueProvenance.ReverseEngineered, facingEvidence: ArenaFlatRules.FacingRule);

    /// <summary>The sampler of every flat image: nearest, clamped to the edge (<see cref="ArenaFlatRules.TransparencyRule" />).</summary>
    public static SceneSampler Sampler { get; } = new(SceneTextureWrap.ClampToEdge, SceneTextureWrap.ClampToEdge,
        SceneTextureFilter.Nearest, SceneTextureFilter.Nearest);

    /// <summary>The quad's triangles, counter-clockwise seen from +Z.</summary>
    public static IReadOnlyList<int> QuadIndices { get; } = [0, 3, 2, 0, 2, 1];

    /// <summary>The flat images, in first-use order, then the legacy-PNG copies programmed flats bind.</summary>
    public IReadOnlyList<SceneImage> Images =>
        _legacyImages.Count == 0 ? _sprites.Images : [.. _sprites.Images, .. _legacyImages];

    /// <summary>The lights every placed flat registers, in plane order (see the type remarks).</summary>
    public IReadOnlyList<ArenaSceneLightSource> LightSources => _lightSources;

    /// <summary>Why a legacy-PNG copy did not fit the flats' pixel budget, or null (see the type remarks).</summary>
    public string? PaletteLightRefusal { get; private set; }

    /// <summary>The bytes charged for the legacy-PNG copies and their index images.</summary>
    public long LitLegacyBytes => _legacyCharged;

    /// <summary>The SHA-256 of every legacy PNG a programmed flat binds.</summary>
    public IReadOnlyList<string> LitImageDigests => _legacyDigests;

    /// <summary>The programmed flat materials per light group.</summary>
    public IReadOnlyDictionary<ArenaSceneLightGroup, int> LitCounts =>
        _pending.GroupBy(static flat => flat.Group).ToDictionary(static group => group.Key,
            static group => group.Count());

    /// <summary>Makes every later placement's flat take a programmed material where it can (see the type remarks).</summary>
    public void EnablePaletteLight()
    {
        _lit = true;
    }

    /// <summary>
    ///     Adds the legacy-PNG copy of every image a programmed flat binds, after the sprite images, once every level is
    ///     placed; call before <see cref="Images" /> is read for the document.
    /// </summary>
    /// <returns>The copies' SHA-256 (incomplete, with <see cref="PaletteLightRefusal" />, when one does not fit).</returns>
    public IReadOnlyList<string> PrepareLegacyImages()
    {
        // The sprites' decodes charged (16 + frames) bytes a texel and 4 KiB each (ArenaSceneFlatSprites); the copies take
        // what is left of the same budget.
        var spent = _sprites.Resolved.Where(static sprite => sprite.ImageIndex is not null)
            .Sum(static sprite => (long)sprite.Width * sprite.Height *
                (ArenaSceneFlatSprites.BytesPerPixelCharge + sprite.Frames) + 4096);
        foreach (var flat in _pending)
        {
            if (_legacyBySprite.ContainsKey(flat.SpriteImage))
            {
                continue;
            }

            var source = _sprites.Images[flat.SpriteImage - _imageBase];
            var standard = source.Source!.StandardPayload!;
            var charge = ArenaScenePaletteLight.LegacyCharge(standard);
            if (charge > ArenaSceneMemory.FlatWorkingAllowance - spent - _legacyCharged)
            {
                PaletteLightRefusal ??= string.Create(CultureInfo.InvariantCulture,
                    $"the palette light copy of {source.Name} ({charge} bytes with its index image) exceeds what is " +
                    $"left of the {ArenaSceneMemory.FlatWorkingAllowance}-byte flat budget");
                return _legacyDigests;
            }

            _legacyCharged += charge;
            var png = standard.Payload.CopyContent();
            _legacyImages.Add(new SceneImage(source.Name + " palette light", png));
            _legacyDigests.Add(Convert.ToHexStringLower(SHA256.HashData(png)));
            _legacyBySprite.Add(flat.SpriteImage, _legacyImages.Count - 1);
        }

        return _legacyDigests;
    }

    /// <summary>The decoded index image of every legacy PNG a programmed flat binds.</summary>
    /// <returns>The images.</returns>
    public IReadOnlyList<ScenePaletteIndexImage> LitIndexImages()
    {
        var images = new List<ScenePaletteIndexImage>(_legacyImages.Count);
        foreach (var image in _legacyImages)
        {
            images.Add(ScenePaletteIndexImage.Decode(image.LegacyContent));
        }

        return images;
    }

    /// <summary>Gives every programmed flat its program, after <see cref="PrepareLegacyImages" />.</summary>
    /// <param name="program">The program of a group, a base image digest and a transparent index.</param>
    /// <exception cref="InvalidOperationException">The legacy images were not prepared.</exception>
    public void FinishPaletteLight(Func<ArenaSceneLightGroup, string, int?, ScenePaletteLightProgram> program)
    {
        ArgumentNullException.ThrowIfNull(program);
        foreach (var flat in _pending)
        {
            if (!_legacyBySprite.TryGetValue(flat.SpriteImage, out var legacy))
            {
                throw new InvalidOperationException("The programmed flats' legacy images were not prepared.");
            }

            var image = _imageBase + _sprites.Images.Count + legacy;
            _materials[flat.Material] = ScenePaletteLightMaterials.Create(flat.Name,
                new SceneTextureBinding(image, _samplerIndex), program(flat.Group, _legacyDigests[legacy], 0),
                doubleSided: true);
        }
    }

    /// <summary>The flats' palette when any image binds it.</summary>
    public IReadOnlyList<ScenePalette> Palettes => _sprites.Palettes;

    /// <summary>The flat sampler when any image is bound, else none.</summary>
    public IReadOnlyList<SceneSampler> Samplers => _sprites.Images.Count == 0 ? [] : [Sampler];

    /// <summary>The flat materials, in first-use order.</summary>
    public IReadOnlyList<SceneMaterial> Materials => _materials;

    /// <summary>The flat meshes, in first-use order.</summary>
    public IReadOnlyList<SceneMesh> Meshes => _meshes;

    /// <summary>The document's flat census so far.</summary>
    public ArenaSceneFlatCensus Census => _census;

    /// <summary>
    ///     The quad of a flat in native units about its bottom-centre anchor (the node origin): top-left, top-right,
    ///     bottom-right, bottom-left, x within +-width / 2 and y from 0 to height; normals zero (flat shading derives them).
    /// </summary>
    /// <param name="width">The drawn width in native units (texels x scale).</param>
    /// <param name="height">The drawn height in native units.</param>
    /// <returns>The vertices.</returns>
    public static SceneVertex[] QuadVertices(int width, int height)
    {
        var half = width / 2f;
        var white = Vector4.One;
        return
        [
            new SceneVertex(new Vector3(-half, height, 0f), Vector3.Zero, white, new Vector2(0f, 0f)),
            new SceneVertex(new Vector3(half, height, 0f), Vector3.Zero, white, new Vector2(1f, 0f)),
            new SceneVertex(new Vector3(half, 0f, 0f), Vector3.Zero, white, new Vector2(1f, 1f)),
            new SceneVertex(new Vector3(-half, 0f, 0f), Vector3.Zero, white, new Vector2(0f, 1f))
        ];
    }

    /// <summary>Places the flats of one level (see the type remarks).</summary>
    /// <param name="level">The level.</param>
    /// <param name="inf">The .INF the level resolves through.</param>
    /// <param name="sceneIndex">The level's scene, which the level's rows target.</param>
    /// <param name="firstNodeIndex">The document index the level's first flat node takes.</param>
    /// <returns>The level's nodes, census and rows.</returns>
    public ArenaSceneFlatLevel Place(ArenaSceneLevel level, ArenaSceneInf inf, int sceneIndex, int firstNodeIndex)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(inf);
        var culture = CultureInfo.InvariantCulture;
        var items = ArenaFlatItems.FromInf(inf.Inf);
        var flats = inf.Inf?.Flats ?? [];
        var map2Chunk = level.MifLevel is { Map2.Length: > 0 };
        var exterior = ArenaFlatRules.IsExterior(level.Kind, map2Chunk);
        var cityLamps = ArenaFlatRules.SwapsLampsByDay(level.Kind, map2Chunk);
        var ceiling = ArenaFlatRules.CeilingHeight(inf.Textures.Ceiling.Height);
        var width = level.Planes.Width;
        var declarations = ArenaFlatRules.Declarations(level.Planes, items, level.Kind, map2Chunk, inf.Textures, null,
            _cancellationToken);
        var census = new ArenaSceneFlatCensus();
        var nodes = new List<SceneNode>();
        var drawn = new JsonArray();
        var unresolved = new JsonArray();
        var markers = new JsonArray();
        NoteQuirks(inf, declarations);
        foreach (var declaration in declarations)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            census.Declared++;
            if (declaration.Source == ArenaFlatSource.Map1 && (declaration.Word >> 8) != 0x80)
            {
                census.OtherHighBytes++;
            }

            var flat = declaration.FlatIndex < flats.Count ? flats[declaration.FlatIndex] : null;
            if (declaration.Role != ArenaFlatRole.Flat)
            {
                markers.Add((JsonNode)Marker(declaration, items, flat, width, census));
                continue;
            }

            RegisterLight(declaration, flat, cityLamps);

            if (flat is null)
            {
                var reason = inf.Inf is null
                    ? "the level's .INF is unavailable: " + inf.Reason
                    : string.Create(culture,
                        $"index {declaration.FlatIndex} is past the {flats.Count} @FLATS entries of {inf.RequestedName}");
                Unresolved(unresolved, declaration, null, reason, census);
                continue;
            }

            var sprite = _sprites.Resolve(flat);
            if (!sprite.IsDrawable)
            {
                Unresolved(unresolved, declaration, sprite.Name, sprite.Reason!, census);
                continue;
            }

            var node = Draw(declaration, flat, sprite, exterior, ceiling, width, firstNodeIndex + nodes.Count, census,
                drawn);
            nodes.Add(node);
        }

        _census.Add(census);
        var rows = new List<SceneNativeState>(2)
        {
            new(new SceneElementRef(SceneElementKind.Scene, sceneIndex), ArenaSceneNativeState.FlatsKind,
                FlatsPayloadVersion, new JsonObject
                {
                    ["level"] = level.Index,
                    ["label"] = level.Label,
                    ["inf"] = inf.RequestedName,
                    ["infNamed"] = !string.IsNullOrWhiteSpace(level.InfoName),
                    ["infResolved"] = inf.IsResolved,
                    ["flatEntries"] = flats.Count,
                    ["kind"] = level.Kind.ToString(),
                    ["map2Chunk"] = map2Chunk,
                    ["exterior"] = exterior,
                    ["state"] = exterior ? "day, clear weather (the default)" : "interior",
                    ["lampSwap"] = ArenaFlatRules.SwapsLampsByDay(level.Kind, map2Chunk),
                    ["ceiling"] = ceiling,
                    ["rules"] = ArenaSceneNativeState.FlatRulesKind,
                    ["counts"] = census.ToJson(),
                    ["columns"] = Columns(FlatColumns),
                    ["flats"] = drawn,
                    ["unresolvedColumns"] = Columns(UnresolvedColumns),
                    ["unresolved"] = unresolved
                }.ToJsonString())
        };
        if (markers.Count > 0)
        {
            rows.Add(new SceneNativeState(new SceneElementRef(SceneElementKind.Scene, sceneIndex),
                ArenaSceneNativeState.FlatMarkersKind, PayloadVersion, new JsonObject
                {
                    ["level"] = level.Index,
                    ["inf"] = inf.RequestedName,
                    ["rule"] = "placements the game never draws as flats: entities (MAP1 flats ITEM[32..81] names, " +
                               "25CA:0200), entity-hook words (bit 0x0200 in the file, 0000:CF96) and FLOR flats the " +
                               "level change deletes (low byte n in ITEM[32..95], 0000:47D7; v1.06 and v1.07, absent in " +
                               "v1.04); position is the voxel's floor centre in the document frame",
                    ["columns"] = Columns(MarkerColumns),
                    ["markers"] = markers
                }.ToJsonString()));
        }

        return new ArenaSceneFlatLevel(nodes, census, rows);
    }

    /// <summary>The document's flat rows beyond the per-level ones: the rules row and one row per sprite image.</summary>
    /// <returns>The rows (none when no level declares a flat).</returns>
    public IReadOnlyList<SceneNativeState> Rows()
    {
        if (_census.Declared == 0)
        {
            return [];
        }

        var rows = new List<SceneNativeState>
        {
            new(new SceneElementRef(SceneElementKind.Document), ArenaSceneNativeState.FlatRulesKind, PayloadVersion,
                new JsonObject
                {
                    ["evidence"] = "TestOutput/arena-flats-re-20261009/REPORT.md (investigator) and " +
                                   "TestOutput/arena-flats-re-20261009-verify/REPORT.md (independent verifier; binding " +
                                   "where they disagree), ACD.EXE v1.07, v1.06 and v1.04 instruction-identical",
                    ["declaration"] = ArenaFlatRules.DeclarationRule,
                    ["placement"] = ArenaFlatRules.PlacementRule,
                    ["size"] = ArenaFlatRules.SizeRule,
                    ["facing"] = ArenaFlatRules.FacingRule,
                    ["transparency"] = ArenaFlatRules.TransparencyRule,
                    ["animation"] = ArenaFlatRules.AnimationRule,
                    ["variants"] = ArenaFlatRules.VariantRule,
                    ["dayAndNight"] = ArenaFlatRules.LampRule,
                    ["nightLampFlat"] = ArenaFlatRules.NightLampWord & 0xFF,
                    ["dayLampFlat"] = ArenaFlatRules.DayLampWord & 0xFF,
                    ["nightLampLightRadius"] = ArenaFlatRules.NightLampLightRadius,
                    ["shading"] = ArenaFlatRules.ShadingRule,
                    ["viewDependent"] = ArenaFlatRules.ViewDependentRule,
                    ["census"] = _census.ToJson()
                }.ToJsonString())
        };
        rows.AddRange(_sprites.Rows(_placementsByImage, _materialsByImage));
        return rows;
    }

    /// <summary>The document's flat diagnostics, each code at most once.</summary>
    /// <returns>The diagnostics.</returns>
    public IReadOnlyList<SceneDiagnostic> Diagnostics()
    {
        var culture = CultureInfo.InvariantCulture;
        var census = _census;
        var diagnostics = new List<SceneDiagnostic>();
        if (census.Drawn > 0)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.FlatsDrawn, string.Create(culture,
                $"{census.Drawn} flat(s) drawn as camera-plane billboards locked about +Y ({ArenaSceneNativeState.FlatsKind} " +
                $"rows): {census.Static} .IMG and {census.Animated} .DFA at frame 0 ({XnGineModelTextures.Frame0Recipe}; " +
                $"the game shows frame (counter mod 256) mod n of one global counter), each anchored bottom-centre at its " +
                $"voxel's centre, one texel per native unit ({census.Quadrupled} x4, {census.Doubled} x2" +
                $"{(census.DoubleIgnored > 0 ? string.Create(culture, $", F bit 6 ignored on {census.DoubleIgnored} .DFA") : string.Empty)}); " +
                $"{census.Unlit} unlit (F bit 3, or an exterior by day in clear weather); {census.DayLamps} city lamp(s) " +
                $"in the day state (flat 30; at night the game draws flat 29 and adds a light of radius 0x380)")));
        }

        if (census.Entities + census.EntityHooks + census.FloorDeleted > 0)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.FlatsMarkers, string.Create(culture,
                $"{census.Entities} entity marker(s) (MAP1 flats ITEM[32..81] names, converted at level load by " +
                $"25CA:0200), {census.EntityHooks} entity-hook word(s) (bit 0x0200 in the file) and " +
                $"{census.FloorDeleted} FLOR flat(s) the level change deletes (low byte in ITEM[32..95], 0000:47D7; v1.06 " +
                $"and v1.07) are kept as {ArenaSceneNativeState.FlatMarkersKind} rows and never drawn")));
        }

        if (census.Unresolved > 0)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.FlatsUnresolved, string.Create(culture,
                $"{census.Unresolved} flat placement(s) draw nothing: " +
                $"{string.Join("; ", _unresolved.Take(16).Select(static entry => entry.Name + " (" + entry.Reason + ")"))}" +
                $"{(_unresolved.Count > 16 ? "; ..." : string.Empty)}")));
        }

        if (census.Untextured > 0)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.FlatsUntextured, string.Create(culture,
                $"{census.Untextured} flat(s) keep their size and draw untextured (white): " +
                $"{string.Join("; ", _untextured.Take(16).Select(static entry => entry.Name + " (" + entry.Reason + ")"))}" +
                $"{(_untextured.Count > 16 ? "; ..." : string.Empty)}")));
        }

        if (census.Lit + census.BelowFloor + census.Puddles + census.Translucent + census.Colliders > 0)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.FlatsStatic, string.Create(culture,
                $"what a static scene does not show: {census.Lit} flat(s) the game shades by one light level each " +
                $"({census.Lights} carry an S light) take the lit material the voxel faces take; {census.BelowFloor} " +
                $"flat(s) with Y > 0 are drawn in game only while the eye is below floor level; {census.Puddles} " +
                $"puddle(s) (F bit 1) reflect the screen about the horizon in game; {census.Translucent} use the untraced " +
                $"translucent blitter (F bit 4); {census.Colliders} block movement in game (F bit 0), which the " +
                $"document carries no collision for (the world viewer's walk blocks them as the game's diamond)")));
        }

        if (_quirks.Count > 0)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.FlatsInfNames, string.Create(culture,
                $"{string.Join("; ", _quirks.Take(8).Select(static pair => pair.Value.Describe(pair.Key.Inf, pair.Key.Flat)))}: " +
                $"the game's @FLATS tokenizer reads only the first token as the name, and a one-character last token makes " +
                $"its two-byte skip run over the line end and swallow the next line (CRYSTAL3.INF's `Mage', 0` swallows " +
                $"`*ITEM 56`, which the game leaves unset where BMT's line parser gives flat 48); the scene follows BMT's " +
                $"parse and reports the placements that name these flats or the next")));
        }

        if (census.OtherHighBytes > 0)
        {
            diagnostics.Add(ArenaSceneDiagnostics.Create(ArenaSceneDiagnostics.FlatsJunkWords, string.Create(culture,
                $"{census.OtherHighBytes} MAP1 flat word(s) carry a high byte other than 0x80, which the game's static " +
                $"light builder (0000:081A) never takes and no shipped level outside BLANK.MIF holds (21,299 of 21,299 " +
                $"retail flat words elsewhere are 0x80; BLANK.MIF's plane is junk the game only reads as a template); they " +
                $"are classified by the same rules as every other word")));
        }

        return diagnostics;
    }

    private SceneNode Draw(ArenaFlatDeclaration declaration, ArenaInfFlat flat, ArenaSceneFlatSprite sprite,
        bool exterior, int ceiling, int width, int nodeIndex, ArenaSceneFlatCensus census, JsonArray drawn)
    {
        var flags = ArenaFlatRules.Flags(flat);
        var yOffset = ArenaFlatRules.YOffset(flat);
        var light = ArenaFlatRules.LightByte(flat);
        var scale = ArenaFlatRules.Scale(flags, sprite.Animated);
        var quadWidth = sprite.Width * scale;
        var quadHeight = sprite.Height * scale;
        var unlit = ArenaFlatRules.IsUnshaded(flags, exterior);
        var material = Material(sprite, unlit, (flags & ArenaFlatRules.UnshadedFlag) != 0);
        var mesh = Mesh(material, quadWidth, quadHeight, sprite.Name);
        var native = ArenaFlatRules.NativeAnchor(declaration.Column, declaration.Row, declaration.BaseHeight, yOffset,
            flags, ceiling);
        var anchor = ArenaSceneUnits.FromNative(width, native.X, native.Y, native.Z);
        if (sprite.ImageIndex is { } image)
        {
            _placementsByImage[image] = _placementsByImage.GetValueOrDefault(image) + 1;
        }
        else
        {
            census.Untextured++;
            if (!_untextured.Exists(entry => entry.Name == sprite.Name))
            {
                _untextured.Add((sprite.Name, sprite.ImageReason ?? "no image"));
            }
        }

        census.Drawn++;
        if (sprite.Animated)
        {
            census.Animated++;
        }
        else
        {
            census.Static++;
        }

        census.Quadrupled += (flags & ArenaFlatRules.QuadrupleFlag) != 0 ? 1 : 0;
        census.Doubled += (flags & ArenaFlatRules.DoubleFlag) != 0 && !sprite.Animated ? 1 : 0;
        census.DoubleIgnored += (flags & ArenaFlatRules.DoubleFlag) != 0 && sprite.Animated ? 1 : 0;
        census.BelowFloor += yOffset > 0 ? 1 : 0;
        census.Puddles += (flags & ArenaFlatRules.PuddleFlag) != 0 ? 1 : 0;
        census.Translucent += (flags & ArenaFlatRules.TranslucentFlag) != 0 ? 1 : 0;
        census.CeilingHung += (flags & ArenaFlatRules.CeilingFlag) != 0 ? 1 : 0;
        census.Colliders += (flags & ArenaFlatRules.ColliderFlag) != 0 ? 1 : 0;
        census.Lights += light != 0 ? 1 : 0;
        census.Unlit += unlit ? 1 : 0;
        census.Lit += unlit ? 0 : 1;
        census.DayLamps += declaration.LampSwapped ? 1 : 0;
        drawn.Add((JsonNode)new JsonArray(Source(declaration), declaration.Column, declaration.Row, declaration.Word,
            declaration.FlatIndex, sprite.Name, nodeIndex, new JsonArray(anchor.X, anchor.Y, anchor.Z), quadWidth,
            quadHeight, scale, flags, yOffset, light, unlit, declaration.LampSwapped));
        var name = string.Create(CultureInfo.InvariantCulture,
            $"{sprite.Name} {Source(declaration).ToUpperInvariant()} {declaration.Column},{declaration.Row}");

        // The exact typed billboard and no legacy presentation: SceneNodePresentation has no mode for a document-locked
        // camera-plane facing, and a derived presentation beside it would fail Shared's source validation.
        return new SceneNode(name, Matrix4x4.CreateTranslation(anchor), meshIndex: mesh)
        {
            Role = SceneNodeRole.Transform,
            Billboard = Billboard
        };
    }

    private static JsonArray Marker(ArenaFlatDeclaration declaration, ArenaFlatItems items, ArenaInfFlat? flat,
        int width, ArenaSceneFlatCensus census)
    {
        string kind;
        IReadOnlyList<int> ids;
        switch (declaration.Role)
        {
            case ArenaFlatRole.Entity:
                kind = "entity";
                census.Entities++;
                ids = items.IdsOf(declaration.FlatIndex, ArenaFlatRules.EntityItemFirst, ArenaFlatRules.EntityItemLast);
                break;
            case ArenaFlatRole.EntityHook:
                kind = "entityHook";
                census.EntityHooks++;
                ids = [];
                break;
            default:
                // The deletion compares the FLOR low byte n itself; flat is the one the game would have drawn.
                kind = "floorDeleted";
                census.FloorDeleted++;
                ids = items.IdsOf(declaration.Word & 0xFF, ArenaFlatRules.FloorDeletionItemFirst,
                    ArenaFlatRules.FloorDeletionItemLast);
                break;
        }

        var position = ArenaSceneUnits.VoxelCenter(width, declaration.Column, declaration.Row);
        return new JsonArray(kind, Source(declaration), declaration.Column, declaration.Row, declaration.Word,
            declaration.FlatIndex, new JsonArray(ids.Select(static id => (JsonNode?)id).ToArray()), flat?.TextureName,
            new JsonArray(position.X, position.Y, position.Z));
    }

    private void Unresolved(JsonArray unresolved, ArenaFlatDeclaration declaration, string? sprite, string reason,
        ArenaSceneFlatCensus census)
    {
        census.Unresolved++;
        unresolved.Add((JsonNode)new JsonArray(Source(declaration), declaration.Column, declaration.Row,
            declaration.Word, declaration.FlatIndex, sprite, reason));
        var name = sprite ?? string.Create(CultureInfo.InvariantCulture, $"flat {declaration.FlatIndex}");
        if (!_unresolved.Exists(entry => entry.Name == name && entry.Reason == reason))
        {
            _unresolved.Add((name, reason));
        }
    }

    /// <summary>
    ///     Records the light a placement registers (see the type remarks): in a city exterior a lamp's 0x380 for a stored
    ///     0x801D or 0x801E (2294:02B4 swaps every 0x801E back to 0x801D at night and adds the light; review A2-B1), else a
    ///     MAP1 0x80xx flat's S: light, S &lt;&lt; 8; a FLOR flat registers none.
    /// </summary>
    private void RegisterLight(ArenaFlatDeclaration declaration, ArenaInfFlat? flat, bool cityLamps)
    {
        if (declaration.Source != ArenaFlatSource.Map1 || (declaration.Word >> 8) != 0x80)
        {
            return;
        }

        if (cityLamps && declaration.Word is ArenaFlatRules.NightLampWord or ArenaFlatRules.DayLampWord)
        {
            _lightSources.Add(new ArenaSceneLightSource(declaration.Column, declaration.Row,
                ArenaFlatRules.NightLampLightRadius, true));
            return;
        }

        var light = ArenaFlatRules.LightByte(flat);
        if (light != 0)
        {
            _lightSources.Add(new ArenaSceneLightSource(declaration.Column, declaration.Row, light << 8, false));
        }
    }

    /// <summary>
    ///     The material of a flat: a programmed one in a lit read (<paramref name="unshaded" />, F bit 3, picks the raw
    ///     program; an exterior's day state is the moment's, not the flat's), else the viewer-lit or unlit one.
    /// </summary>
    private int Material(ArenaSceneFlatSprite sprite, bool unlit, bool unshaded)
    {
        if (_lit && sprite.ImageIndex is { } litImage &&
            _sprites.Images[litImage - _imageBase].Source?.StandardPayload is not null)
        {
            return LitMaterial(sprite, litImage, unshaded);
        }

        var name = unlit ? sprite.Name + " (unlit)" : sprite.Name;
        var key = (sprite.ImageIndex, unlit, name);
        if (_materialsByKey.TryGetValue(key, out var known))
        {
            return known;
        }

        var textured = sprite.ImageIndex is not null;
        _materials.Add(new SceneMaterial(name, Vector4.One,
            sprite.ImageIndex is { } image ? new SceneTextureBinding(image, _samplerIndex) : null,
            alphaMode: textured ? SceneAlphaMode.Mask : SceneAlphaMode.Opaque, alphaCutoff: 0.5f, doubleSided: true,
            unlit: unlit)
        {
            LightingModel = SceneLightingModel.MetallicRoughness,
            MetallicFactor = 0f,
            RoughnessFactor = 1f
        });
        var index = _materialBase + _materials.Count - 1;
        _materialsByKey.Add(key, index);
        if (sprite.ImageIndex is { } bound)
        {
            if (!_materialsByImage.TryGetValue(bound, out var list))
            {
                list = [];
                _materialsByImage.Add(bound, list);
            }

            list.Add(index);
        }

        return index;
    }

    /// <summary>A programmed flat material, its program set by <see cref="FinishPaletteLight" />.</summary>
    private int LitMaterial(ArenaSceneFlatSprite sprite, int image, bool unlit)
    {
        var name = sprite.Name + (unlit ? " (unlit) light" : " light");
        var key = ((int?)image, unlit, name);
        if (_materialsByKey.TryGetValue(key, out var known))
        {
            return known;
        }

        _materials.Add(new SceneMaterial(name, Vector4.One, new SceneTextureBinding(image, _samplerIndex),
            alphaMode: SceneAlphaMode.Mask, alphaCutoff: 0.5f, doubleSided: true, unlit: true));
        var local = _materials.Count - 1;
        var index = _materialBase + local;
        _materialsByKey.Add(key, index);
        if (!_materialsByImage.TryGetValue(image, out var list))
        {
            list = [];
            _materialsByImage.Add(image, list);
        }

        list.Add(index);
        _pending.Add(new LitFlat(local, name, image,
            unlit ? ArenaSceneLightGroup.UnshadedFlat : ArenaSceneLightGroup.Flat));
        return index;
    }

    private int Mesh(int material, int width, int height, string sprite)
    {
        if (_meshesByKey.TryGetValue((material, width, height), out var known))
        {
            return known;
        }

        var name = string.Create(CultureInfo.InvariantCulture, $"{sprite} {width}x{height}");
        var primitive = new ScenePrimitive(name, QuadVertices(width, height), QuadIndices, materialIndex: material,
            normalMode: SceneNormalMode.Flat)
        {
            NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat)
        };
        _meshes.Add(new SceneMesh(name, [primitive]));
        var index = _meshBase + _meshes.Count - 1;
        _meshesByKey.Add((material, width, height), index);
        return index;
    }

    /// <summary>Records the flats of a level's .INF whose name holds whitespace, and the placements naming them.</summary>
    private void NoteQuirks(ArenaSceneInf inf, IReadOnlyList<ArenaFlatDeclaration> declarations)
    {
        if (inf.Inf is not { } parsed)
        {
            return;
        }

        for (var k = 0; k < parsed.Flats.Count; k++)
        {
            if (!parsed.Flats[k].TextureName.Any(char.IsWhiteSpace))
            {
                continue;
            }

            if (!_quirks.TryGetValue((inf.RequestedName, k), out var quirk))
            {
                quirk = new Quirk(parsed.Flats[k].TextureName,
                    k + 1 < parsed.Flats.Count ? parsed.Flats[k + 1].ItemId : null);
                _quirks.Add((inf.RequestedName, k), quirk);
            }

            var flat = k;
            quirk.Placements += declarations.Count(declaration =>
                declaration.FlatIndex == flat || declaration.FlatIndex == flat + 1);
        }
    }

    private static string Source(ArenaFlatDeclaration declaration)
    {
        return declaration.Source == ArenaFlatSource.Map1 ? "map1" : "flor";
    }

    private static JsonArray Columns(IReadOnlyList<string> columns)
    {
        return new JsonArray(columns.Select(static column => (JsonNode?)column).ToArray());
    }

    /// <summary>A programmed flat material waiting for its program.</summary>
    /// <param name="Material">Its index in this set's materials.</param>
    /// <param name="Name">Its name.</param>
    /// <param name="SpriteImage">The document index of the sprite image it draws.</param>
    /// <param name="Group">Its light group.</param>
    private sealed record LitFlat(int Material, string Name, int SpriteImage, ArenaSceneLightGroup Group);

    /// <summary>One flat whose name holds whitespace (see <see cref="Diagnostics" />).</summary>
    private sealed class Quirk(string name, int? nextItem)
    {
        public int Placements { get; set; }

        public string Describe(string inf, int flat)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{inf} flat {flat} '{name}'{(nextItem is { } item ? $" (the next flat carries *ITEM {item})" : string.Empty)}, " +
                $"{Placements} placement(s) naming flat {flat} or {flat + 1}");
        }
    }
}
