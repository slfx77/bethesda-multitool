using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     Bakes GAME.EXE's light into one Battlespire level read for the world view (plan slice B10, owner decision OD-6 taken
///     2026-10-10, its point lights added the same day): every mesh face and every drawn flat is drawn at the HTBL row its
///     light selects, the level ambient and its LITD point lights included, through one texture variant per (texture,
///     row) actually used, with unlit materials so the viewer's own light does not shade it again.
/// </summary>
/// <remarks>
///     <para>
///         <b>Rows</b> (<see cref="BattlespireLevelLight" />, <see cref="BattlespirePointLighting" />): a face of plane
///         header byte b (at +1) starts from L_face = <c>min((b &lt;&lt; 8) + A, 0x3F00)</c>, A the level ambient from its
///         LEVELS.TXT line; when L_face is below 0x3F00 it registers up to five of the level's LITD lights
///         (<see cref="BattlespirePointLight" />) as GAME.EXE does, and their light is added once, at the face's centroid
///         (<see cref="BattlespirePointLighting.SampleNote" />); the row is <c>L &gt;&gt; 9</c>. A drawn flat takes A plus
///         every light that reaches its position. The face planes come from the record itself
///         (<see cref="Bs6ScenePlaneLayout" />), checked against the read document before anything changes; a document
///         that does not check is drawn as read and named in the scene's notes.
///     </para>
///     <para>
///         <b>Placements.</b> Point lights give the placements of one mesh different rows, so each placement is lit on its
///         own (<see cref="PlaceMesh" />, <see cref="PlaceFlat" />) and placements that draw the same rows share one
///         document (<see cref="Bs6SceneLitMesh" />), so the composer shares its meshes, materials and images; the composed
///         scene then binds one image row per variant (<see cref="Bs6SceneLightBindings" />).
///     </para>
///     <para>
///         <b>Variants.</b> Texel t at row r is word t / 2 of HTBL row r read x555 and widened by bit replication
///         (<see cref="BsiDisplayPalette.FromLightRampRow" />), so a variant is the texture's own indexed PNG with that
///         row's palette as its PLTE (<see cref="IndexedPngPalette" />): the indices are the read image's, byte for byte. Row
///         31 equals the HICL on every retail image that carries an HTBL, so a face at full light draws exactly the image the
///         unlit document draws. A variant is produced once per (texture, ramp, row) for the whole read and is one derived
///         image (recipe <see cref="RecipeId" />, its input the read image) per placed document that uses it; it carries no
///         typed palette of its own (the PNG's PLTE is the row), because the composer copies palettes once per document and
///         the scene's 4,096-palette bound would not hold one per variant and document. A primitive whose planes draw at
///         several rows is split, one part per row (<see cref="Bs6ScenePlaneRows" />).
///     </para>
///     <para>
///         <b>HTBL-less textures</b> (<see cref="Bs6SceneRampInheritance" />): a texture that carries no HTBL draws through
///         the ramp of the last texture with one loaded before it, in this read's first-use order (placements in OBJD
///         order, each mesh's textures in plane order, then the drawn flats in FLAD order); the scene's notes name each one
///         and the texture it inherits from. One with nothing loaded before it is drawn as read.
///     </para>
///     <para>
///         <b>Kept as read</b>, named in the notes: solid colour keys and keys that bind no image (the fill writer is not
///         settled per row, <see cref="SolidNote" />), a texture with no usable ramp, and everything this cut does not
///         model (<see cref="OmissionsNote" />).
///     </para>
/// </remarks>
internal sealed class Bs6SceneLighting
{
    /// <summary>The derivation recipe of a lit variant.</summary>
    public const string RecipeId = "bmt.battlespire.light-row/1";

    /// <summary>The suffix a lit material, image or primitive part carries before its two-digit row.</summary>
    public const string RowSuffix = "@row";

    /// <summary>What this cut does not apply, and what each would change.</summary>
    public const string OmissionsNote =
        "not applied: the player light (I 40, r 384, 60 units above the player's position while the player's light is " +
        "on) and object-carried lights (I 100, r 256): a static view has no player and no carried light, and GAME.EXE " +
        "would brighten faces and flats within those radii; the LITD flicker (GAME.EXE scales each radius by 241..256 / " +
        "256 per frame; this view takes 256 / 256); haze (HAZE.nnn remaps every pixel's colour by its depth past the " +
        "level's fog start, meshes in pixel pairs, toward black, grey or blue at the far distance; it never changes the " +
        "row); the underwater and zone ambients; the tint path of WATER, WATER2 and ENERGY (BHDR +0x12, not traced for " +
        "meshes; drawn through their HTBL rows like any texture); texel 0 stays opaque as before (GAME.EXE keys it out on " +
        "colour-keyed meshes and on every flat); animated textures show frame 0";

