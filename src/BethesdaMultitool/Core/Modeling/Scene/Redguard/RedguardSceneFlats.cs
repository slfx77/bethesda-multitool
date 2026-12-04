using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     Builds the billboard document of each distinct flat texture key of a Redguard map (cut-2 SCENE-3D plan, slice S2,
///     "flats"): a quad of the key's <c>TEXTURE.nnn</c> record, frame 0, sized, anchored and faced as RG.EXE draws an MPSF
///     flat, with a camera-plane <see cref="SceneBillboard" /> locked about +Y, in the cut-1c XnGine document conventions
///     (native units, +Y up), once per distinct key so the composer shares it.
/// </summary>
/// <remarks>
///     <para>
///         Texture: the key (archive x 128 + record, the MPSF packing) goes through the same resolution a mesh plane's key
///         takes (<see cref="XnGineModelTextures" />, binding mode), so a flat draws exactly what a plane with its key
///         draws: the record through the map's palette (the request names the map's ROB, <see cref="RedguardSceneArchive.PaletteFacts" />),
///         an inspection read decoding nothing, a multi-frame record as a frame-0 derivation, sets 000 and 001 as a solid
///         base color. A key that resolves to nothing places no quad (the flat stays a native row with the reason), as
///         the legacy export skips it.
///     </para>
///     <para>
///         Geometry, read from RG.EXE and emulated (RG-F1, 2026-10-06): every MPSF flat is drawn at (0x100 + the TEXTURE
///         record header's i16 at +0x18) &amp; 0xFFFF native units (1/256 world unit) per texel on both axes
///         (0x34D846..0x34D87E; +0x1A is never read), CENTERED on its position: the type-1 handler halves each extent with
///         a logical shift (0x34D8E1, 0x34D8E4), so a W x H record with factor u spans +-((W u) &gt;&gt; 1) by
///         +-((H u) &gt;&gt; 1) native units about the node origin, standing up +Y, its readable side facing +Z, two
///         triangles wound counter-clockwise seen from +Z, normals flat. A solid key takes the legacy 32-texel swatch at 256
///         per texel (no retail MPSF names one). The arithmetic is the engine's for every scale word
///         (<see cref="NativeUnitsPerTexel" />): where 256 + scale is not positive the 16-bit factor is 0 (the engine draws
///         nothing, so the flat stays a native row) or a wrapped giant (drawn at that size); no retail record does either,
///         and the scene reports both (<see cref="RedguardSceneDiagnostics.FlatScaleWrapped" />). UVs run (0, 0) top-left
///         to (1, 1) bottom-right: corner 0 is RG.EXE's texture origin with u along the camera's right
///         (0x34D891..0x34D8B6), and the only mirror, render-type bit 0x20 (0x34DBCB), is never set for an MPSF flat
///         (type 1); that v runs down the rows is inferred for RG.EXE (FALL.EXE and GAME.EXE, which share the design,
///         were emulated drawing v down: RE-28, verified). The material is the XnGine one made full-bright: opaque,
///         double-sided, metallic 0, roughness 1 and unlit (<see cref="FullBright" />).
///     </para>
///     <para>
///         Light, read from RG.EXE, emulated and independently verified (B6, 2026-10-10,
///         docs/formats/redguard-rg-exe-scape-shading-20261010.md): RG.EXE never shades or tints a retail flat
///         (<see cref="LightEvidence" />), so every flat quad is unlit in every read, and the GLB and the world view agree.
///         Each flat is still hazed by its center depth in the game, which a static document does not draw.
///     </para>
///     <para>
///         Billboard, read from RG.EXE and emulated (<see cref="FacingEvidence" />): each frame the flat matrix is the camera
///         pitch alone and every corner is h M[:,0] + v M[:,1] about the flat's view position, so all flats are parallel and
///         upright, facing along the camera's horizontal forward: camera-plane aim locked about +Y
///         (<see cref="SceneBillboardAxisFrame.Document" />, rigid, no separate roll), never toward the camera position.
///         Shared has no legacy presentation mode for that declaration, so the node carries the exact typed billboard and
///         no presentation: Shared's presentation workspace evaluates it as declared, the GLB writer keeps the rest pose
///         (Degraded) with the declaration in its extras, and the Blender package builds the document-locked facing
///         constraint.
///     </para>
/// </remarks>
internal sealed class RedguardSceneFlats
{
    /// <summary>The source format of a flat document (an intermediate the composition re-states).</summary>
    public const string FlatFormat = "bmt.redguard.rgm.flat";

    /// <summary>The native row kind of a flat quad.</summary>
    public const string FlatKind = "bmt.redguard.rgm.flat-quad";

    /// <summary>The per-flat base RG.EXE adds the record's scale word to (pushed as 0x100 by both submitters).</summary>
    public const int ScaleBase = 256;

    /// <summary>The size rule every flat quad follows.</summary>
    public const string SizeRule =
        "RG.EXE (0x34D846..0x34D87E): (0x100 + the TEXTURE record header's i16 at +0x18) & 0xFFFF native units (1/256 " +
        "world unit) per texel on both axes, +0x1A never read, the per-flat base 0x100 pushed by both submitters " +
        "(0xB16C7..0xB16FF, 0xAFF10..0xAFF48); the type-1 handler (0x34D8DC) halves both extents with a logical shift " +
        "and centers the quad on the flat's position; emulated 400/400; retail: 386 of 956 flats carry a non-zero word " +
        "(352#0 and 352#1 at -128, 351#7 to #9 at -93), and the fires' centered engine-size quads rest on the meshes " +
        "below them (280/364 within 4 units, against 0/364 at one world unit per texel); where 256 + scale is not " +
        "positive the 16-bit factor applies as computed (0 draws nothing; no retail record)";

    /// <summary>The facing evidence every flat billboard declares.</summary>
    public const string FacingEvidence =
        "read from RG.EXE and emulated: each frame the flat matrix is Rx(World_XAngle) alone, built by 0x34E200 with " +
        "zero yaw and roll and scaled like the camera (0x34DE15..0x34DE3C, rebuilt at 0x353E80), and every corner is " +
        "h M[:,0] + v M[:,1] about the flat's view position (0x34DDD8), so all flats are parallel and upright, facing " +
        "along the camera's horizontal forward: camera-plane aim locked about the vertical, never toward the camera " +
        "position (emulated 400/400 within 0.0175 units; position aim 1/400, screen-aligned 3/400); the camera's lean " +
        "and shake are added after World_XAngle is stored (0xAF91C..0xAF9C8), so under roll the engine keeps a flat's " +
        "right on the rolled view x and its up on the pitch-only vertical, a transient (at most about 11 degrees) this " +
        "declaration does not model; the debug byte flatAxis (0x127D60, 0 in the image) would make flats screen-aligned";

    /// <summary>Why a flat is full-bright (unlit), as the B6 investigation read it and its verifier confirmed it.</summary>
    public const string LightEvidence =
        "RG.EXE draws every retail flat unshaded: a sun (type-8) light re-adds itself to the same light-table slot until " +
        "the row saturates (0x34E054..0x34E0E9, jl 0x34E054 at 0x34E0E9), so under any sun a flat takes the unshaded " +
        "rasterizer 0x366F20, and all 29 retail worlds have a sun (brightness 6 to 36); the four tint slots (0x32B051) " +
        "are written only by the debug console's set command; the verifier's emulation of the whole flat light path " +
        "scored this rule 600 of 600 against 425 for each light added once and 388 for the sun ignored";

    private readonly Dictionary<int, RedguardSceneFlat> _byKey = [];
    private readonly CancellationToken _cancellationToken;
    private readonly IXnGineTextureCodec _codec;
    private readonly ModelReadContext _context;
    private readonly ClassicContainerFacts? _facts;
    private readonly RedguardFxSceneBillboards? _hardware;
    private readonly ModelSourceItem _map;
    private readonly List<RedguardSceneFlat> _order = [];

    /// <summary>Creates the builder for one map read.</summary>
    /// <param name="map">The map occurrence on whose behalf the TEXTURE files and palette are resolved.</param>
    /// <param name="context">The map's read context (resolver and purpose).</param>
    /// <param name="codec">The scene-wide pixel codec (a conversion read only).</param>
    /// <param name="facts">The facts naming the map's ROB for the palette rule, or null when the ROB is unavailable.</param>
    /// <param name="cancellationToken">Cancels resolution and reads.</param>
    /// <param name="hardware">The RGFX map's named images and draw settings, when using its FXART bank.</param>
    public RedguardSceneFlats(ModelSourceItem map, ModelReadContext context, IXnGineTextureCodec codec,
        ClassicContainerFacts? facts, CancellationToken cancellationToken, RedguardFxSceneBillboards? hardware = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(codec);
        _map = map;
        _context = context;
        _codec = codec;
        _facts = facts;
        _hardware = hardware;
        _cancellationToken = cancellationToken;
    }

    /// <summary>Every key resolved so far, in first-use order.</summary>
    public IReadOnlyList<RedguardSceneFlat> Resolved => _order;

    /// <summary>The billboard every flat quad declares (see the type remarks).</summary>
    public static SceneBillboard Billboard { get; } = new(SceneBillboardAim.CameraPlane, Vector3.UnitY, true,
        Vector3.Zero, Vector3.Zero, null, Vector3.UnitZ, Vector3.UnitY, null, SceneBillboardAxisFrame.Document,
        facingProvenance: SceneValueProvenance.ReverseEngineered, facingEvidence: FacingEvidence);

    /// <summary>The quad's triangles, counter-clockwise seen from +Z.</summary>
    public static IReadOnlyList<int> QuadIndices { get; } = [0, 3, 2, 0, 2, 1];

    /// <summary>Resolves one texture key once.</summary>
    /// <param name="archive">The flat's TEXTURE archive.</param>
    /// <param name="record">The flat's record.</param>
    /// <returns>The flat key, resolved or with its reason.</returns>
    public RedguardSceneFlat Resolve(int archive, int record)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(archive);
        ArgumentOutOfRangeException.ThrowIfNegative(record);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(record, 127);
        _cancellationToken.ThrowIfCancellationRequested();
        var key = archive * 128 + record;
        if (!_byKey.TryGetValue(key, out var flat))
        {
            flat = _hardware is null ? Load(archive, record) : _hardware.Read(archive, record, _cancellationToken);
            _byKey.Add(key, flat);
            _order.Add(flat);
        }

        return flat;
    }

    /// <summary>
    ///     The native units one texel spans for a record scale word, (256 + scale) &amp; 0xFFFF as RG.EXE computes it for
    ///     every word: 0 when the engine draws nothing, a 16-bit-wrapped giant when 256 + scale is negative.
    /// </summary>
    /// <param name="scaleWord">The TEXTURE record header's i16 at +0x18.</param>
    /// <returns>The native units per texel.</returns>
    public static int NativeUnitsPerTexel(short scaleWord)
    {
        return (ScaleBase + scaleWord) & 0xFFFF;
    }

    /// <summary>Whether a scale word leaves 256 + scale not positive, so RG.EXE's 16-bit factor wraps (or is 0).</summary>
    /// <param name="scaleWord">The TEXTURE record header's i16 at +0x18.</param>
    /// <returns>True when 256 + <paramref name="scaleWord" /> is not positive.</returns>
    public static bool FactorWraps(short scaleWord)
    {
        return ScaleBase + scaleWord <= 0;
    }

    /// <summary>
    ///     The quad's four vertices in native units for a W x H record at <paramref name="unitsPerTexel" /> (see the type
    ///     remarks): top-left, top-right, bottom-right, bottom-left, centered on the origin with RG.EXE's logical-shift
    ///     halving, normals zero (flat shading derives them).
    /// </summary>
    /// <param name="width">The record's width in texels.</param>
    /// <param name="height">The record's height in texels.</param>
    /// <param name="unitsPerTexel">The native units per texel (<see cref="NativeUnitsPerTexel" />).</param>
    /// <returns>The vertices.</returns>
    public static SceneVertex[] QuadVertices(int width, int height, int unitsPerTexel)
    {
        var half = (float)((long)width * unitsPerTexel >> 1);
        var top = (float)((long)height * unitsPerTexel >> 1);
        return CenteredQuad(half, top);
    }

    internal static SceneVertex[] CenteredQuad(float half, float top)
    {
        var white = Vector4.One;
        return
        [
            new SceneVertex(new Vector3(-half, top, 0f), Vector3.Zero, white, new Vector2(0f, 0f)),
            new SceneVertex(new Vector3(half, top, 0f), Vector3.Zero, white, new Vector2(1f, 0f)),
            new SceneVertex(new Vector3(half, -top, 0f), Vector3.Zero, white, new Vector2(1f, 1f)),
            new SceneVertex(new Vector3(-half, -top, 0f), Vector3.Zero, white, new Vector2(0f, 1f))
        ];
    }

    /// <summary>
    ///     The XnGine materials made full-bright (<see cref="LightEvidence" />): each copied unlit, with its name, base
    ///     color, texture, alpha, culling and metallic-roughness factors kept.
    /// </summary>
    /// <param name="materials">The XnGine materials (<see cref="XnGineModelMaterials.Build" />).</param>
    /// <returns>The unlit materials, in the same order.</returns>
    public static IReadOnlyList<SceneMaterial> FullBright(IReadOnlyList<SceneMaterial> materials)
    {
        ArgumentNullException.ThrowIfNull(materials);
        return materials.Select(static material => new SceneMaterial(material.Name, material.BaseColor, material.Texture,
            material.AlphaMode, material.AlphaCutoff, material.DoubleSided, unlit: true, extrasJson: material.ExtrasJson)
        {
            LightingModel = material.LightingModel,
            MetallicFactor = material.MetallicFactor,
            RoughnessFactor = material.RoughnessFactor
        }).ToArray();
    }

    private RedguardSceneFlat Load(int archive, int record)
    {
        var key = new XnGineTextureKey((uint)(archive * 128 + record), archive, record);
        var textures = XnGineModelTextures.Resolve(new XnGineTextureRequest(_map, _context, BethesdaGame.Redguard,
            _facts, [key], XnGineTextureMode.BindImages, _codec, RedguardSceneMemory.MeshReadCompanionAllowance),
            _cancellationToken);
        _cancellationToken.ThrowIfCancellationRequested();
        var resolution = textures.Resolutions[0];
        if (resolution.Kind is not (XnGineTextureResolutionKind.Image or XnGineTextureResolutionKind.Solid))
        {
            return new RedguardSceneFlat(archive, record, null, null, 0, 0, 0, null,
                resolution.Reason ?? "the texture key resolved to nothing");
        }

        short scaleWord = resolution.RecordScaleX ?? 0;
        var unitsPerTexel = NativeUnitsPerTexel(scaleWord);
        if (unitsPerTexel == 0)
        {
            return new RedguardSceneFlat(archive, record, null, null, resolution.Width, resolution.Height, scaleWord,
                null, string.Create(CultureInfo.InvariantCulture,
                    $"TEXTURE.{archive:D3} record {record} has the scale word {scaleWord}: RG.EXE's 16-bit factor " +
                    $"(256 + scale) & 0xFFFF is 0, so the engine draws it as nothing and the scene places no quad (no " +
                    $"retail record does this)"));
        }

        var document = BuildDocument(key, resolution, textures, scaleWord, unitsPerTexel);
        return new RedguardSceneFlat(archive, record, document, RedguardSceneMeshes.PlacementShape(document),
            resolution.Width, resolution.Height, scaleWord, resolution.SizeSource, null);
    }

    private static ModelDocument BuildDocument(XnGineTextureKey key, XnGineTextureResolution resolution,
        XnGineModelTexturesResult textures, short scaleWord, int unitsPerTexel)
    {
        var name = key.MaterialName;
        var primitive = new ScenePrimitive(name, QuadVertices(resolution.Width, resolution.Height, unitsPerTexel),
            QuadIndices, materialIndex: 0, normalMode: SceneNormalMode.Flat)
        {
            NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat)
        };

        // The exact typed billboard and no legacy presentation: SceneNodePresentation.FromSourceBillboard has no mode for a
        // document-locked camera-plane facing (it throws), and an AxialY presentation beside it fails Shared's source
        // validation (the legacy billboard must equal the one TryDeriveBillboard derives from the typed declaration).
        var node = new SceneNode(name, Matrix4x4.Identity, meshIndex: 0)
        {
            Role = SceneNodeRole.Transform,
            Billboard = Billboard
        };
        var row = new JsonObject
        {
            ["textureKey"] = key.Key,
            ["archive"] = key.Archive,
            ["record"] = key.Record,
            ["resolution"] = resolution.Kind.ToString(),
            ["width"] = resolution.Width,
            ["height"] = resolution.Height,
            ["sizeSource"] = resolution.SizeSource,
            ["sizeProvenance"] = resolution.SizeProvenance.ToString(),
            ["nativeUnitsPerTexel"] = unitsPerTexel,
            ["scaleWord"] = scaleWord,
            ["scaleWordSource"] = resolution.RecordScaleX is null
                ? "none (a solid swatch: 256 per texel)"
                : "TEXTURE record header +0x18",
            ["factorWraps"] = FactorWraps(scaleWord),
            ["halfWidth"] = (long)resolution.Width * unitsPerTexel >> 1,
            ["halfHeight"] = (long)resolution.Height * unitsPerTexel >> 1,
            ["anchor"] = "centered",
            ["sizeRule"] = SizeRule,
            ["image"] = resolution.ImageIndex,
            ["palette"] = resolution.PaletteIndex,
            ["billboard"] =
                "CameraPlane aim locked about document +Y (axis frame Document, rigid, no roll): RG.EXE's facing " +
                "(ReverseEngineered)"
        };
        var native = new List<SceneNativeState>(textures.NativeStates)
        {
            new(new SceneElementRef(SceneElementKind.Document), FlatKind, 1, row.ToJsonString())
        };
        return new ModelDocument(FlatFormat, name, [new SceneDefinition(name, [0])], [node],
            [new SceneMesh(name, [primitive])], materials: FullBright(XnGineModelMaterials.Build(textures.Resolutions)),
            images: textures.Images, samplers: textures.Samplers, diagnostics: textures.Diagnostics,
            units: RedguardSceneUnits.Units, sourceBasis: RedguardSceneUnits.Basis, nativeStates: native,
            palettes: textures.Palettes);
    }
}
