using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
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
///     <para>
///         <b>Palette light programs</b> (palette light Stage A, adoption 7.4; a read given a drawing
///         <see cref="Bs6ScenePaletteLightRequest" />, which only the world view's source passes when the view's palette
///         light registry is attached): the variants are replaced in the world view by one programmed document per mesh
///         (<see cref="Bs6ScenePaletteLight.FaceProgram" />: one material per textured primitive, its triangles carrying their
///         plane's header byte, its vertices their mesh-frame position) and one per drawn sprite
///         (<see cref="Bs6ScenePaletteLight.FlatProgram" />), and per OBJD a placement record of the lights it lists and the
///         lights each triangle registers (<see cref="BuildEnvironment" />). The rows the census counts stay the centroid
///         rows (what the variants drew), and every programmed plane is checked through the drawn document
///         (<see cref="CheckPlane" />, <c>centroidCheck</c> in the row): at each of its triangles' centroids the program,
///         reading the triangle's Face stream, its record's ordinals and the position interpolated from its Vertex stream,
///         gives the baked rule's L there, and the point lies in the plane's face sphere. A mesh or sprite that cannot be
///         programmed (a texture binding the route cannot sample, a base image that does not re-encode) is drawn by its
///         variants and named
///         (<c>fallbacks</c>). Everything else (the census, the inheritance, solid and unbound planes) is unchanged.
///     </para>
///     <para>
///         <b>Exports</b> (LIT-EXPORT stage 1, a read created with <c>export</c>, which only the registered reader's
///         <c>--light game</c> conversion makes): the same variants, rows and documents, with two differences, both closing
///         a difference to GAME.EXE that the world view's variants keep: a color-keyed texture (BHDR +8 bit 0 of its image
///         0, <see cref="ColorKeyed" />) and every drawn flat write texel 0 transparent (a tRNS entry of alpha 0 at index 0
///         in the variant, alpha meaning Coverage, the material Mask at 0.5), as the programs draw it; and every material
///         bound to a variant samples Nearest (<see cref="NearestSamplers" />), so a viewer fetches the baked palette colors
///         instead of blending neighbors. The export's light row (<see cref="ExportRow" />) counts the triangles the variants
///         draw: exact where the face's light is constant (no light registers, or the face is at 0x3F00), without a proved
///         bound where lights register (the per-pixel light baked at the centroid, design A3) and on every drawn flat (no
///         flat row is called exact until it is reviewed, <see cref="Bs6ScenePaletteLight.DrawnNote" />). A read without
///         <c>export</c> (the world view, the Assets pane) builds exactly what it built before.
///     </para>
/// </remarks>
internal sealed class Bs6SceneLighting
{
    /// <summary>The derivation recipe of a lit variant.</summary>
    public const string RecipeId = "bmt.battlespire.light-row/1";

    /// <summary>BHDR +8 bit 0: the image's color key (texel 0 transparent on the mesh path).</summary>
    private const int ColorKeyFlag = 1;

    /// <summary>The relative slack of the plane check's face sphere test (float32 rounding of the interpolated point).</summary>
    private const float SphereTolerance = 1e-4f;

    /// <summary>
    ///     The slack of the plane check's face sphere test per BS6 unit of the sphere center's largest coordinate (the
    ///     float32 rounding of the corner sum and divide), so a degenerate plane of radius 0 still holds its centroid.
    /// </summary>
    private const float SphereSlack = 1e-4f;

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

    /// <summary>What an export read does not apply (see the type remarks), and what each would change.</summary>
    public const string ExportOmissionsNote =
        "not applied: the player light (owner call O3) and object-carried lights (I 100, r 256): a file has no player and " +
        "no carried light; haze (HAZE.nnn remaps every pixel's colour by its depth past the level's fog start; a file " +
        "has no camera, so the default state is baked without it) and the under-water state (A 6,144, HAZE.666, chosen " +
        "by the eye); the LITD flicker (GAME.EXE scales each radius by 241..256 / 256 per frame; this file takes 256 / " +
        "256); the door zones' ambients; the tint path of WATER, WATER2 and ENERGY (BHDR +0x12, not traced for meshes; " +
        "drawn through their HTBL rows like any texture); animated textures show frame 0. Applied as GAME.EXE draws it: " +
        "texel 0 transparent on colour-keyed textures (BHDR +8 bit 0 of the entry's image 0, Assumed: the span routines' " +
        "BHDR on a several-image entry is not traced) and on every flat. Lit materials sample Nearest";

    /// <summary>
    ///     The stages an export drops (design A1), named as the light row names them: the camera-dependent haze post, the
    ///     under-water state the eye selects, and the player light (off in the world view too, owner call O3).
    /// </summary>
    public static IReadOnlyList<string> ExportDropped { get; } =
    [
        "post ChannelTables (the line's HAZE.nnn by view depth)",
        "under-water state (A 6,144, HAZE.666, far 1,024, start 8)",
        "eye-attached lights (the player light, I 40, r 384; owner call O3)"
    ];

    /// <summary>What a read drawn by palette light programs does not apply (<see cref="Bs6ScenePaletteLight.DrawnNote" />).</summary>
    public const string ProgramOmissionsNote =
        "not applied: the player light (owner call O3) and object-carried lights (I 100, r 256); the LITD flicker " +
        "(GAME.EXE scales each radius by 241..256 / 256 per frame; this view takes 256 / 256); the door zones' ambients " +
        "and hazes; the tint path of WATER, WATER2 and ENERGY (BHDR +0x12); animated textures show frame 0; solid color " +
        "planes and stems no BSI.BSA entry matches keep their read color, unhazed, in both states (the default and under " +
        "water)";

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

    private readonly Dictionary<string, bool> _colorKeys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ScenePaletteTable> _htbl = new(StringComparer.Ordinal);
    private readonly Bs6SceneRampInheritance _inheritance = new();
    private readonly Dictionary<ModelDocument, Bs6SceneLitMesh> _meshes = new(ReferenceEqualityComparer.Instance);
    private readonly List<ModelDocument> _placedFlats = [];
    private readonly List<ModelDocument> _placedMeshes = [];
    private readonly Dictionary<Bs6SceneLitMesh, int[]> _planeTriangles = new(ReferenceEqualityComparer.Instance);
    private readonly List<ScenePaletteLightPlacement> _placements = [];
    private readonly List<PlaneCheck> _planeChecks = [];
    private readonly Bs6ScenePaletteLightRequest? _program;
    private readonly List<string> _programFallbacks = [];

    private readonly Dictionary<ModelDocument, ModelDocument?> _programmedFlats =
        new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<string, ProgramImage> _programImages = new(StringComparer.Ordinal);

    private readonly Dictionary<Bs6SceneLitMesh, ProgrammedMesh?> _programmedMeshes =
        new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<string, ScenePaletteLightTable> _rampTables = new(StringComparer.Ordinal);

    private readonly Dictionary<ModelDocument, Dictionary<int, ModelDocument>> _sprites =
        new(ReferenceEqualityComparer.Instance);