    /// <summary>Why solid colour planes and planes that bind no image keep the colour they were read with.</summary>
    public const string SolidNote =
        "GAME.EXE draws a solid plane (and a stem no BSI.BSA entry matches, as fill 0xFFFE) through the fill writer " +
        "0x8C094, which looks the word's channels up in the level's haze tables at index channel + (L >> 2) for the first " +
        "span of a polygon, beyond the tables once L reaches 0x1000, and hands the raw writer twice that pixel for the " +
        "later spans (verified 2026-10-09); that is not settled per row (lighting doc section 11), so these planes keep " +
        "x555(low >> 1) and the viewer's light as before";

    /// <summary>The load order the HTBL-less inheritance follows, and why it is an approximation.</summary>
    public const string LoadOrderNote =
        "a texture without an HTBL draws through the ramp of the last texture with one loaded before it, because " +
        "GAME.EXE's loader writes the ramp pointer dat_421fb8 only when it meets an HTBL chunk (lighting doc section 11; " +
        "emulated 101 of 101); the load order here is this scene's first use (placements in OBJD order, each mesh's " +
        "textures in plane order, then the drawn flats in FLAD order), while GAME.EXE loads a texture the first time it " +
        "draws it, so the game's order depends on what the camera draws first";

    private readonly Bs6SceneRampInheritance _inheritance = new();
    private readonly Dictionary<ModelDocument, Bs6SceneLitMesh> _meshes = new(ReferenceEqualityComparer.Instance);
    private readonly List<ModelDocument> _placedFlats = [];
    private readonly List<ModelDocument> _placedMeshes = [];

    private readonly Dictionary<ModelDocument, Dictionary<int, ModelDocument>> _sprites =
        new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<ModelDocument, Bs6SceneLightTally> _tallies = new(ReferenceEqualityComparer.Instance);
    private readonly List<string> _variantFailures = [];
    private readonly Dictionary<string, Bs6SceneLightVariant> _variants = new(StringComparer.Ordinal);

    /// <summary>Creates the lighting of one level read.</summary>
    /// <param name="light">The level's ambient and rules.</param>
    /// <param name="levelLights">The level's LITD lights (its first LITS group), in record order.</param>
    public Bs6SceneLighting(BattlespireLevelLight light, IReadOnlyList<Bs6Light> levelLights)
    {
        ArgumentNullException.ThrowIfNull(light);
        ArgumentNullException.ThrowIfNull(levelLights);
        Light = light;
        LevelLights = levelLights.Count;
        var lights = new List<BattlespirePointLight>(levelLights.Count);
        for (var k = 0; k < levelLights.Count; k++)
        {
            if (BattlespirePointLight.FromLitd(k, levelLights[k]) is { } point)
            {
                lights.Add(point);
            }
        }

        PointLights = lights;
    }

    /// <summary>The level's ambient and rules.</summary>
    public BattlespireLevelLight Light { get; }

    /// <summary>The level's LITD records.</summary>
    public int LevelLights { get; }

    /// <summary>The point lights the LITD records make, in record order (a BRIT of 0 or less makes none).</summary>
    public IReadOnlyList<BattlespirePointLight> PointLights { get; }

    /// <summary>The rows every placement and drawn flat draws so far.</summary>
    public Bs6SceneLightCensus Census { get; } = new();

    /// <summary>The distinct variants produced so far (texture, ramp and row).</summary>
    public int DistinctVariants => _variants.Count;

    /// <summary>Every texture bound so far, in load order.</summary>
    public IReadOnlyList<Bs6SceneRampBinding> LoadOrder => _inheritance.LoadOrder;

    /// <summary>The tally of a document this lighting returned, or null.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The tally, or null.</returns>
    public Bs6SceneLightTally? TallyOf(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return _tallies.GetValueOrDefault(document);
    }

    /// <summary>The suffix of a row: <c>@row02</c>.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The suffix.</returns>
    public static string Suffix(int row)
    {
        return RowSuffix + row.ToString("D2", CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     The key of the rows a placement draws: one character per drawn plane in layout order, the row's, or <c>-</c> on a
    ///     solid colour key (whose colour the row does not change), so placements whose lit faces draw the same rows share
    ///     one document.
    /// </summary>
    /// <param name="layout">The mesh's plane layout.</param>
    /// <param name="rows">Each drawn plane's row, in layout order.</param>
    /// <returns>The key.</returns>
    public static string Signature(Bs6ScenePlaneLayout layout, IReadOnlyList<int> rows)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count != layout.PlaneCount)
        {
            throw new ArgumentException("One row per drawn plane is required.", nameof(rows));
        }

        var key = new char[rows.Count];
        var index = 0;
        for (var i = 0; i < layout.Primitives.Count; i++)
        {
            var solid = BattlespireTextureName.IsSolidColor(layout.Keys[i].Key);
            for (var s = 0; s < layout.Primitives[i].Count; s++)
            {
                key[index] = solid ? '-' : (char)('A' + rows[index]);
                index++;
            }
        }

        return new string(key);
    }

    /// <summary>Prepares one mesh as soon as it is read (its plane layout, checked), once per placement shape.</summary>
    /// <param name="shape">The mesh's placement-shape document, as the XnGine reader built it.</param>
    /// <param name="record">The mesh record the reader read.</param>
    public void PrepareMesh(ModelDocument shape, byte[] record)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(record);
        if (_meshes.ContainsKey(shape))
        {
            return;
        }

        Bs6ScenePlaneLayout? layout = null;
        string? unlit;
        try
        {
            layout = Bs6ScenePlaneLayout.Read(record);
            unlit = layout.Mismatch(shape) is { } mismatch
                ? "its primitives are not laid out as the record's planes say (" + mismatch + ")"
                : null;
        }
        catch (InvalidDataException error)
        {
            unlit = "the record does not parse again for its plane bytes: " + error.Message;
        }

        _meshes.Add(shape, new Bs6SceneLitMesh(shape, layout, unlit));
    }

    /// <summary>
    ///     Lights one placement of a mesh (see the type remarks), in OBJD order, and counts the rows it draws.
    /// </summary>
    /// <param name="shape">The mesh's placement shape, prepared by <see cref="PrepareMesh" />.</param>
    /// <param name="placed">The placement.</param>
    /// <param name="cancellationToken">Cancels between primitives.</param>
    /// <returns>The placement's document: lit, or <paramref name="shape" /> when nothing could be lit.</returns>
    public ModelDocument PlaceMesh(ModelDocument shape, Bs6Object placed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (!_meshes.TryGetValue(shape, out var mesh))
        {
            mesh = new Bs6SceneLitMesh(shape, null, "the mesh was not prepared for lighting");
            _meshes.Add(shape, mesh);
        }

        ModelDocument document;
        if (mesh.Layout is not { } layout)
        {
            Census.AddPlacement(false);
            document = Keep(shape, new Bs6SceneLightTally { Unlit = mesh.Unlit });
        }
        else
        {
            var rows = Rows(layout, placed);
            if (mesh.Unlit is { } reason)
            {
                document = Keep(shape, new Bs6SceneLightTally { Unlit = reason, UnlitPlanes = layout.PlaneCount });
            }
            else
            {
                var key = Signature(layout, rows);
                if (!mesh.Documents.TryGetValue(key, out var lit))
                {
                    lit = Build(mesh, layout, rows, cancellationToken);
                    mesh.Documents.Add(key, lit);
                }

                document = lit;
            }
        }

        _placedMeshes.Add(document);
        return document;
    }

    /// <summary>
    ///     Lights one drawn flat at the row its position gives (see the type remarks), in FLAD order, and counts it.
    /// </summary>
    /// <param name="shape">The sprite's placement-shape document (one quad, one material, one image).</param>
    /// <param name="flat">The flat.</param>
    /// <returns>The flat's document: lit, or <paramref name="shape" /> when nothing could be lit.</returns>
    public ModelDocument PlaceFlat(ModelDocument shape, Bs6Flat flat)
    {
        ArgumentNullException.ThrowIfNull(shape);
        var position = new Vector3(flat.Position.X, flat.Position.Y, flat.Position.Z);
        var row = BsiLightRamp.RowForLight(BattlespirePointLighting.FlatLight(PointLights, position, Light.Ambient));
        Census.AddFlat(row, Light.FlatRow);
        if (!_sprites.TryGetValue(shape, out var byRow))
        {
            byRow = [];
            _sprites.Add(shape, byRow);
        }

        if (!byRow.TryGetValue(row, out var document))
        {
            document = LightSprite(shape, row);
            byRow.Add(row, document);
        }

        _placedFlats.Add(document);
        return document;
    }

    /// <summary>The scene's lighting row (see <see cref="Bs6SceneNativeState.LightingKind" />).</summary>
    /// <param name="sharing">What sharing the composed scene's variant images did.</param>
    /// <returns>The row.</returns>
    public SceneNativeState NativeRow(Bs6SceneLightSharing sharing)
    {
        ArgumentNullException.ThrowIfNull(sharing);
        var sum = Sum();
        var inherited = new JsonArray();
        foreach (var binding in _inheritance.LoadOrder.Where(static binding => binding.Inherited))
        {
            inherited.Add((JsonNode)new JsonObject
            {
                ["texture"] = binding.Name,
                ["rampSource"] = binding.RampSource,
                ["planes"] = sum.InheritedPlanes.GetValueOrDefault(binding.Name),
                ["loadOrdinal"] = binding.LoadOrdinal
            });
        }

        var unlit = new JsonArray();
        foreach (var (name, reason) in sum.UnlitDocuments)
        {
            unlit.Add((JsonNode)new JsonObject { ["document"] = name, ["reason"] = reason });
        }

        var registered = new JsonObject();
        for (var count = 0; count < Census.FacesByRegisteredLights.Count; count++)
        {
            registered[count.ToString(CultureInfo.InvariantCulture)] = Census.FacesByRegisteredLights[count];
        }

        return Bs6SceneNativeState.Lighting(new JsonObject
        {
            ["rule"] = BattlespireLevelLight.RuleId,
            ["ruleText"] = BattlespireLevelLight.Rule,
            ["source"] = Light.Source,
            ["line"] = Light.Line,
            ["ambient"] = Light.RawAmbient,
            ["a"] = Light.Ambient,
            ["flatRow"] = Light.FlatRow,
            ["pointLights"] = new JsonObject
            {
                ["rule"] = BattlespirePointLighting.RuleId,
                ["ruleText"] = BattlespirePointLighting.Rule,
                ["lightRule"] = BattlespirePointLight.RuleId,
                ["lightRuleText"] = BattlespirePointLight.Rule,
                ["assumptions"] = BattlespirePointLight.Assumptions,
                ["sample"] = BattlespirePointLighting.SampleNote,
                ["litd"] = LevelLights,
                ["used"] = PointLights.Count,
                ["rejected"] = LevelLights - PointLights.Count,
                ["placementsReached"] = Census.PlacementsReached,
                ["facesByRegisteredLights"] = registered,
                ["facesAtFullLight"] = Census.FacesAtFullLight,
                ["planesMoved"] = Census.PlanesMoved,
                ["flatsMoved"] = Census.FlatsMoved
            },
            ["placements"] = Census.Placements,
            ["flats"] = Census.Flats,
            ["planesByRow"] = Rows(Census.PlanesByRow),
            ["planesByRowWithoutLights"] = Rows(Census.PlanesByRowWithoutLights),
            ["flatsByRow"] = Rows(Census.FlatsByRow),
            ["flatsByRowWithoutLights"] = Rows(Census.FlatsByRowWithoutLights),
            ["litPlanes"] = sum.LitPlanes,
            ["solidPlanes"] = sum.SolidPlanes,
            ["unboundPlanes"] = sum.UnboundPlanes,
            ["noRampPlanes"] = sum.NoRampPlanes,
            ["unlitPlanes"] = sum.UnlitPlanes,
            ["litFlats"] = sum.LitFlats,
            ["documents"] = new JsonObject
            {
                ["meshes"] = sum.MeshDocuments,
                ["flats"] = sum.FlatDocuments
            },
            ["variants"] = new JsonObject
            {
                ["distinct"] = DistinctVariants,
                ["imageRows"] = sharing.VariantImageRows,
                ["boundImages"] = sharing.BoundVariantImages,
                ["reboundMaterials"] = sharing.ReboundMaterials,
                ["recipe"] = RecipeId,
                ["paletteRule"] = BsiDisplayPalette.LightRampRowRuleId,
                ["failures"] = new JsonArray(_variantFailures.Select(static failure => (JsonNode?)failure).ToArray())
            },
            ["loadOrder"] = LoadOrderNote,
            ["inherited"] = inherited,
            ["unlitDocuments"] = unlit,
            ["solidNote"] = SolidNote,
            ["omissions"] = OmissionsNote
        });
    }

    /// <summary>
    ///     The scene's lighting notes: the summary, the point lights, the inherited ramps and any document drawn as read.
    /// </summary>
    /// <param name="sharing">What sharing the composed scene's variant images did.</param>
    /// <returns>The diagnostics.</returns>
    public IReadOnlyList<SceneDiagnostic> Diagnostics(Bs6SceneLightSharing sharing)
    {
        ArgumentNullException.ThrowIfNull(sharing);
        var culture = CultureInfo.InvariantCulture;
        var sum = Sum();
        var rows = Describe(Census.PlanesByRow);
        var without = Describe(Census.PlanesByRowWithoutLights);
        var flats = Census.Flats == 0
            ? "no drawn flat"
            : string.Create(culture,
                $"{Census.Flats:N0} drawn flat(s), by row {Describe(Census.FlatsByRow)} ({Census.FlatsMoved:N0} raised " +
                $"from row {Light.FlatRow}), {sum.LitFlats:N0} lit");
        var registered = string.Join(", ", Census.FacesByRegisteredLights.Select((count, lights) =>
            string.Create(culture, $"{lights} light(s) {count:N0}")));
        var diagnostics = new List<SceneDiagnostic>(4)
        {
            Bs6SceneDiagnostics.Create(Bs6SceneDiagnostics.Lighting, string.Create(culture,
                $"lit as GAME.EXE draws the level, its LITD point lights included ({BattlespireLevelLight.RuleId}, " +
                $"{BattlespirePointLighting.RuleId}): {Light.Describe()}; texel t is word t / 2 of the row, x555, " +
                $"bit-replicated, unlit. Planes per row over {Census.Placements:N0} placement(s): {rows} (the ambient " +
                $"alone: {without}); {sum.LitPlanes:N0} drawn through {DistinctVariants:N0} distinct texture variant(s) " +
                $"({sharing.BoundVariantImages:N0} bound image rows of {sharing.VariantImageRows:N0} over " +
                $"{sum.MeshDocuments:N0} lit mesh document(s), {RecipeId}), {sum.SolidPlanes:N0} on solid colour keys and " +
                $"{sum.UnboundPlanes:N0} binding no image keep their colour ({SolidNote}), {sum.NoRampPlanes:N0} have no " +
                $"usable ramp and {sum.UnlitPlanes:N0} are in documents drawn as read; {flats}. " +
                $"{char.ToUpperInvariant(OmissionsNote[0])}{OmissionsNote[1..]}")),
            Bs6SceneDiagnostics.Create(Bs6SceneDiagnostics.LightPointLights, string.Create(culture,
                $"{PointLights.Count:N0} of the level's {LevelLights:N0} LITD record(s) are point lights " +
                $"({BattlespirePointLight.Rule}); {Census.PlacementsReached:N0} of {Census.Placements:N0} placement(s) list " +
                $"one; faces by registered lights: {registered}; {Census.FacesAtFullLight:N0} face(s) at 0x3F00 register " +
                $"none; {Census.PlanesMoved:N0} plane(s) and {Census.FlatsMoved:N0} flat(s) draw a brighter row than the " +
                $"ambient gives. {BattlespirePointLighting.Rule}. " +
                $"{char.ToUpperInvariant(BattlespirePointLighting.SampleNote[0])}{BattlespirePointLighting.SampleNote[1..]}. " +
                $"{BattlespirePointLight.Assumptions}"))
        };

        var inherited = _inheritance.LoadOrder.Where(static binding => binding.Inherited).ToList();
        if (inherited.Count > 0)
        {
            var named = inherited.Select(binding => binding.RampSource is { } donor
                ? string.Create(culture,
                    $"{binding.Name} inherits {donor}'s ramp ({sum.InheritedPlanes.GetValueOrDefault(binding.Name):N0} planes)")
                : binding.Name + " has none to inherit (no texture with an HTBL was loaded before it; drawn as read)");
            diagnostics.Add(Bs6SceneDiagnostics.Create(Bs6SceneDiagnostics.LightInheritedRamps, string.Create(culture,
                $"{inherited.Count} texture(s) used by this level carry no HTBL: {string.Join("; ", named)}. " +
                $"{char.ToUpperInvariant(LoadOrderNote[0])}{LoadOrderNote[1..]}")));
        }

        if (sum.UnlitDocuments.Count > 0)
        {
            diagnostics.Add(Bs6SceneDiagnostics.Create(Bs6SceneDiagnostics.LightUnlitDocuments, string.Create(culture,
                $"{sum.UnlitDocuments.Count} placed document(s) are drawn as read: " +
                $"{string.Join("; ", sum.UnlitDocuments.Take(16).Select(static entry => entry.Name + " (" + entry.Reason + ")"))}" +
                $"{(sum.UnlitDocuments.Count > 16 ? "; ..." : string.Empty)}")));
        }

        return diagnostics;
    }

    /// <summary>The level's point lights a placement's mesh lists, in its frame (none when no face can register one).</summary>
    private BattlespireListedLight[] ListedLights(Bs6ScenePlaneLayout layout, Bs6Object placed)
    {
        if (PointLights.Count == 0 || Light.Ambient >= BsiLightRamp.MaximumLight)
        {
            return [];
        }

        var origin = new Vector3(placed.Position.X, placed.Position.Y, placed.Position.Z);
        var rotation = Bs6SceneUnits.NativeRotation(placed.Angles);
        var listed = new List<BattlespireListedLight>();
        foreach (var light in PointLights)
        {
            if (BattlespirePointLighting.TryList(light, origin, rotation, layout.MeshRadius, out var local))
            {
                listed.Add(new BattlespireListedLight(light, local));
            }
        }

        return [.. listed];
    }

    /// <summary>The row each drawn plane of one placement draws, in layout order, counted in the census.</summary>
    private int[] Rows(Bs6ScenePlaneLayout layout, Bs6Object placed)
    {
        var listed = ListedLights(layout, placed);
        Census.AddPlacement(listed.Length > 0);
        var rows = new int[layout.PlaneCount];
        Span<int> registered = stackalloc int[BattlespirePointLighting.MaximumRegistered];
        var index = 0;
        foreach (var spans in layout.Primitives)
        {
            foreach (var span in spans)
            {
                var faceLight = BattlespireLevelLight.FaceLight(span.LightByte, Light.Ambient);
                var baseRow = BsiLightRamp.RowForLight(faceLight);
                var row = baseRow;
                int? count = null;
                if (faceLight < BsiLightRamp.MaximumLight)
                {
                    var lights = BattlespirePointLighting.Register(listed, span.Sphere, registered);
                    count = lights;
                    if (lights > 0)
                    {
                        row = BsiLightRamp.RowForLight(BattlespirePointLighting.Sample(listed, registered[..lights],
                            span.Sphere.Center, faceLight));
                    }
                }

                Census.AddPlane(row, baseRow, count);
                rows[index] = row;
                index++;
            }
        }

        return rows;
    }

    /// <summary>Builds the lit document of one mesh for one set of rows (see the type remarks).</summary>
    private ModelDocument Build(Bs6SceneLitMesh mesh, Bs6ScenePlaneLayout layout, int[] rows,
        CancellationToken cancellationToken)
    {
        var shape = mesh.Shape;
        var tally = new Bs6SceneLightTally();
        var edit = new Bs6SceneLightEdit(shape);
        var offset = 0;
        for (var i = 0; i < layout.Primitives.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var spans = layout.Primitives[i];
            var primitiveRows = new ArraySegment<int>(rows, offset, spans.Count);
            offset += spans.Count;
            if (spans.Count == 0)
            {
                continue;
            }

            var source = SourceOf(shape, i, layout.Keys[i].Key, spans.Count, tally);
            if (source is null)
            {
                continue;
            }

            if (!LightPrimitive(edit, i, spans, primitiveRows, source))
            {
                tally.NoRampPlanes += spans.Count;
                continue;
            }

            Count(tally, source, spans.Count);
        }

        return Keep(edit.Build(), tally);
    }

    /// <summary>Lights one sprite placement shape at a row.</summary>
    private ModelDocument LightSprite(ModelDocument shape, int row)
    {
        var tally = new Bs6SceneLightTally { IsSprite = true };
        if (shape.Meshes.Count != 1 || shape.Materials.Count != 1)
        {
            tally.Unlit = "it is not one quad with one material";
            tally.UnlitPlanes = 1;
            return Keep(shape, tally);
        }

        var source = SourceOf(shape, 0, null, 1, tally);
        if (source is null)
        {
            return Keep(shape, tally);
        }

        var edit = new Bs6SceneLightEdit(shape);
        if (Variant(source, row) is null)
        {
            tally.NoRampPlanes = 1;
            return Keep(shape, tally);
        }

        edit.SetMaterial(0, LitMaterial(edit, 0, source, row));
        Count(tally, source, 1);
        return Keep(edit.Build(), tally);
    }

    /// <summary>Records a tally and returns its document.</summary>
    private ModelDocument Keep(ModelDocument document, Bs6SceneLightTally tally)
    {
        _tallies[document] = tally;
        return document;
    }

    /// <summary>Counts a lit material's planes, and its inherited planes by texture.</summary>
    private static void Count(Bs6SceneLightTally tally, LitSource source, int planes)
    {
        tally.LitPlanes += planes;
        if (source.Binding.Inherited)
        {
            tally.InheritedPlanes[source.Binding.Name] =
                tally.InheritedPlanes.GetValueOrDefault(source.Binding.Name) + planes;
        }
    }

    /// <summary>
    ///     What a material of a placed document is lit from: its image's PNG, descriptor and ramp binding; or null, counted
    ///     in the tally, for a solid key, a material that binds no image, or a texture with no usable ramp.
    /// </summary>
    private LitSource? SourceOf(ModelDocument document, int material, uint? key, int planes, Bs6SceneLightTally tally)
    {
        if (key is { } value && BattlespireTextureName.IsSolidColor(value))
        {
            tally.SolidPlanes += planes;
            return null;
        }

        if (material >= document.Materials.Count || document.Materials[material].Texture is not { } binding ||
            binding.ImageIndex < 0 || binding.ImageIndex >= document.Images.Count ||
            document.Images[binding.ImageIndex].Source is not { } source ||
            (source.StandardPayload?.Payload ?? source.Derivation?.Payload) is not { } png ||
            (source.StandardPayload?.Descriptor ?? source.Derivation?.Descriptor) is not { } descriptor ||
            !string.Equals(png.Container, XnGineModelTextures.PngContainer, StringComparison.OrdinalIgnoreCase))
        {
            tally.UnboundPlanes += planes;
            return null;
        }

        var image = document.Images[binding.ImageIndex];
        var palette = source.PaletteIndex is { } index && index >= 0 && index < document.Palettes.Count
            ? document.Palettes[index]
            : null;
        var (ramp, location, malformed) = OwnRamp(palette);
        if (malformed)
        {
            tally.NoRampPlanes += planes;
            return null;
        }

        var texture = image.Name + ":" + (source.Original?.Sha256 ?? png.Sha256);
        var bound = _inheritance.Bind(texture, image.Name, ramp, location);
        if (bound.Ramp is null || bound.RampIdentity is null)
        {
            tally.NoRampPlanes += planes;
            return null;
        }

        return new LitSource(binding.ImageIndex, binding, png, descriptor, bound);
    }

    /// <summary>A palette's own HTBL rows and where they lie; malformed when it carries an HTBL that is not 8,192 bytes.</summary>
    private static (BsiLightRamp? Ramp, SceneSourceLocation? Location, bool Malformed) OwnRamp(ScenePalette? palette)
    {
        if (palette is null)
        {
            return (null, null, false);
        }

        foreach (var table in palette.AuxiliaryTables)
        {
            if (!string.Equals(table.Name, "HTBL", StringComparison.Ordinal))
            {
                continue;
            }

            if (string.Equals(table.Encoding, XnGineModelPalettes.LightRampEncoding, StringComparison.Ordinal) &&
                BsiLightRamp.TryRead(table.Content) is { } ramp)
            {
                return (ramp, table.Location, false);
            }

            return (null, null, true);
        }

        return (null, null, false);
    }

    /// <summary>
    ///     Rebinds one primitive's material to its row's variant, or splits it into one part per row (see the type
    ///     remarks); false, with nothing changed, when a variant could not be produced.
    /// </summary>
    private bool LightPrimitive(Bs6SceneLightEdit edit, int index, IReadOnlyList<Bs6ScenePlaneSpan> spans,
        IReadOnlyList<int> rows, LitSource source)
    {
        var distinct = Bs6ScenePlaneRows.Distinct(rows);
        if (distinct.Any(row => Variant(source, row) is null))
        {
            return false;
        }

        if (distinct.Count == 1)
        {
            edit.SetMaterial(index, LitMaterial(edit, index, source, distinct[0]));
            return true;
        }

        var primitive = edit.Primitives[index];
        for (var r = 0; r < distinct.Count; r++)
        {
            var row = distinct[r];
            var material = LitMaterial(edit, index, source, row);
            int materialIndex;
            if (r == 0)
            {
                edit.SetMaterial(index, material);
                materialIndex = index;
            }
            else
            {
                materialIndex = edit.AddMaterial(material);
            }

            var part = Bs6ScenePlaneRows.Part(primitive, spans, rows, row, primitive.Name + Suffix(row), materialIndex);
            if (r == 0)
            {
                edit.SetPrimitive(index, part);
            }
            else
            {
                edit.AddPrimitive(part);
            }
        }

        return true;
    }

    /// <summary>The read material, unlit and bound to its texture's variant at a row, every other property kept.</summary>
    private SceneMaterial LitMaterial(Bs6SceneLightEdit edit, int index, LitSource source, int row)
    {
        var read = edit.Source.Materials[index];
        var image = VariantImage(edit, source, row);
        return Bs6SceneLitMaterials.With(read, read.Name + Suffix(row), source.Texture with { ImageIndex = image },
            true);
    }

    /// <summary>The document's variant image of a texture at a row, added once.</summary>
    private int VariantImage(Bs6SceneLightEdit edit, LitSource source, int row)
    {
        var ramp = source.Binding.RampIdentity!;
        if (edit.TryGetVariantImage(source.Image, ramp, row, out var known))
        {
            return known;
        }

        var variant = Variant(source, row) ??
                      throw new InvalidOperationException("A variant is produced before its material is built.");
        var culture = CultureInfo.InvariantCulture;
        var details = new JsonObject
        {
            ["row"] = row,
            ["rule"] = BattlespireLevelLight.RuleId,
            ["pointLightRule"] = BattlespirePointLighting.RuleId,
            ["a"] = Light.Ambient,
            ["texture"] = source.Binding.Name,
            ["ramp"] = source.Binding.Inherited ? "inherited" : "own",
            ["rampSource"] = source.Binding.RampSource,
            ["paletteRule"] = BsiDisplayPalette.LightRampRowRuleId,
            ["frame"] = 0
        };
        var reason = source.Binding.Inherited
            ? string.Create(culture,
                $"GAME.EXE draws {source.Binding.Name} at HTBL row {row} through {source.Binding.RampSource}'s ramp, the " +
                $"last texture with an HTBL loaded before it (it carries none)")
            : string.Create(culture, $"GAME.EXE draws {source.Binding.Name} at HTBL row {row} of its own ramp");
        var derivation = new SceneImageDerivation(RecipeId, [source.Image], details.ToJsonString(), reason, variant.Png,
            variant.Descriptor);
        var imageSource = new SceneImageSource(XnGineModelTextures.BsiContainer, variant.Descriptor, null,
            derivation: derivation, origin: SceneImageOrigin.Derived);
        return edit.AddVariantImage(source.Image, ramp, row,
            new SceneImage(edit.Images[source.Image].Name + Suffix(row), imageSource));
    }

    /// <summary>The read's variant of a texture through its ramp at a row, produced once; null when it cannot be.</summary>
    private Bs6SceneLightVariant? Variant(LitSource source, int row)
    {
        var key = source.Binding.Texture + "|" + source.Binding.RampIdentity + "|" +
                  row.ToString(CultureInfo.InvariantCulture);
        if (_variants.TryGetValue(key, out var known))
        {
            return known;
        }

        var palette = BsiDisplayPalette.FromLightRampRow(source.Binding.Ramp!, row);
        var rgba = palette.Rgba;
        var plte = new byte[Palette.RgbByteCount];
        for (var i = 0; i < Palette.EntryCount; i++)
        {
            plte[i * 3] = rgba[i * 4];
            plte[i * 3 + 1] = rgba[i * 4 + 1];
            plte[i * 3 + 2] = rgba[i * 4 + 2];
        }

        byte[] png;
        try
        {
            png = IndexedPngPalette.Replace(source.Png.Content, plte);
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException)
        {
            _variantFailures.Add(source.Binding.Name + Suffix(row) + ": " + error.Message);
            return null;
        }

        var variant = new Bs6SceneLightVariant(source.Binding.Texture, row,
            new SceneImagePayload(XnGineModelTextures.PngContainer, png), source.Descriptor);
        _variants.Add(key, variant);
        return variant;
    }

    /// <summary>Sums the tallies over every placement and drawn flat.</summary>
    private Sums Sum()
    {
        var sum = new Sums();
        var seen = new HashSet<ModelDocument>(ReferenceEqualityComparer.Instance);
        foreach (var document in _placedMeshes)
        {
            if (TallyOf(document) is { } tally)
            {
                sum.Add(tally, seen.Add(document) ? document.Name : null);
            }
        }

        sum.MeshDocuments = seen.Count;
        foreach (var document in _placedFlats)
        {
            if (TallyOf(document) is { } tally)
            {
                sum.Add(tally, seen.Add(document) ? document.Name : null);
            }
        }

        sum.FlatDocuments = seen.Count - sum.MeshDocuments;
        return sum;
    }

    /// <summary>Its rows as a JSON object keyed by row.</summary>
    private static JsonObject Rows(SortedDictionary<int, int> rows)
    {
        var json = new JsonObject();
        foreach (var (row, count) in rows)
        {
            json[row.ToString(CultureInfo.InvariantCulture)] = count;
        }

        return json;
    }

    /// <summary>Its rows in words: <c>row 2 9,960; row 5 1,254</c>.</summary>
    private static string Describe(SortedDictionary<int, int> rows)
    {
        return rows.Count == 0
            ? "none"
            : string.Join("; ", rows.Select(static pair =>
                string.Create(CultureInfo.InvariantCulture, $"row {pair.Key} {pair.Value:N0}")));
    }

    /// <summary>What a material is lit from (see <see cref="SourceOf" />).</summary>
    /// <param name="Image">The read image's index.</param>
    /// <param name="Texture">The read material's texture binding.</param>
    /// <param name="Png">The read image's indexed PNG.</param>
    /// <param name="Descriptor">The PNG's storage description.</param>
    /// <param name="Binding">The texture's ramp binding.</param>
    private sealed record LitSource(
        int Image,
        SceneTextureBinding Texture,
        SceneImagePayload Png,
        SceneTextureDescriptor Descriptor,
        Bs6SceneRampBinding Binding);

    /// <summary>The tallies summed over a level's placements and flats.</summary>
    private sealed class Sums
    {
        public SortedDictionary<string, int> InheritedPlanes { get; } = new(StringComparer.Ordinal);

        public List<(string Name, string Reason)> UnlitDocuments { get; } = [];

        public int MeshDocuments { get; set; }

        public int FlatDocuments { get; set; }

        public int LitPlanes { get; private set; }

        public int LitFlats { get; private set; }

        public int SolidPlanes { get; private set; }

        public int UnboundPlanes { get; private set; }

        public int NoRampPlanes { get; private set; }

        public int UnlitPlanes { get; private set; }

        /// <summary>Adds one placement's tally; <paramref name="firstName" /> is the document's name the first time it is seen.</summary>
        public void Add(Bs6SceneLightTally tally, string? firstName)
        {
            if (tally.IsSprite)
            {
                LitFlats += tally.LitPlanes;
            }
            else
            {
                LitPlanes += tally.LitPlanes;
                SolidPlanes += tally.SolidPlanes;
                UnboundPlanes += tally.UnboundPlanes;
                NoRampPlanes += tally.NoRampPlanes;
                UnlitPlanes += tally.UnlitPlanes;
            }

            foreach (var (texture, count) in tally.InheritedPlanes)
            {
                InheritedPlanes[texture] = InheritedPlanes.GetValueOrDefault(texture) + count;
            }

            if (firstName is not null && tally.Unlit is { } reason)
            {
                UnlitDocuments.Add((firstName, reason));
            }
        }
    }
}