    private readonly Dictionary<ModelDocument, Bs6SceneLightTally> _tallies = new(ReferenceEqualityComparer.Instance);
    private readonly List<string> _variantFailures = [];
    private readonly Dictionary<string, Bs6SceneLightVariant> _variants = new(StringComparer.Ordinal);
    private int _checkedTriangles;
    private string? _environmentId;
    private int _exportExact;
    private int _exportUnsupported;
    private int _planesDiffering;
    private int _planesWithoutTriangles;

    /// <summary>Creates the lighting of one level read.</summary>
    /// <param name="light">The level's ambient and rules.</param>
    /// <param name="levelLights">The level's LITD lights (its first LITS group), in record order.</param>
    /// <param name="paletteLight">
    ///     The world view's palette light inputs, or null: a drawing request replaces the variants by programs (see the type
    ///     remarks); a refused one keeps the variants and its reason is named in the notes.
    /// </param>
    /// <param name="export">
    ///     Whether the read is an export (see the type remarks): texel 0 keyed on colour-keyed textures and flats, Nearest
    ///     samplers, and the export's light row. An export draws no program.
    /// </param>
    /// <exception cref="ArgumentException">An export is given palette light inputs.</exception>
    public Bs6SceneLighting(BattlespireLevelLight light, IReadOnlyList<Bs6Light> levelLights,
        Bs6ScenePaletteLightRequest? paletteLight = null, bool export = false)
    {
        ArgumentNullException.ThrowIfNull(light);
        ArgumentNullException.ThrowIfNull(levelLights);
        if (export && paletteLight is not null)
        {
            throw new ArgumentException("An export read bakes the variants; it takes no palette light inputs.",
                nameof(paletteLight));
        }

        Export = export;
        Light = light;
        _program = paletteLight is { Draws: true } ? paletteLight : null;
        PaletteLightRefusal = paletteLight is { Draws: false }
            ? paletteLight.Refusal ?? "the line's " + paletteLight.Haze.FileName + " does not read"
            : null;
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

    /// <summary>Whether this read is an export (see the type remarks).</summary>
    public bool Export { get; }

    /// <summary>
    ///     The triangles an export's variants draw so far, per placement and drawn flat: exact (the face's light is constant)
    ///     and without a proved bound (lights register on the face, or a flat); zero for a read that is not an export.
    /// </summary>
    public (int Exact, int Unsupported) ExportTriangles => (_exportExact, _exportUnsupported);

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

    /// <summary>Whether this read draws its meshes and flats by palette light programs (see the type remarks).</summary>
    public bool DrawsPrograms => _program is not null;

    /// <summary>Why a read given palette light inputs draws the baked variants instead, or null.</summary>
    public string? PaletteLightRefusal { get; }

    /// <summary>The read's palette light environment, once <see cref="BuildEnvironment" /> built it.</summary>
    public ScenePaletteLightEnvironment? Environment { get; private set; }

    /// <summary>The placement records built so far, one per programmed OBJD, in OBJD order.</summary>
    public IReadOnlyList<ScenePaletteLightPlacement> Placements => _placements;

    /// <summary>
    ///     Fixes the read's environment id before the first placement (a program names its environment), from the level's
    ///     SHA-256, the line's inputs and every placement shape the read resolved: their names and image identities, in
    ///     resolution order. Does nothing for a read that draws no program.
    /// </summary>
    /// <param name="levelSha256">The level's SHA-256.</param>
    /// <param name="shapes">Every resolved mesh's and sprite's placement shape, in resolution order.</param>
    public void BeginPlacements(string levelSha256, IEnumerable<ModelDocument> shapes)
    {
        ArgumentNullException.ThrowIfNull(levelSha256);
        ArgumentNullException.ThrowIfNull(shapes);
        if (_program is null)
        {
            return;
        }

        var inputs = new List<string>();
        foreach (var shape in shapes)
        {
            inputs.Add(shape.Name);
            foreach (var image in shape.Images)
            {
                inputs.Add(image.Name + ":" + (image.Source?.Original?.Sha256 ??
                                               image.Source?.StandardPayload?.Payload.Sha256 ??
                                               Convert.ToHexStringLower(SHA256.HashData(image.LegacyContent))));
            }
        }

        _environmentId = Bs6ScenePaletteLight.EnvironmentId(levelSha256, _program, Light.Ambient, inputs);
    }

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
        return PlaceObject(shape, placed, -1, cancellationToken);
    }

    /// <summary>
    ///     Lights one OBJD placement of a mesh as <see cref="PlaceMesh" /> does, and, when the read draws palette light
    ///     programs, places it by its mesh's programmed document and records its placement under its ordinal.
    /// </summary>
    /// <param name="shape">The mesh's placement shape, prepared by <see cref="PrepareMesh" />.</param>
    /// <param name="placed">The placement.</param>
    /// <param name="ordinal">
    ///     The OBJD's ordinal in OBJS, which keys its placement record; a negative ordinal draws the variants.
    /// </param>
    /// <param name="cancellationToken">Cancels between primitives.</param>
    /// <returns>The placement's document: programmed, lit, or <paramref name="shape" /> when nothing could be lit.</returns>
    public ModelDocument PlaceObject(ModelDocument shape, Bs6Object placed, int ordinal,
        CancellationToken cancellationToken)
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
            var varies = new bool[layout.PlaneCount];
            var rows = Rows(layout, placed, varies);
            if (mesh.Unlit is { } reason)
            {
                document = Keep(shape, new Bs6SceneLightTally { Unlit = reason, UnlitPlanes = layout.PlaneCount });
            }
            else if (_program is not null && _environmentId is not null && ordinal >= 0 &&
                     Programmed(mesh, layout, cancellationToken) is { } programmed)
            {
                Record(programmed, layout, placed, ordinal);
                document = programmed.Document;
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
                if (Export)
                {
                    CountExport(mesh, layout, document, varies);
                }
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
        if (_program is not null && _environmentId is not null && ProgrammedFlat(shape) is { } programmed)
        {
            _placedFlats.Add(programmed);
            return programmed;
        }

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

        if (Export && !ReferenceEquals(document, shape))
        {
            // A drawn flat's row is GAME.EXE's only if the FLAT submit's zero reaches +0x48 (not traced), and a flat a light
            // reaches is float32 rounded to nearest: no flat row is called exact until it is reviewed.
            _exportUnsupported += document.Meshes.Sum(static mesh =>
                mesh.Primitives.Sum(static primitive => primitive.Indices.Count / 3));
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

        var payload = new JsonObject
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
            ["omissions"] = Omissions
        };
        if (Export)
        {
            payload["export"] = new JsonObject
            {
                ["texel0"] = "transparent on colour-keyed textures and on every flat",
                ["sampler"] = "nearest",
                ["dropped"] = new JsonArray(ExportDropped.Select(static name => (JsonNode?)name).ToArray()),
                ["exactTriangles"] = _exportExact,
                ["unsupportedTriangles"] = _exportUnsupported
            };
        }

        if (DrawsPrograms && Environment is { } environment)
        {
            payload["paletteLight"] = Bs6ScenePaletteLight.Row(environment, _program!, _planeChecks.Count,
                _planesDiffering, _checkedTriangles, _planesWithoutTriangles, _programFallbacks);
        }
        else if (PaletteLightRefusal is { } refusal)
        {
            payload["paletteLightRefusal"] = refusal;
        }

        return Bs6SceneNativeState.Lighting(payload);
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
                $"{char.ToUpperInvariant(Omissions[0])}{Omissions[1..]}")),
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

        if (DrawsPrograms && Environment is { } environment)
        {
            var fallbacks = _programFallbacks.Count == 0
                ? "every mesh and sprite with a usable ramp is programmed"
                : string.Create(culture,
                    $"{_programFallbacks.Count} mesh(es) or sprite(s) keep the baked variants: " +
                    $"{string.Join("; ", _programFallbacks.Take(16))}{(_programFallbacks.Count > 16 ? "; ..." : string.Empty)}");
            diagnostics.Add(Bs6SceneDiagnostics.Create(Bs6SceneDiagnostics.PaletteLight, string.Create(culture,
                $"{char.ToUpperInvariant(Bs6ScenePaletteLight.DrawnNote[0])}{Bs6ScenePaletteLight.DrawnNote[1..]} " +
                $"({Bs6ScenePaletteLight.RuleId}, environment {environment.Id}, states " +
                $"{string.Join(", ", environment.States.Select(static state => state.Id))}): " +
                $"{environment.Placements.Count:N0} placement record(s), {_rampTables.Count:N0} ramp table(s), " +
                $"{environment.Images.Count:N0} index image(s); read through the drawn streams at each triangle's " +
                $"centroid, the programs give the baked rule's L on {_planeChecks.Count - _planesDiffering:N0} of " +
                $"{_planeChecks.Count:N0} programmed plane placement(s) ({_checkedTriangles:N0} triangle(s); " +
                $"{_planesWithoutTriangles:N0} plane placement(s) draw no triangle); {fallbacks}")));
        }
        else if (PaletteLightRefusal is { } refusal)
        {
            diagnostics.Add(Bs6SceneDiagnostics.Create(Bs6SceneDiagnostics.PaletteLight,
                "not drawn by palette light programs, so the baked variants draw it as before: " + refusal));
        }

        return diagnostics;
    }

    /// <summary>What the read does not apply: the variants' omissions, the programs', or an export's.</summary>
    private string Omissions => (DrawsPrograms, Export) switch
    {
        (true, _) => ProgramOmissionsNote,
        (_, true) => ExportOmissionsNote,
        _ => OmissionsNote,
    };

    /// <summary>
    ///     The export's light row (LIT-EXPORT design 5.5, <see cref="ClassicExportLight.BakedRow" />): the default state
    ///     baked at the static moment, the stages it drops (<see cref="ExportDropped" />) and the triangles counted so far
    ///     (<see cref="ExportTriangles" />); nothing is approximated with a proved bound, and the observed difference of
    ///     the faces without one is not measured here (stated in the description).
    /// </summary>
    /// <param name="stateDescription">The level and its LEVELS.TXT line in words.</param>
    /// <returns>The row.</returns>
    /// <exception cref="InvalidOperationException">The read is not an export.</exception>
    public SceneDiagnostic ExportRow(string stateDescription)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateDescription);
        if (!Export)
        {
            throw new InvalidOperationException("Only an export read has an export light row.");
        }

        return ClassicExportLight.BakedRow(Bs6ScenePaletteLight.DefaultState,
            stateDescription + "; a face a light registers on takes the row at its centroid and a flat the row at its " +
            "anchor (design A3; the observed difference of the per-pixel light is not measured here, so the 0 below " +
            "is not a measurement)",
            ExportDropped, _exportExact, 0, _exportUnsupported, 0, 0);
    }

    /// <summary>
    ///     An export's materials and samplers (see the type remarks): every unlit material bound to a lit variant (an image
    ///     whose derivation is <see cref="RecipeId" />) samples a Nearest copy of its sampler (same wraps, no anisotropy),
    ///     found in the list or appended once; every other material and sampler is kept at its index.
    /// </summary>
    /// <param name="materials">The composed scene's materials (after <see cref="Bs6SceneLightBindings.Share" />).</param>
    /// <param name="images">The composed scene's images.</param>
    /// <param name="samplers">The composed scene's samplers.</param>
    /// <returns>The materials and the samplers.</returns>
    public static (IReadOnlyList<SceneMaterial> Materials, IReadOnlyList<SceneSampler> Samplers) NearestSamplers(
        IReadOnlyList<SceneMaterial> materials, IReadOnlyList<SceneImage> images, IReadOnlyList<SceneSampler> samplers)
    {
        ArgumentNullException.ThrowIfNull(materials);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(samplers);
        var outMaterials = materials.ToArray();
        var outSamplers = samplers.ToList();
        for (var m = 0; m < outMaterials.Length; m++)
        {
            var material = outMaterials[m];
            if (material is not { Unlit: true, Source: null, Texture: { } texture } || texture.ImageIndex < 0 ||
                texture.ImageIndex >= images.Count ||
                images[texture.ImageIndex].Source is not
                    { Origin: SceneImageOrigin.Derived, Derivation.Recipe: RecipeId } ||
                texture.SamplerIndex < 0 || texture.SamplerIndex >= samplers.Count)
            {
                continue;
            }

            var read = samplers[texture.SamplerIndex];
            var nearest = new SceneSampler(read.WrapU, read.WrapV, SceneTextureFilter.Nearest,
                SceneTextureFilter.Nearest);
            var index = outSamplers.IndexOf(nearest);
            if (index < 0)
            {
                outSamplers.Add(nearest);
                index = outSamplers.Count - 1;
            }

            if (index != texture.SamplerIndex)
            {
                outMaterials[m] = Bs6SceneLitMaterials.With(material, material.Name,
                    texture with { SamplerIndex = index }, true);
            }
        }

        return (outMaterials, outSamplers);
    }

    /// <summary>
    ///     The level's point lights a placement's mesh lists, in its frame: none, when <paramref name="gated" />, if no face
    ///     can register one at the line's ambient (the census's shortcut); every listed light otherwise (a placement record,
    ///     whose faces may register under another state's ambient).
    /// </summary>
    private BattlespireListedLight[] ListedLights(Bs6ScenePlaneLayout layout, Bs6Object placed, bool gated = true)
    {
        if (PointLights.Count == 0 || (gated && Light.Ambient >= BsiLightRamp.MaximumLight))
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

    /// <summary>
    ///     Counts one placement's lit planes in an export's triangles (see <see cref="ExportTriangles" />): each plane of a
    ///     layout primitive the placed document draws through a lit variant, by the triangles of its own vertex range in
    ///     the shape, exact when its light is constant, without a proved bound when lights register on it.
    /// </summary>
    private void CountExport(Bs6SceneLitMesh mesh, Bs6ScenePlaneLayout layout, ModelDocument document,
        bool[] varies)
    {
        if (!_planeTriangles.TryGetValue(mesh, out var triangles))
        {
            triangles = PlaneTriangles(mesh.Shape, layout);
            _planeTriangles.Add(mesh, triangles);
        }

        var primitives = document.Meshes[0].Primitives;
        var plane = 0;
        for (var i = 0; i < layout.Primitives.Count; i++)
        {
            var spans = layout.Primitives[i].Count;
            var lit = i < primitives.Count && primitives[i].MaterialIndex is { } index && index >= 0 &&
                      index < document.Materials.Count && DrawsVariant(document, document.Materials[index]);
            for (var s = 0; s < spans; s++, plane++)
            {
                if (!lit)
                {
                    continue;
                }

                if (varies[plane])
                {
                    _exportUnsupported += triangles[plane];
                }
                else
                {
                    _exportExact += triangles[plane];
                }
            }
        }
    }

    /// <summary>Whether a material of a placed document draws a lit variant (an unlit material over a derived variant).</summary>
    private static bool DrawsVariant(ModelDocument document, SceneMaterial material)
    {
        return material is { Unlit: true, Source: null, Texture: { } texture } && texture.ImageIndex >= 0 &&
               texture.ImageIndex < document.Images.Count &&
               document.Images[texture.ImageIndex].Source is
                   { Origin: SceneImageOrigin.Derived, Derivation.Recipe: RecipeId };
    }

    /// <summary>
    ///     Per drawn plane in layout order, the triangles of the shape's primitive whose three corners lie in the plane's
    ///     vertex range (as <see cref="CheckPlane" /> takes a plane's triangles).
    /// </summary>
    private static int[] PlaneTriangles(ModelDocument shape, Bs6ScenePlaneLayout layout)
    {
        var counts = new int[layout.PlaneCount];
        var primitives = shape.Meshes[0].Primitives;
        var plane = 0;
        for (var i = 0; i < layout.Primitives.Count; i++)
        {
            foreach (var span in layout.Primitives[i])
            {
                if (i < primitives.Count)
                {
                    var indices = primitives[i].Indices;
                    var end = span.FirstVertex + span.VertexCount;
                    for (var t = 0; t + 2 < indices.Count; t += 3)
                    {
                        if (indices[t] >= span.FirstVertex && indices[t] < end && indices[t + 1] >= span.FirstVertex &&
                            indices[t + 1] < end && indices[t + 2] >= span.FirstVertex && indices[t + 2] < end)
                        {
                            counts[plane]++;
                        }
                    }
                }

                plane++;
            }
        }

        return counts;
    }

    /// <summary>The row each drawn plane of one placement draws, in layout order, counted in the census.</summary>
    /// <param name="layout">The mesh's plane layout.</param>
    /// <param name="placed">The placement.</param>
    /// <param name="varies">
    ///     When given, set per drawn plane in layout order when lights register on it (its light varies over the face).
    /// </param>
    private int[] Rows(Bs6ScenePlaneLayout layout, Bs6Object placed, bool[]? varies = null)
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
                        if (varies is not null)
                        {
                            varies[index] = true;
                        }
                    }
                }

                Census.AddPlane(row, baseRow, count);
                rows[index] = row;
                index++;
            }
        }

        return rows;
    }

    /// <summary>
    ///     Builds the read's palette light environment once every placement and flat is placed (see the type remarks), and
    ///     checks every programmed plane through the drawn document (<see cref="CheckPlane" />); null for a read that draws
    ///     no program.
    /// </summary>
    /// <returns>The environment, or null.</returns>
    /// <exception cref="ArgumentException">The environment does not build (more than 4,096 placement records).</exception>
    public ScenePaletteLightEnvironment? BuildEnvironment()
    {
        if (_program is null || _environmentId is null)
        {
            return null;
        }

        var environment = Bs6ScenePaletteLight.Environment(_environmentId, _program, Light.Ambient, PointLights,
            _rampTables.Values, _placements, _programImages.Values.Select(static image => image.Index));
        Environment = environment;
        var evaluator = new ScenePaletteLightEvaluator(environment);
        var row = Bs6ScenePaletteLight.FaceProgram(environment.Id, new string('0', 64), "unused", false).Row;
        _planesDiffering = 0;
        _checkedTriangles = 0;
        _planesWithoutTriangles = 0;
        foreach (var check in _planeChecks)
        {
            var (triangles, differing) = CheckPlane(evaluator, row, check.Primitive, check.Placement, check.Registered,
                check.Span, check.Listed, check.Registration, Light.Ambient);
            _checkedTriangles += triangles;
            if (differing > 0)
            {
                _planesDiffering++;
            }
            else if (triangles == 0)
            {
                _planesWithoutTriangles++;
            }
        }

        return environment;
    }

    /// <summary>
    ///     Checks one programmed plane of one placement through the drawn document: every triangle of the plane (its three
    ///     corners in the plane's vertex range) is evaluated at its centroid, the position interpolated from its three
    ///     <see cref="Bs6ScenePaletteLight.PositionStream" /> values, with b read from its
    ///     <see cref="Bs6ScenePaletteLight.LightByteStream" /> value and its five ordinals from the record's stream at
    ///     5 t, and must give the light the baked rule gives at that point from the plane's own header byte and
    ///     registration (<see cref="BattlespirePointLighting.Sample" />, 0x3F00 at full light), the point lying in the
    ///     plane's face sphere (so an unscaled position stream fails even where no light reaches).
    /// </summary>
    /// <param name="evaluator">The environment's evaluator.</param>
    /// <param name="row">The face program's row.</param>
    /// <param name="primitive">The drawn (programmed) primitive.</param>
    /// <param name="placement">The placement's record.</param>
    /// <param name="registered">The record's registered light stream of the primitive.</param>
    /// <param name="span">The plane, as the record's layout gives it.</param>
    /// <param name="listed">The lights the placement lists, in its frame.</param>
    /// <param name="registration">The lights the plane registers, positions in <paramref name="listed" />, in order.</param>
    /// <param name="ambient">The default state's A.</param>
    /// <returns>The plane's triangles checked, and how many of them disagree.</returns>
    public static (int Triangles, int Differing) CheckPlane(ScenePaletteLightEvaluator evaluator,
        ScenePaletteLightRow row, ScenePrimitive primitive, ScenePaletteLightPlacement placement,
        ScenePaletteLightPlacementStream registered, Bs6ScenePlaneSpan span, BattlespireListedLight[] listed,
        int[] registration, int ambient)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(primitive);
        ArgumentNullException.ThrowIfNull(placement);
        ArgumentNullException.ThrowIfNull(registered);
        ArgumentNullException.ThrowIfNull(listed);
        ArgumentNullException.ThrowIfNull(registration);
        var bytes = primitive.Attributes.FirstOrDefault(static stream =>
            string.Equals(stream.Name, Bs6ScenePaletteLight.LightByteStream, StringComparison.Ordinal));
        var positions = primitive.Attributes.FirstOrDefault(static stream =>
            string.Equals(stream.Name, Bs6ScenePaletteLight.PositionStream, StringComparison.Ordinal));
        var components = Bs6ScenePaletteLight.RegisteredComponents;
        var faceLight = BattlespireLevelLight.FaceLight(span.LightByte, ambient);
        var first = span.FirstVertex;
        var end = span.FirstVertex + span.VertexCount;
        var center = span.Sphere.Center;
        var magnitude = MathF.Max(MathF.Abs(center.X), MathF.Max(MathF.Abs(center.Y), MathF.Abs(center.Z)));
        var reach = span.Sphere.Radius * (1f + SphereTolerance) + SphereSlack * (1f + magnitude);
        var indices = primitive.Indices;
        var checkedTriangles = 0;
        var differing = 0;
        for (var t = 0; t + 2 < indices.Count; t += 3)
        {
            var (a, b, c) = (indices[t], indices[t + 1], indices[t + 2]);
            if (a < first || a >= end || b < first || b >= end || c < first || c >= end)
            {
                continue;
            }

            checkedTriangles++;
            var triangle = t / 3;
            if (bytes is null || positions is null || triangle >= bytes.Count || a >= positions.Count ||
                b >= positions.Count || c >= positions.Count || registered.Components != components ||
                (triangle + 1) * components > registered.Values.Count)
            {
                differing++;
                continue;
            }

            var lightByte = BinaryPrimitives.ReadInt32LittleEndian(bytes.GetTupleBytes(triangle));
            var point = (StreamPosition(positions, a) + StreamPosition(positions, b) + StreamPosition(positions, c)) / 3f;
            var ordinals = new int[components];
            for (var k = 0; k < components; k++)
            {
                ordinals[k] = registered.Values[triangle * components + k];
            }

            var expected = faceLight >= BsiLightRamp.MaximumLight
                ? BsiLightRamp.MaximumLight
                : registration.Length > 0
                    ? BattlespirePointLighting.Sample(listed, registration, point, faceLight)
                    : faceLight;
            var input = new ScenePaletteLightPoint(point, 0f, Vector3.Zero, (stream, component) => stream.Name switch
            {
                Bs6ScenePaletteLight.LightByteStream => lightByte,
                Bs6ScenePaletteLight.PositionStream => component switch
                {
                    0 => point.X,
                    1 => point.Y,
                    _ => point.Z
                },
                _ => ordinals[component]
            }, placement);
            if ((point - center).LengthSquared() > reach * reach || evaluator.Light(row, input, 0) != expected)
            {
                differing++;
            }
        }

        return (checkedTriangles, differing);
    }

    /// <summary>One vertex of a Float32 x3 Vertex stream.</summary>
    private static Vector3 StreamPosition(SceneAttributeStream stream, int vertex)
    {
        var bytes = stream.GetTupleBytes(vertex);
        return new Vector3(BinaryPrimitives.ReadSingleLittleEndian(bytes),
            BinaryPrimitives.ReadSingleLittleEndian(bytes[4..]), BinaryPrimitives.ReadSingleLittleEndian(bytes[8..]));
    }

    /// <summary>A mesh's programmed document, built once; null (named in the fallbacks) when it cannot be programmed.</summary>
    private ProgrammedMesh? Programmed(Bs6SceneLitMesh mesh, Bs6ScenePlaneLayout layout,
        CancellationToken cancellationToken)
    {
        if (_programmedMeshes.TryGetValue(mesh, out var known))
        {
            return known;
        }

        var built = BuildProgrammed(mesh, layout, out var reason, cancellationToken);
        if (built is null && reason is not null)
        {
            _programFallbacks.Add(mesh.Shape.Name + ": " + reason);
        }

        _programmedMeshes.Add(mesh, built);
        return built;
    }

    /// <summary>
    ///     Builds the programmed document of one mesh (see the type remarks): each textured primitive gets its program's
    ///     material over a key-faithful index image, a triangle face list with the plane header byte and plane ordinal per
    ///     triangle and the mesh-frame position per vertex; solid and unbound primitives stay as read. Null with no reason
    ///     when nothing in the mesh is textured (the variants draw it as read too), null with a reason when a textured
    ///     primitive cannot be programmed.
    /// </summary>
    private ProgrammedMesh? BuildProgrammed(Bs6SceneLitMesh mesh, Bs6ScenePlaneLayout layout, out string? reason,
        CancellationToken cancellationToken)
    {
        var shape = mesh.Shape;
        var tally = new Bs6SceneLightTally();
        var edit = new Bs6SceneLightEdit(shape);
        var primitives = new List<ProgrammedPrimitive>();
        for (var i = 0; i < layout.Primitives.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var spans = layout.Primitives[i];
            if (spans.Count == 0)
            {
                continue;
            }

            var source = SourceOf(shape, i, layout.Keys[i].Key, spans.Count, tally);
            if (source is null)
            {
                continue;
            }

            if (ProgramMaterial(shape, edit, i, source, ColorKeyed(shape, source), false, out reason) is not
                { } material)
            {
                return null;
            }

            edit.SetMaterial(i, material);
            var (primitive, triangleSpans) = ProgrammedPrimitiveOf(edit.Primitives[i], spans);
            edit.SetPrimitive(i, primitive);
            Count(tally, source, spans.Count);
            primitives.Add(new ProgrammedPrimitive(i, triangleSpans));
        }

        reason = null;
        return primitives.Count == 0
            ? null
            : new ProgrammedMesh(Keep(edit.Build(), tally), shape.Meshes[0].Name, primitives);
    }

    /// <summary>
    ///     The programmed material of one primitive: its program over the texture's index image (texel 0 keyed when asked),
    ///     the read sampler and sidedness, a flat's program when <paramref name="flat" />; null with a reason when the read
    ///     binding is not the route's (another coordinate set or a texture transform) or the image does not re-encode.
    /// </summary>
    private SceneMaterial? ProgramMaterial(ModelDocument shape, Bs6SceneLightEdit edit, int index, LitSource source,
        bool keyed, bool flat, out string? reason)
    {
        var read = shape.Materials[index];
        if (source.Texture.TextureCoordinateSet != 0 || source.Texture.Transform is not null)
        {
            reason = read.Name + " samples another texture coordinate set or a transform, which a program does not read";
            return null;
        }

        if (ProgramImageOf(source, keyed, out reason) is not { } image)
        {
            return null;
        }

        if (RampTableOf(source.Binding) is not { } table)
        {
            reason = read.Name + "'s ramp table is not retained";
            return null;
        }

        var key = image.Keyed ? "palette-light/key0" : "palette-light";
        if (!edit.TryGetVariantImage(source.Image, key, 0, out var imageIndex))
        {
            imageIndex = edit.AddVariantImage(source.Image, key, 0,
                new SceneImage(edit.Images[source.Image].Name + Bs6ScenePaletteLight.Suffix, image.Png));
        }

        var program = flat
            ? Bs6ScenePaletteLight.FlatProgram(_environmentId!, image.Digest, table)
            : Bs6ScenePaletteLight.FaceProgram(_environmentId!, image.Digest, table, image.Keyed);
        return ScenePaletteLightMaterials.Create(read.Name + Bs6ScenePaletteLight.Suffix,
            new SceneTextureBinding(imageIndex, source.Texture.SamplerIndex), program, read.DoubleSided);
    }

    /// <summary>
    ///     A primitive as a program reads it: the same vertices and triangles, a face list that is exactly the triangle list,
    ///     and per triangle its plane's header byte (<see cref="Bs6ScenePaletteLight.LightByteStream" />) and plane ordinal
    ///     (<see cref="XnGineModelGeometry.PlaneAttributeName" />), per vertex its mesh-frame position. The polygon face list
    ///     and the per-corner stored UV stream (export fidelity only; the world view drops them) are not carried. A plane owns
    ///     its vertices (one per stored corner), so no vertex is shared by two planes and none is added (SA-8: no value read
    ///     before the clamp varies inside a plane).
    /// </summary>
    private static (ScenePrimitive Primitive, int[] TriangleSpans) ProgrammedPrimitiveOf(ScenePrimitive primitive,
        IReadOnlyList<Bs6ScenePlaneSpan> spans)
    {
        var owners = Bs6ScenePlaneLayout.VertexOwners(spans, primitive.Vertices.Count);
        var indices = primitive.Indices;
        var triangles = indices.Count / 3;
        var triangleSpans = new int[triangles];
        var lightBytes = new int[triangles];
        var planes = new int[triangles];
        for (var t = 0; t < triangles; t++)
        {
            var span = owners[indices[t * 3]];
            triangleSpans[t] = span;
            lightBytes[t] = spans[span].LightByte;
            planes[t] = spans[span].Plane;
        }

        var programmed = new ScenePrimitive(primitive.Name, primitive.Vertices, indices, primitive.MaterialIndex,
            primitive.ColorEncoding, extrasJson: primitive.ExtrasJson, normalMode: primitive.NormalMode)
        {
            Faces = new SceneFaceList(Enumerable.Repeat(3, triangles), indices),
            PointIndices = primitive.PointIndices,
            Attributes =
            [
                Bs6ScenePaletteLight.FaceStream(Bs6ScenePaletteLight.LightByteStream,
                    Bs6ScenePaletteLight.LightByteSemantic, lightBytes),
                Bs6ScenePaletteLight.FaceStream(XnGineModelGeometry.PlaneAttributeName,
                    XnGineModelGeometry.PlaneAttributeSemantic, planes),
                Bs6ScenePaletteLight.PositionStreamOf(primitive.Vertices)
            ],
            Purpose = primitive.Purpose,
            NormalProvenance = primitive.NormalProvenance
        };
        return (programmed, triangleSpans);
    }

    /// <summary>
    ///     Records one programmed placement: the lights its mesh lists (every one, whatever the line's ambient, so a face
    ///     registers under another state's), per triangle the lights its plane registers in registration order, and per
    ///     plane the check <see cref="BuildEnvironment" /> runs through the drawn document. GAME.EXE registers each frame,
    ///     for faces below 0x3F00 only (<c>sub_8d000</c>); the record registers every face, which draws the same, because
    ///     the program adds nothing at 0x3F00 and a state that lowers A brings the faces that drop below it into
    ///     registration as GAME.EXE's per-frame walk does.
    /// </summary>
    private void Record(ProgrammedMesh programmed, Bs6ScenePlaneLayout layout, Bs6Object placed, int ordinal)
    {
        var listed = ListedLights(layout, placed, false);
        Span<int> registered = stackalloc int[BattlespirePointLighting.MaximumRegistered];
        var streams = new List<ScenePaletteLightPlacementStream>(programmed.Primitives.Count);
        var planes = new List<(ScenePrimitive Primitive, ScenePaletteLightPlacementStream Stream, Bs6ScenePlaneSpan Span,
            int[] Registration)>();
        foreach (var primitive in programmed.Primitives)
        {
            var spans = layout.Primitives[primitive.Index];
            var ordinals = new int[spans.Count][];
            var registrations = new int[spans.Count][];
            for (var s = 0; s < spans.Count; s++)
            {
                var count = BattlespirePointLighting.Register(listed, spans[s].Sphere, registered);
                var lights = new int[Bs6ScenePaletteLight.RegisteredComponents];
                Array.Fill(lights, -1);
                registered[..count].CopyTo(lights);
                ordinals[s] = lights;
                registrations[s] = registered[..count].ToArray();
            }

            var values = new int[primitive.TriangleSpans.Length * Bs6ScenePaletteLight.RegisteredComponents];
            for (var t = 0; t < primitive.TriangleSpans.Length; t++)
            {
                ordinals[primitive.TriangleSpans[t]].CopyTo(values, t * Bs6ScenePaletteLight.RegisteredComponents);
            }

            var stream = new ScenePaletteLightPlacementStream(programmed.MeshName, primitive.Index,
                Bs6ScenePaletteLight.RegisteredStream, Bs6ScenePaletteLight.RegisteredComponents, values);
            streams.Add(stream);
            var drawn = programmed.Document.Meshes[0].Primitives[primitive.Index];
            for (var s = 0; s < spans.Count; s++)
            {
                planes.Add((drawn, stream, spans[s], registrations[s]));
            }
        }

        var record = new ScenePaletteLightPlacement(Bs6ScenePaletteLight.PlacementInstance(ordinal), 0,
            listed.Select(static light => Bs6ScenePaletteLight.ToLight(light.Light, light.Local)), streams);
        _placements.Add(record);
        foreach (var plane in planes)
        {
            _planeChecks.Add(new PlaneCheck(record, plane.Primitive, plane.Stream, plane.Span, listed,
                plane.Registration));
        }
    }

    /// <summary>A sprite's programmed document, built once; null (named in the fallbacks) when it cannot be programmed.</summary>
    private ModelDocument? ProgrammedFlat(ModelDocument shape)
    {
        if (_programmedFlats.TryGetValue(shape, out var known))
        {
            return known;
        }

        ModelDocument? built = null;
        string? reason = null;
        var tally = new Bs6SceneLightTally { IsSprite = true };
        if (shape.Meshes.Count != 1 || shape.Materials.Count != 1)
        {
            reason = "it is not one quad with one material";
        }
        else if (SourceOf(shape, 0, null, 1, tally) is { } source)
        {
            var edit = new Bs6SceneLightEdit(shape);

            // GAME.EXE's FLAT span routines skip texel 0 on every flat (lighting doc section 5).
            if (ProgramMaterial(shape, edit, 0, source, true, true, out reason) is { } material)
            {
                edit.SetMaterial(0, material);
                Count(tally, source, 1);
                built = Keep(edit.Build(), tally);
            }
        }

        if (built is null && reason is not null)
        {
            _programFallbacks.Add(shape.Name + ": " + reason);
        }

        _programmedFlats.Add(shape, built);
        return built;
    }

    /// <summary>
    ///     Whether a texture keys texel 0: its BSI image 0's BHDR +8 bit 0 (the color key), read once per texture. Image 0
    ///     is the image the mesh path draws (<see cref="BattlespireTextureResolver" />); which BHDR GAME.EXE's span
    ///     routines take the bit from on an entry of several images is not traced (Assumed; the native row's
    ///     <c>colorKey</c> says so, and <c>BattlespirePaletteLightRetailTests</c> counts the retail entries whose images
    ///     disagree on the bit).
    /// </summary>
    private bool ColorKeyed(ModelDocument shape, LitSource source)
    {
        var texture = source.Binding.Texture;
        if (_colorKeys.TryGetValue(texture, out var known))
        {
            return known;
        }

        var image = shape.Images[source.Image];
        var keyed = false;
        if (image.Source?.Original is { } original &&
            string.Equals(original.Container, XnGineModelTextures.BsiContainer, StringComparison.Ordinal))
        {
            try
            {
                var file = BsiFile.Parse(original.CopyContent(), image.Name);
                keyed = file.Images.Count > 0 && (file.Images[0].Flags & ColorKeyFlag) != 0;
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException)
            {
                keyed = false;
            }
        }

        _colorKeys.Add(texture, keyed);
        return keyed;
    }

    /// <summary>
    ///     A texture's base image for a program: its read PNG's indices exactly, its PLTE as read (row 31, the HICL), alpha 0 at
    ///     index 0 when keyed and 255 everywhere else, so the stock fallback keys exactly the texels the program discards;
    ///     produced once per texture and key, decoded once for the environment.
    /// </summary>
    private ProgramImage? ProgramImageOf(LitSource source, bool keyed, out string? reason)
    {
        var key = source.Binding.Texture + (keyed ? "|key0" : "|opaque");
        if (_programImages.TryGetValue(key, out var known))
        {
            reason = null;
            return known;
        }

        try
        {
            var read = ScenePaletteIndexImage.Decode(source.Png.Content);
            var palette = read.Palette.Select((entry, index) =>
                entry with { A = keyed && index == 0 ? (byte)0 : (byte)255 }).ToArray();
            var png = ScenePaletteIndexImage.EncodePng(read.Width, read.Height, read.Indices, palette);
            var image = new ProgramImage(png, Convert.ToHexStringLower(SHA256.HashData(png)),
                ScenePaletteIndexImage.Decode(png), keyed);
            _programImages.Add(key, image);
            reason = null;
            return image;
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException)
        {
            reason = source.Binding.Name + " does not re-encode as an index image: " + error.Message;
            return null;
        }
    }

    /// <summary>The table id of a binding's ramp (its own HTBL, or the one it inherits), added to the environment once.</summary>
    private string? RampTableOf(Bs6SceneRampBinding binding)
    {
        if (binding.RampIdentity is not { } identity || !_htbl.TryGetValue(identity, out var htbl))
        {
            return null;
        }

        var id = Bs6ScenePaletteLight.RampTableId(identity);
        if (!_rampTables.ContainsKey(id))
        {
            _rampTables.Add(id, Bs6ScenePaletteLight.RampTable(id, htbl));
        }

        return id;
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

        // GAME.EXE's FLAT span routines skip texel 0 on every flat (lighting doc section 5): an export keys it.
        var keyed = Export;
        if (Variant(source, row, keyed) is null)
        {
            tally.NoRampPlanes = 1;
            return Keep(shape, tally);
        }

        edit.SetMaterial(0, LitMaterial(edit, 0, source, row, keyed));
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
        var (ramp, table, malformed) = OwnRamp(palette);
        if (malformed)
        {
            tally.NoRampPlanes += planes;
            return null;
        }

        var texture = image.Name + ":" + (source.Original?.Sha256 ?? png.Sha256);
        if (table is not null)
        {
            _htbl.TryAdd(texture, table);
        }

        var bound = _inheritance.Bind(texture, image.Name, ramp, table?.Location);
        if (bound.Ramp is null || bound.RampIdentity is null)
        {
            tally.NoRampPlanes += planes;
            return null;
        }

        return new LitSource(binding.ImageIndex, binding, png, descriptor, bound);
    }

    /// <summary>A palette's own HTBL rows and its retained table; malformed when it carries an HTBL that is not 8,192 bytes.</summary>
    private static (BsiLightRamp? Ramp, ScenePaletteTable? Table, bool Malformed) OwnRamp(ScenePalette? palette)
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
                return (ramp, table, false);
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

        // An export keys texel 0 where GAME.EXE's span routines do: the texture's color key (BHDR +8 bit 0).
        var keyed = Export && ColorKeyed(edit.Source, source);
        if (distinct.Any(row => Variant(source, row, keyed) is null))
        {
            return false;
        }

        if (distinct.Count == 1)
        {
            edit.SetMaterial(index, LitMaterial(edit, index, source, distinct[0], keyed));
            return true;
        }

        var primitive = edit.Primitives[index];
        for (var r = 0; r < distinct.Count; r++)
        {
            var row = distinct[r];
            var material = LitMaterial(edit, index, source, row, keyed);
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

    /// <summary>
    ///     The read material, unlit and bound to its texture's variant at a row, every other property kept; Mask at 0.5
    ///     when the variant keys texel 0 (an export's, see the type remarks).
    /// </summary>
    private SceneMaterial LitMaterial(Bs6SceneLightEdit edit, int index, LitSource source, int row, bool keyed)
    {
        var read = edit.Source.Materials[index];
        var image = VariantImage(edit, source, row, keyed);
        var lit = Bs6SceneLitMaterials.With(read, read.Name + Suffix(row), source.Texture with { ImageIndex = image },
            true);
        return keyed ? Masked(lit) : lit;
    }

    /// <summary>A material with alpha mode Mask at cutoff 0.5, every other property kept.</summary>
    private static SceneMaterial Masked(SceneMaterial source)
    {
        return new SceneMaterial(source.Name, source.BaseColor, source.Texture, SceneAlphaMode.Mask, 0.5f,
            source.DoubleSided, source.Unlit, source.ExtrasJson)
        {
            LightingModel = source.LightingModel,
            Source = source.Source,
            RenderState = source.RenderState,
            NormalTexture = source.NormalTexture,
            NormalScale = source.NormalScale,
            MetallicRoughnessTexture = source.MetallicRoughnessTexture,
            MetallicFactor = source.MetallicFactor,
            RoughnessFactor = source.RoughnessFactor,
            IndexOfRefraction = source.IndexOfRefraction,
            TransmissionFactor = source.TransmissionFactor,
            TransmissionTexture = source.TransmissionTexture,
            ClearcoatFactor = source.ClearcoatFactor,
            ClearcoatRoughnessFactor = source.ClearcoatRoughnessFactor,
            ClearcoatTexture = source.ClearcoatTexture,
            ClearcoatRoughnessTexture = source.ClearcoatRoughnessTexture,
            ClearcoatNormalTexture = source.ClearcoatNormalTexture,
            ClearcoatNormalScale = source.ClearcoatNormalScale,
            SpecularTexture = source.SpecularTexture,
            SpecularFactor = source.SpecularFactor,
            SpecularColorTexture = source.SpecularColorTexture,
            SpecularColorFactor = source.SpecularColorFactor,
            OcclusionTexture = source.OcclusionTexture,
            OcclusionStrength = source.OcclusionStrength,
            EmissiveTexture = source.EmissiveTexture,
            EmissiveFactor = source.EmissiveFactor,
            EmissiveStrength = source.EmissiveStrength
        };
    }

    /// <summary>The document's variant image of a texture at a row (keyed or not), added once.</summary>
    private int VariantImage(Bs6SceneLightEdit edit, LitSource source, int row, bool keyed)
    {
        var ramp = source.Binding.RampIdentity! + (keyed ? "|key0" : string.Empty);
        if (edit.TryGetVariantImage(source.Image, ramp, row, out var known))
        {
            return known;
        }

        var variant = Variant(source, row, keyed) ??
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
        if (keyed)
        {
            details["texel0"] = "transparent";
        }

        var reason = source.Binding.Inherited
            ? string.Create(culture,
                $"GAME.EXE draws {source.Binding.Name} at HTBL row {row} through {source.Binding.RampSource}'s ramp, the " +
                $"last texture with an HTBL loaded before it (it carries none)")
            : string.Create(culture, $"GAME.EXE draws {source.Binding.Name} at HTBL row {row} of its own ramp");
        if (keyed)
        {
            reason += "; texel 0 is transparent, as GAME.EXE's span routines skip it (the texture's color key, or a flat)";
        }
        var derivation = new SceneImageDerivation(RecipeId, [source.Image], details.ToJsonString(), reason, variant.Png,
            variant.Descriptor);
        var imageSource = new SceneImageSource(XnGineModelTextures.BsiContainer, variant.Descriptor, null,
            derivation: derivation, origin: SceneImageOrigin.Derived);
        return edit.AddVariantImage(source.Image, ramp, row,
            new SceneImage(edit.Images[source.Image].Name + Suffix(row), imageSource));
    }

    /// <summary>
    ///     The read's variant of a texture through its ramp at a row, produced once; null when it cannot be. A keyed variant
    ///     (an export's, see the type remarks) is the same indices and row palette with alpha 0 at index 0 (tRNS) and alpha
    ///     meaning Coverage; an unkeyed one keeps every byte but the PLTE.
    /// </summary>
    private Bs6SceneLightVariant? Variant(LitSource source, int row, bool keyed)
    {
        var key = source.Binding.Texture + "|" + source.Binding.RampIdentity + "|" +
                  row.ToString(CultureInfo.InvariantCulture) + (keyed ? "|key0" : string.Empty);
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
            png = keyed ? KeyedPng(source.Png.Content, plte) : IndexedPngPalette.Replace(source.Png.Content, plte);
        }
        catch (Exception error) when (error is InvalidDataException or ArgumentException)
        {
            _variantFailures.Add(source.Binding.Name + Suffix(row) + ": " + error.Message);
            return null;
        }

        var variant = new Bs6SceneLightVariant(source.Binding.Texture, row,
            new SceneImagePayload(XnGineModelTextures.PngContainer, png),
            keyed ? KeyedDescriptor(source.Descriptor) : source.Descriptor);
        _variants.Add(key, variant);
        return variant;
    }

    /// <summary>
    ///     A keyed variant's PNG: the read PNG's indices exactly (decoded without expanding to color), the row's RGB per
    ///     entry, alpha 0 at index 0 and 255 everywhere else (so its tRNS keys exactly index 0).
    /// </summary>
    /// <exception cref="InvalidDataException">The read PNG is not an admitted palettized PNG.</exception>
    /// <exception cref="ArgumentException">The row palette is shorter than the read palette.</exception>
    private static byte[] KeyedPng(ReadOnlySpan<byte> png, byte[] plte)
    {
        var read = ScenePaletteIndexImage.Decode(png);
        if (read.Palette.Count * 3 > plte.Length)
        {
            throw new ArgumentException("The row palette is shorter than the read image's palette.", nameof(plte));
        }

        var palette = new ScenePaletteEntry[read.Palette.Count];
        for (var i = 0; i < palette.Length; i++)
        {
            var alpha = i == 0 ? (byte)0 : (byte)255;
            palette[i] = new ScenePaletteEntry(plte[i * 3], plte[i * 3 + 1], plte[i * 3 + 2], alpha);
        }

        return ScenePaletteIndexImage.EncodePng(read.Width, read.Height, read.Indices, palette);
    }

    /// <summary>A variant descriptor whose alpha is the color key's coverage, every other field kept.</summary>
    private static SceneTextureDescriptor KeyedDescriptor(SceneTextureDescriptor read)
    {
        return new SceneTextureDescriptor(read.Width, read.Height, read.Depth, read.ArrayLayers, read.IsCube,
            read.MipLevels, read.PixelFormatNamespace, read.PixelFormatCode, read.BitsPerPixel, read.Channels,
            read.Compression, read.ColorSpace, read.ColorSpaceProvenance, read.ColorSpaceEvidence,
            SceneAlphaMeaning.Coverage, read.Layout);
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

    /// <summary>A mesh's programmed document, its mesh's name and its programmed primitives.</summary>
    /// <param name="Document">The programmed document, shared by every placement of the mesh.</param>
    /// <param name="MeshName">The document's mesh name, which the placement records' streams name.</param>
    /// <param name="Primitives">The programmed primitives.</param>
    private sealed record ProgrammedMesh(ModelDocument Document, string MeshName,
        IReadOnlyList<ProgrammedPrimitive> Primitives);

    /// <summary>A programmed primitive and the plane span each of its triangles lies in.</summary>
    /// <param name="Index">The primitive's index in the mesh (and its material's).</param>
    /// <param name="TriangleSpans">Per triangle, its span in the layout's spans of the primitive.</param>
    private sealed record ProgrammedPrimitive(int Index, int[] TriangleSpans);

    /// <summary>A texture's program base image.</summary>
    /// <param name="Png">The PNG.</param>
    /// <param name="Digest">Its lowercase SHA-256.</param>
    /// <param name="Index">Its decoded indices, for the environment.</param>
    /// <param name="Keyed">Whether index 0 is transparent.</param>
    private sealed record ProgramImage(byte[] Png, string Digest, ScenePaletteIndexImage Index, bool Keyed);

    /// <summary>One programmed plane of one placement, as <see cref="CheckPlane" /> checks it.</summary>
    /// <param name="Placement">The placement's record.</param>
    /// <param name="Primitive">The drawn (programmed) primitive the plane lies in.</param>
    /// <param name="Registered">The record's registered light stream of that primitive.</param>
    /// <param name="Span">The plane, as the record's layout gives it.</param>
    /// <param name="Listed">The lights the placement lists, in its frame.</param>
    /// <param name="Registration">The lights the plane registers, positions in <paramref name="Listed" />.</param>
    private sealed record PlaneCheck(
        ScenePaletteLightPlacement Placement,
        ScenePrimitive Primitive,
        ScenePaletteLightPlacementStream Registered,
        Bs6ScenePlaneSpan Span,
        BattlespireListedLight[] Listed,
        int[] Registration);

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
