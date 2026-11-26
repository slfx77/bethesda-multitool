using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     Builds the billboard document of each distinct flat sprite of a Daggerfall scene (cut-2 SCENE-3D plan, slice S3,
///     "Flats as billboards"): a quad of the TEXTURE.nnn record's frame 0, sized, anchored and faced as FALL.EXE draws it,
///     with a camera-plane <see cref="SceneBillboard" /> locked about +Y, in the cut-1c XnGine document conventions
///     (native units, +Y up), once per distinct (archive, record) so the composer shares it.
/// </summary>
/// <remarks>
///     <para>
///         Resolution and image (the conventions of <c>XnGineModelTextures</c> for a TEXTURE record, re-stated because a
///         flat names its record directly): <c>TEXTURE.aaa</c> is asked of the read context's companion resolver once per
///         scene, all flats sharing one store within the allowance the pre-pass computed; the record's headers are read
///         without decoding; the image keeps the record's exact byte range as Original, and a conversion read adds an
///         indexed PNG of frame 0 through the bounded codec (a standard payload, or a frame-0 derivation when the record
///         holds more frames, which both writers report Degraded). An inspection read decodes nothing. The generated
///         swatch sets TEXTURE.000 and .001 are not sprites, and Daggerfall's three malformed sets are refused by name.
///     </para>
///     <para>
///         Palette and transparency: ART_PAL.COL (the Daggerfall texture palette, <see cref="XnGineModelPalettes.ColRuleId" />;
///         PAL.RAW, <see cref="XnGineModelPalettes.PalRawRuleId" />, where the source answers no ART_PAL.COL, the rule the
///         meshes take, <see cref="DaggerfallTexturePalette" />: the 1995 demos)
///         with palette index 0 TRANSPARENT (<see cref="TransparencyRuleId" />, read from FALL.EXE: all four flat span
///         rasterizers skip texel 0 (0x157877, 0x15768E, 0x157BA6, 0x157EA5) and the blending one is unreachable for retail
///         flats (directory word +0xA is 0 on all 6,720 retail entries; table[0] at 0x136921 is never written); measured:
///         all 327 non-editor flat records the retail RDB blocks place hold index 0 in frame 0, 298 at all four corners,
///         50.9% of their frame-0 pixels are index 0, and the multi-frame encoding's transparent runs decode to index 0;
///         receipt <c>multiframe_run_reading_retail.json</c>, decoded with the run reading that tiles all 201 frames of the
///         41 multi-frame records), so the PNG carries a tRNS chunk and the material is masked (cutoff 0.5), which is
///         exact. The 9 editor records hold no index 0 at all.
///     </para>
///     <para>
///         Geometry, read from FALL.EXE and emulated on the 1.07 and 1.0 executables (RE-26): setup_flat (0x154E49..0x154E7E)
///         sizes a flat by factor = (0x100 + the record header's i16 at +0x18, ScaleX) &amp; 0xFFFF on BOTH axes (+0x1A,
///         ScaleY, is never read), width x factor by height x factor in 1/256 block unit, which is one native unit; the
///         mode-4 handler every RDB flat uses (0x154FD8) halves the width with a logical shift and hangs the quad up from its
///         object position; and rdb_parse_objects first lifts the object down by L = floor(trunc((256 + ScaleX) x height /
///         256) / 2) block units, a SIGNED product that is not masked (0x3677F..0x367B9). So about the node origin (the
///         flat's stored position) the quad spans x within +-((width x factor) &gt;&gt; 1) and y from -256 L to height x
///         factor - 256 L native units (+Y up): the stored point is the sprite's center to within one block unit, exactly
///         on 8,970 of the 12,238 retail placements, which also explains the floor-casting measurement (receipt
///         <c>flat_anchor_retail.json</c>). The arithmetic is the engine's for every scale word (<see cref="Quad" />):
///         where 256 + ScaleX is not positive the 16-bit factor is 0 (the engine draws nothing, so the flat stays a native
///         row) or a wrapped giant (drawn at that size); no retail record does either (scale words run -192 to 768), and
///         the scene reports both (<see cref="DaggerfallSceneDiagnostics.FlatScaleWrapped" />). The quad stands up +Y,
///         its readable side facing +Z, two triangles wound counter-clockwise seen from +Z, normals flat. The material is
///         lit, double-sided, metallic 0, roughness 1, except TEXTURE.210, which FALL.EXE draws at full brightness
///         (<see cref="FullBrightEvidence" />) and the material marks unlit. UVs run (0, 0) top-left to (1, 1)
///         bottom-right, u along the quad's +X (the camera's right) and v down it, as FALL.EXE draws a flat (RE-28: read,
///         emulated end to end on 1.07 and verified independently; the 1.0 routines on that path are byte-identical
///         but for relocation, save the flat-matrix builder, which lacks 1.07's debug flatAxis branch): setup_flat
///         stores corner 0, the (-h, top) corner, as the texture origin (0x154E91..0x154EB6),
///         sub_155415 patches U = column 0 of the pitch-only flat matrix (the camera's horizontal right) and V = column 1
///         into the gradient setup (0x1554A7..0x155501), and the span rasterizers fetch texel [(v &lt;&lt; 8) + u] and
///         write left to right (0x157685..0x15768E). The only mirror, draw-entry bit 0x20 (0x1551CB..0x1551E6), is set
///         only by the two run-time actor kinds (0x12 spawned monsters, 0x35 wandering exterior NPCs); every other submit
///         passes a constant mode (4 at 0x8379A, 0x83566, 0x83B16 and 0x83E6F, terrain scenery 4 at 0x154DCE), so no
///         placed flat is drawn mirrored.
///     </para>
///     <para>
///         Billboard, read from FALL.EXE and emulated (<see cref="FacingEvidence" />): one flat matrix per frame from the
///         camera pitch alone makes all flats parallel and upright, facing along the camera's horizontal forward:
///         camera-plane aim locked about +Y (<see cref="SceneBillboardAxisFrame.Document" />, rigid, no separate roll),
///         never toward the camera position. Shared has no legacy presentation mode for that declaration
///         (<see cref="SceneNodePresentation" /> derives only the unlocked camera plane and the position-aimed AxialY, and
///         its source validation rejects a legacy billboard that disagrees with the typed one), so the node carries the
///         exact typed billboard and no presentation: Shared's presentation workspace evaluates it as declared, the GLB
///         writer keeps the rest pose (Degraded) with the declaration in its extras, and the Blender package builds the
///         document-locked facing constraint. Editor flats (TEXTURE.199, whose own header names the set
///         " Editor Requred Flats", drawn in game only with the <c>marker</c> option) are never built: the RDB and RMB scenes
///         keep them as marker rows (<see cref="DaggerfallRdbMarkers" />, <see cref="DaggerfallRmbSceneFlatPlan" />) and
///         never ask this builder for one, so TEXTURE.199 is not read.
///     </para>
/// </remarks>
internal sealed class DaggerfallSceneFlats
{
    /// <summary>The TEXTURE set of the editor marker flats.</summary>
    public const int EditorArchive = 199;

    /// <summary>The TEXTURE set FALL.EXE draws at full brightness, so its material is unlit (<see cref="FullBrightEvidence" />).</summary>
    public const int FullBrightArchive = 210;

    /// <summary>The source format of a sprite document (an intermediate the composition re-states).</summary>
    public const string SpriteFormat = "bmt.daggerfall.rdb.flat";

    /// <summary>The native row kind of a sprite.</summary>
    public const string SpriteKind = "bmt.daggerfall.rdb.sprite";

    /// <summary>The base FALL.EXE adds the record's scale word to (entry +0x44: 0x100 for every RDB, RMB and terrain flat).</summary>
    public const int ScaleBase = 256;

    /// <summary>The transparency rule of the flats' palette.</summary>
    public const string TransparencyRuleId = "bmt.daggerfall.flat.index0-transparent/1";

    /// <summary>The size rule every sprite quad follows.</summary>
    public const string SizeRule =
        "FALL.EXE's setup_flat (1.07 0x154E49..0x154E7E, 1.0 0x153349..0x15337E): factor = (0x100 + the record header's " +
        "i16 at +0x18, ScaleX) & 0xFFFF on both axes (+0x1A, ScaleY, is never read), width x factor by height x factor " +
        "native units (1/256 block unit), the mode-4 handler halving the width with a logical shift (0x154FDD); emulated " +
        "on both builds (74/74 placed scaled records match; the s/256 and unscaled readings 0); where 256 + ScaleX is not " +
        "positive the 16-bit factor applies as computed (0 draws nothing; no retail record: scale words run -192 to 768)";

    /// <summary>The anchor rule every sprite quad follows.</summary>
    public const string AnchorRule =
        "FALL.EXE draws a flat bottom-anchored on its object position (mode 4, sub_154FD8) after rdb_parse_objects lifts " +
        "the object down by L = floor(trunc((256 + ScaleX) x height / 256) / 2) block units, a signed product (1.07 " +
        "0x3677F..0x367B9, 1.0 0x35C16..0x35C50; emulated on 6,462/6,462 readable records): the quad spans y = -256 L to " +
        "height x factor - 256 L native units about the stored position, its center within one block unit of it " +
        "(exactly on 8,970 of 12,238 retail placements)";

    /// <summary>The facing evidence every sprite billboard declares.</summary>
    public const string FacingEvidence =
        "read from FALL.EXE 1.07 (1.0 identical) and emulated on both: once per frame sub_155415 (0x15541B..0x15543C) " +
        "builds one flat matrix with build_rotation_3x3(camera pitch [0xC23B8], 0, 0) scaled like the camera's, and " +
        "every flat's corners are its view position plus that matrix times its corner offsets (mode-4 handler " +
        "0x154FD8): all flats are parallel and upright, their width along the camera's horizontal right, their normal " +
        "the camera's horizontal forward (camera-plane aim locked about the vertical, never toward the camera position: " +
        "flats at view x = +-5,000 block units and camera yaws 0 and 300 get identical offsets; pitch 0/128/256/1792 " +
        "gives top-edge (y, z) = (-15,360, 0), (-14,191, -5,879), (-10,862, -10,862), (-10,862, 10,861)); camera roll " +
        "is not applied to flats (0x155417), so under a rolled camera the engine keeps them screen-aligned where this " +
        "declaration keeps them upright";

    /// <summary>The evidence of <see cref="TransparencyRuleId" />.</summary>
    public const string TransparencyEvidence =
        "palette index 0 is transparent on a flat sprite, read from FALL.EXE: all four flat span rasterizers skip texel " +
        "0 (0x157877, 0x15768E, 0x157BA6, 0x157EA5) and the blending one is unreachable for retail flats (directory " +
        "word +0xA is 0 on all 6,720 retail entries; table[0] at 0x136921 is never written); measured: all 327 non-editor " +
        "flat records the retail RDB blocks place hold index 0 in frame 0, 298 at all four corners, 50.9% of their " +
        "frame-0 pixels are index 0, and the multi-frame records' transparent runs decode to index 0; the 9 editor " +
        "records hold no index 0";

    /// <summary>The evidence of <see cref="FullBrightArchive" />.</summary>
    public const string FullBrightEvidence =
        "FALL.EXE submits RDB TEXTURE.210 flats (kinds 0x21, 0x22, 0x2C) at light 0x3F (0x83768..0x83799), which always " +
        "selects its unshaded rasterizer (sub_136B88 0x136BA8..0x136BB2); all 4,957 retail RDB TEXTURE.210 placements are " +
        "kind 0x21; that the 0x3F shade row is the palette's own colors is inferred";

    private readonly CancellationToken _cancellationToken;
    private readonly Dictionary<(int Archive, int Record), DaggerfallSceneFlat> _byKey = [];
    private readonly IXnGineTextureCodec _codec;
    private readonly XnGineCompanionFiles _companions;
    private readonly ModelReadContext _context;
    private readonly List<DaggerfallSceneFlat> _order = [];
    private readonly DaggerfallSceneFlatStyle _style;
    private ScenePalette? _palette;
    private bool _paletteLoaded;
    private string? _paletteReason;

    /// <summary>Creates the builder for one RDB block or dungeon scene read (<see cref="DaggerfallSceneFlatStyle.Rdb" />).</summary>
    /// <param name="owner">The scene occurrence whose companions are resolved.</param>
    /// <param name="context">The scene's read context (resolver and purpose).</param>
    /// <param name="codec">The pixel codec (a spy in tests; a conversion read only).</param>
    /// <param name="allowanceBytes">The most companion bytes all flats load together (TEXTURE files and the palette).</param>
    /// <param name="cancellationToken">Cancels resolution and reads.</param>
    public DaggerfallSceneFlats(ModelSourceItem owner, ModelReadContext context, IXnGineTextureCodec codec,
        long allowanceBytes, CancellationToken cancellationToken)
        : this(owner, context, codec, allowanceBytes, DaggerfallSceneFlatStyle.Rdb, cancellationToken)
    {
    }

    /// <summary>
    ///     Creates the builder for one scene read whose quads follow a given style (since slice S4, the RMB exterior scene's
    ///     block-level flats: not lifted, never full bright).
    /// </summary>
    /// <param name="owner">The scene occurrence whose companions are resolved.</param>
    /// <param name="context">The scene's read context (resolver and purpose).</param>
    /// <param name="codec">The pixel codec (a spy in tests; a conversion read only).</param>
    /// <param name="allowanceBytes">The most companion bytes all flats load together (TEXTURE files and the palette).</param>
    /// <param name="style">The lift, brightness and sprite ids the quads take.</param>
    /// <param name="cancellationToken">Cancels resolution and reads.</param>
    public DaggerfallSceneFlats(ModelSourceItem owner, ModelReadContext context, IXnGineTextureCodec codec,
        long allowanceBytes, DaggerfallSceneFlatStyle style, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(codec);
        ArgumentNullException.ThrowIfNull(style);
        _context = context;
        _codec = codec;
        _style = style;
        _cancellationToken = cancellationToken;
        _companions = new XnGineCompanionFiles(owner, context, allowanceBytes, cancellationToken);
    }

    /// <summary>Every sprite resolved so far, in first-use order.</summary>
    public IReadOnlyList<DaggerfallSceneFlat> Resolved => _order;

    /// <summary>The billboard every sprite quad declares (see the type remarks).</summary>
    public static SceneBillboard Billboard { get; } = new(SceneBillboardAim.CameraPlane, Vector3.UnitY, true,
        Vector3.Zero, Vector3.Zero, null, Vector3.UnitZ, Vector3.UnitY, null, SceneBillboardAxisFrame.Document,
        facingProvenance: SceneValueProvenance.ReverseEngineered, facingEvidence: FacingEvidence);

    /// <summary>The transparency rule of the flats' palette (see the type remarks).</summary>
    public static ScenePaletteRule TransparencyRule { get; } =
        new(TransparencyRuleId, SceneValueProvenance.ReverseEngineered, TransparencyEvidence);

    /// <summary>The quad's triangles, counter-clockwise seen from +Z.</summary>
    public static IReadOnlyList<int> QuadIndices { get; } = [0, 3, 2, 0, 2, 1];

    /// <summary>The name of a sprite: <c>TEXTURE.aaa#r</c>.</summary>
    /// <param name="archive">The TEXTURE file number.</param>
    /// <param name="record">The record.</param>
    /// <returns>The name.</returns>
    public static string NameOf(int archive, int record)
    {
        return string.Create(CultureInfo.InvariantCulture, $"TEXTURE.{archive:D3}#{record}");
    }

    /// <summary>
    ///     The quad FALL.EXE draws for a record (see the type remarks), with the engine's arithmetic for every scale word:
    ///     the 16-bit factor (256 + <paramref name="scaleX" />) &amp; 0xFFFF, half the drawn width ((width x factor) shifted
    ///     right logically by one), the drawn height (height x factor) in native units, and the RDB loader's lift in block
    ///     units, floor(trunc((256 + scaleX) x height / 256) / 2) from the SIGNED, unmasked sum.
    /// </summary>
    /// <param name="width">The record's width in pixels (header +4).</param>
    /// <param name="height">The record's height in pixels (header +6).</param>
    /// <param name="scaleX">The record header's i16 at +0x18 (descriptor +24), the only scale word FALL.EXE reads.</param>
    /// <returns>The half width, height, lift and 16-bit factor; a factor of 0 draws nothing.</returns>
    public static (long HalfWidth, long Height, long Lift, int Factor) Quad(int width, int height, short scaleX)
    {
        var factor = (ScaleBase + scaleX) & 0xFFFF;
        var lift = (ScaleBase + scaleX) * (long)height / ScaleBase >> 1;
        return ((long)width * factor >> 1, (long)height * factor, lift, factor);
    }

    /// <summary>Whether a scale word leaves 256 + scale not positive, so FALL.EXE's 16-bit factor wraps (or is 0).</summary>
    /// <param name="scaleX">The record header's i16 at +0x18.</param>
    /// <returns>True when 256 + <paramref name="scaleX" /> is not positive.</returns>
    public static bool FactorWraps(short scaleX)
    {
        return ScaleBase + scaleX <= 0;
    }

    /// <summary>The note a wrapped scale word adds to the scene's report: the sprite, the word, the factor and the result.</summary>
    /// <param name="flat">A sprite whose scale word wraps.</param>
    /// <returns>The note.</returns>
    public static string WrapNote(DaggerfallSceneFlat flat)
    {
        ArgumentNullException.ThrowIfNull(flat);
        var factor = (ScaleBase + flat.ScaleX) & 0xFFFF;
        return string.Create(CultureInfo.InvariantCulture,
            $"{flat.Name} scale {flat.ScaleX}: factor {factor}, " +
            $"{(factor == 0 ? "drawn as nothing (kept as a native row)" : "a 16-bit-wrapped giant drawn at that size")}");
    }

    /// <summary>
    ///     The quad's four vertices in native units (see the type remarks): top-left, top-right, bottom-right, bottom-left;
    ///     x within +-<paramref name="halfWidth" />, the bottom 256 x <paramref name="lift" /> below the origin (the flat's
    ///     stored position) and the top <paramref name="height" /> above the bottom; normals zero (flat shading derives them).
    /// </summary>
    /// <param name="halfWidth">Half the drawn width in native units.</param>
    /// <param name="height">The drawn height in native units.</param>
    /// <param name="lift">The RDB loader's lift in block units.</param>
    /// <returns>The vertices.</returns>
    public static SceneVertex[] QuadVertices(long halfWidth, long height, long lift)
    {
        var right = (float)halfWidth;
        var bottom = (float)(-lift * DaggerfallSceneUnits.NativeUnitsPerBlockUnit);
        var top = (float)(height - lift * DaggerfallSceneUnits.NativeUnitsPerBlockUnit);
        var white = Vector4.One;
        return
        [
            new SceneVertex(new Vector3(-right, top, 0f), Vector3.Zero, white, new Vector2(0f, 0f)),
            new SceneVertex(new Vector3(right, top, 0f), Vector3.Zero, white, new Vector2(1f, 0f)),
            new SceneVertex(new Vector3(right, bottom, 0f), Vector3.Zero, white, new Vector2(1f, 1f)),
            new SceneVertex(new Vector3(-right, bottom, 0f), Vector3.Zero, white, new Vector2(0f, 1f))
        ];
    }

    /// <summary>Resolves one sprite once.</summary>
    /// <param name="archive">The TEXTURE file number.</param>
    /// <param name="record">The record.</param>
    /// <returns>The sprite, resolved or with its reason.</returns>
    public DaggerfallSceneFlat Resolve(int archive, int record)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (!_byKey.TryGetValue((archive, record), out var flat))
        {
            flat = Load(archive, record);
            _byKey.Add((archive, record), flat);
            _order.Add(flat);
        }

        return flat;
    }

    private DaggerfallSceneFlat Load(int archive, int record)
    {
        var culture = CultureInfo.InvariantCulture;
        var name = NameOf(archive, record);
        if (archive is 0 or 1)
        {
            return Unresolved(archive, record, name,
                "TEXTURE.000 and TEXTURE.001 are generated solid-color swatch sets, not sprites");
        }

        var fileName = string.Create(culture, $"TEXTURE.{archive:D3}");
        if (DaggerfallTextureFile.IsUnsupported(fileName))
        {
            return Unresolved(archive, record, name, string.Create(culture,
                $"{fileName} is one of Daggerfall's three malformed TEXTURE files (215, 217, 436), refused by name"));
        }

        var file = _companions.TryRead(fileName, out var reason);
        _cancellationToken.ThrowIfCancellationRequested();
        if (file is null)
        {
            return Unresolved(archive, record, name, reason!);
        }

        DaggerfallTextureFileHeaders headers;
        try
        {
            headers = DaggerfallTextureFile.ReadHeaders(file.Bytes, file.FileName);
        }
        catch (InvalidDataException error)
        {
            return Unresolved(archive, record, name, file.FileName + " does not read: " + error.Message);
        }

        if (record >= headers.Records.Count)
        {
            return Unresolved(archive, record, name, string.Create(culture,
                $"{file.FileName} holds {headers.Records.Count} records; record {record} does not exist"));
        }

        var header = headers.Records[record];
        if (header.Form is DaggerfallTextureRecordForm.Empty or DaggerfallTextureRecordForm.Solid ||
            header.DeclaredEnd is not { } end || end > file.Bytes.Length || header.Width <= 0 || header.Height <= 0)
        {
            return Unresolved(archive, record, name, string.Create(culture,
                $"{file.FileName} record {record} holds no drawable image (form {header.Form}, {header.Width}x{header.Height}, " +
                $"{header.FrameCount} frame(s), declared end {header.DeclaredEnd} of {file.Bytes.Length} bytes)"));
        }

        var quad = Quad(header.Width, header.Height, header.ScaleX);
        if (quad.Factor == 0)
        {
            return new DaggerfallSceneFlat(archive, record, name, null, null, header.Width, header.Height, header.ScaleX,
                header.ScaleY, false, string.Create(culture,
                    $"{file.FileName} record {record} has the scale word {header.ScaleX}: FALL.EXE's 16-bit factor " +
                    $"(256 + scale) & 0xFFFF is 0, so the engine draws it as nothing and the scene places no quad (no " +
                    $"retail record does this)"));
        }

        if (!_style.Lifted)
        {
            // RMB flats are not lifted (DaggerfallSceneFlatStyle.RmbAnchorRule): the quad's bottom is the stored position.
            quad = (quad.HalfWidth, quad.Height, 0L, quad.Factor);
        }

        var frame0 = header.FrameCount > 1
            ? string.Create(culture, $"1 images, {header.FrameCount} frames; image 0 frame 0 only")
            : null;
        var palette = LoadPalette();
        var images = new List<SceneImage>(1);
        var diagnostics = new List<SceneDiagnostic>();
        string? imageReason = null;
        if (palette is not null)
        {
            var built = BuildImage(name, file, header, (int)end, palette, frame0);
            if (built.Image is { } image)
            {
                images.Add(image);
            }
            else
            {
                imageReason = built.Reason;
            }
        }
        else
        {
            imageReason = _paletteReason;
        }

        if (imageReason is not null)
        {
            diagnostics.Add(DaggerfallSceneDiagnostics.Create(DaggerfallSceneDiagnostics.SpriteUntextured,
                string.Create(culture, $"flat sprite {name}: {imageReason}; the quad is placed untextured (white)")));
        }

        var row = SpriteRow(archive, record, name, file, headers, header, frame0, images.Count > 0, imageReason, quad);
        var palettes = images.Count > 0 ? new[] { palette! } : Array.Empty<ScenePalette>();
        var document = BuildDocument(name, quad, _style.IsFullBright(archive), images, palettes, diagnostics, row);
        return new DaggerfallSceneFlat(archive, record, name, document, Bs6SceneMeshes.PlacementShape(document),
            header.Width, header.Height, header.ScaleX, header.ScaleY, frame0 is not null && images.Count > 0, null);
    }

    /// <summary>
    ///     The flats' palette, ART_PAL.COL with index 0 transparent, loaded once per scene (an ambiguous, oversize,
    ///     unreadable or malformed copy keeps its reason); where the source answers no ART_PAL.COL at all (no occurrence, or
    ///     a resolver refusal, which answers nothing), PAL.RAW with index 0 transparent
    ///     (<see cref="DaggerfallTexturePalette" />, DF1995-TEXTURES: the 1995 demos), the rule the meshes' textures take
    ///     (<c>XnGineModelTextures</c>), so a scene's flats and models draw through one palette.
    /// </summary>
    private ScenePalette? LoadPalette()
    {
        if (_paletteLoaded)
        {
            return _palette;
        }

        _paletteLoaded = true;
        var file = _companions.TryRead(XnGineModelTextures.DaggerfallPaletteName, out var reason);
        if (file is null && !_companions.Answers(XnGineModelTextures.DaggerfallPaletteName))
        {
            return LoadPalRaw(reason);
        }

        if (file is null)
        {
            _paletteReason = "the Daggerfall texture palette is unavailable: " + reason;
            return null;
        }

        var bytes = file.Bytes;
        if (bytes.Length != Palette.ColFileLength ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes) != Palette.ColFileLength ||
            BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4)) != Palette.DaggerfallColMagic)
        {
            _paletteReason = string.Create(CultureInfo.InvariantCulture,
                $"{file.FileName} is not a 776-byte COL palette (length {bytes.Length})");
            return null;
        }

        _palette = new ScenePalette(file.FileName, ScenePaletteEncoding.Rgb8, XnGineModelPalettes.ColContainer,
            new ReadOnlyMemory<byte>(bytes),
            XnGineModelPalettes.ExpandRgb8(bytes.AsSpan(8, Palette.RgbByteCount)),
            new ScenePaletteRule(XnGineModelPalettes.ColRuleId, SceneValueProvenance.ReverseEngineered,
                XnGineModelPalettes.ColEvidence),
            new SceneSourceLocation(file.Identity, "palette", 0, bytes.Length, file.Item.Reference),
            transparentIndices: [0], transparencyRule: TransparencyRule);
        return _palette;
    }

    /// <summary>
    ///     PAL.RAW with index 0 transparent, for a source that answers no ART_PAL.COL (<see cref="LoadPalette" />), or null
    ///     with a reason naming both files.
    /// </summary>
    /// <param name="colReason">Why ART_PAL.COL was not read.</param>
    private ScenePalette? LoadPalRaw(string? colReason)
    {
        var file = _companions.TryRead(DaggerfallTexturePalette.RawFileName, out var reason);
        if (file is null)
        {
            _paletteReason = "the Daggerfall texture palette is unavailable: " + colReason + "; " + reason;
            return null;
        }

        _palette = XnGineModelPalettes.CreatePalRaw(file, [0], TransparencyRule, out var refusal);
        if (_palette is null)
        {
            _paletteReason = "the Daggerfall texture palette is unavailable: " + colReason + "; " + file.FileName +
                             " does not read: " + refusal;
        }

        return _palette;
    }

    private (SceneImage? Image, string? Reason) BuildImage(string name, XnGineCompanionFile file,
        DaggerfallTextureRecordHeader header, int end, ScenePalette palette, string? frame0)
    {
        var culture = CultureInfo.InvariantCulture;
        var start = header.DescriptorOffset;
        var (form, compression, layout) = header.Form switch
        {
            DaggerfallTextureRecordForm.SingleFrame => ("single-frame", (string?)null, (string?)"row-stride-256"),
            DaggerfallTextureRecordForm.MultiFrame => ("multi-frame", (string?)"transparent-and-literal-runs",
                (string?)null),
            _ => ("rle", (string?)string.Create(culture, $"rle-0x{header.Compression:X4}"), (string?)null)
        };
        var descriptor = new SceneTextureDescriptor(header.Width, header.Height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, header.Width, header.Height)],
            pixelFormatNamespace: XnGineModelTextures.PixelFormatNamespace, pixelFormatCode: "texture-record/" + form,
            bitsPerPixel: 8, channels: SceneTextureChannels.Indexed, compression: compression,
            colorSpace: SceneColorSpace.Srgb, colorSpaceProvenance: SceneValueProvenance.Assumed,
            colorSpaceEvidence: XnGineModelTextures.ColorSpaceEvidence, alphaMeaning: SceneAlphaMeaning.Straight,
            layout: layout);
        var original = new SceneImagePayload(XnGineModelTextures.TextureContainer, file.Bytes.AsSpan(start, end - start));
        var location = new SceneSourceLocation(file.Identity, string.Create(culture, $"record:{header.Index}"), start,
            end - start, file.Item.Reference);
        SceneStandardImagePayload? standard = null;
        var derivation = frame0 is null ? null : Frame0Derivation(frame0, header.FrameCount, null, header.Width, header.Height);
        if (_context.Purpose != ModelReadPurpose.Inspection)
        {
            byte[] png;
            try
            {
                var codec = new DaggerfallSceneTextureCodec(_codec, _cancellationToken);
                var indices = codec.DecodeTextureRecordFrame0(file.Bytes, file.FileName, header.Index,
                    BethesdaGame.Daggerfall);
                png = codec.EncodeIndexedPng(header.Width, header.Height, indices, XnGineModelPalettes.PlteBytes(palette),
                    XnGineModelPalettes.TransparencyBytes(palette));
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException)
            {
                return (null, string.Create(culture, $"{file.FileName} record {header.Index} does not decode: {error.Message}"));
            }

            var payload = new SceneImagePayload(XnGineModelTextures.PngContainer, png);
            if (frame0 is not null)
            {
                derivation = Frame0Derivation(frame0, header.FrameCount, payload, header.Width, header.Height);
            }
            else
            {
                standard = new SceneStandardImagePayload(payload, PngDescriptor(header.Width, header.Height),
                    "indices unchanged; palette expanded by " + palette.ExpansionRule.Id + "; index 0 transparent by " +
                    TransparencyRuleId,
                    string.Create(culture,
                        $"frame 0, the record's only frame, decoded by DaggerfallTextureFile.DecodeRecord from {file.FileName} " +
                        $"record {header.Index} ({form}) and written unchanged as 8-bit PNG palette samples; PLTE holds the " +
                        $"{palette.Entries.Count} entries of palette '{palette.Name}' exactly as expanded; tRNS makes index 0 " +
                        $"transparent ({TransparencyRuleId})"));
            }
        }

        var source = new SceneImageSource(XnGineModelTextures.TextureContainer, descriptor, original, location, standard,
            derivation: derivation, origin: SceneImageOrigin.SourceReference, paletteIndex: 0);
        return (new SceneImage(name, source), null);
    }

    private ModelDocument BuildDocument(string name, (long HalfWidth, long Height, long Lift, int Factor) quad,
        bool fullBright, IReadOnlyList<SceneImage> images, IReadOnlyList<ScenePalette> palettes,
        IReadOnlyList<SceneDiagnostic> diagnostics, JsonObject row)
    {
        var textured = images.Count > 0;
        var material = new SceneMaterial(name, Vector4.One, textured ? new SceneTextureBinding(0, 0) : null,
            alphaMode: textured ? SceneAlphaMode.Mask : SceneAlphaMode.Opaque, alphaCutoff: 0.5f, doubleSided: true,
            unlit: fullBright)
        {
            LightingModel = SceneLightingModel.MetallicRoughness,
            MetallicFactor = 0f,
            RoughnessFactor = 1f
        };
        var primitive = new ScenePrimitive(name, QuadVertices(quad.HalfWidth, quad.Height, quad.Lift), QuadIndices,
            materialIndex: 0, normalMode: SceneNormalMode.Flat)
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
        var samplers = new List<SceneSampler>(1);
        if (textured)
        {
            samplers.Add(new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat,
                SceneTextureFilter.Nearest, SceneTextureFilter.Nearest));
        }

        var target = textured
            ? new SceneElementRef(SceneElementKind.Image, 0)
            : new SceneElementRef(SceneElementKind.Document);
        return new ModelDocument(_style.SpriteFormat, name, [new SceneDefinition(name, [0])], [node],
            [new SceneMesh(name, [primitive])], materials: [material], images: images, samplers: samplers,
            diagnostics: diagnostics, units: DaggerfallSceneUnits.Units, sourceBasis: DaggerfallSceneUnits.Basis,
            nativeStates: [new SceneNativeState(target, _style.SpriteKind, DaggerfallSceneNativeState.PayloadVersion,
                row.ToJsonString())],
            palettes: palettes);
    }

    private JsonObject SpriteRow(int archive, int record, string name, XnGineCompanionFile file,
        DaggerfallTextureFileHeaders headers, DaggerfallTextureRecordHeader header, string? frame0, bool textured,
        string? reason, (long HalfWidth, long Height, long Lift, int Factor) quad)
    {
        return new JsonObject
        {
            ["sprite"] = name,
            ["archive"] = archive,
            ["record"] = record,
            ["set"] = headers.SetName,
            ["companion"] = file.RequestedName,
            ["companionReference"] = file.Identity,
            ["companionSha256"] = file.Sha256,
            ["width"] = header.Width,
            ["height"] = header.Height,
            ["frames"] = header.FrameCount,
            ["form"] = header.Form.ToString(),
            ["descriptor"] = new JsonObject
            {
                ["offset"] = header.DescriptorOffset,
                ["offsetX"] = header.OffsetX,
                ["offsetY"] = header.OffsetY,
                ["compression"] = header.Compression,
                ["declaredSize"] = header.DeclaredSize,
                ["dataOffset"] = header.DataOffset,
                ["isNormal"] = header.IsNormal,
                ["unknown"] = header.Unknown,
                ["scaleX"] = header.ScaleX,
                ["scaleY"] = header.ScaleY,
                ["type1"] = header.Type1,
                ["type2"] = header.Type2,
                ["headerUnknown"] = header.HeaderUnknown
            },
            ["factor"] = quad.Factor,
            ["factorWraps"] = FactorWraps(header.ScaleX),
            ["blockWidth"] = 2d * quad.HalfWidth / DaggerfallSceneUnits.NativeUnitsPerBlockUnit,
            ["blockHeight"] = (double)quad.Height / DaggerfallSceneUnits.NativeUnitsPerBlockUnit,
            ["halfWidth"] = quad.HalfWidth,
            ["quadHeight"] = quad.Height,
            ["lift"] = quad.Lift,
            ["scaleApplied"] = header.ScaleX != 0,
            ["fullBright"] = _style.IsFullBright(archive),
            ["textured"] = textured,
            ["untexturedReason"] = reason,
            ["frame0"] = frame0,
            ["editor"] = archive == EditorArchive,
            ["sizeRule"] = SizeRule,
            ["anchorRule"] = _style.AnchorRule,
            ["transparencyRule"] = TransparencyRuleId,
            ["billboard"] =
                "CameraPlane aim locked about document +Y (axis frame Document, rigid, no roll): FALL.EXE's facing " +
                "(ReverseEngineered)"
        };
    }

    private static SceneTextureDescriptor PngDescriptor(int width, int height)
    {
        return new SceneTextureDescriptor(width, height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height)], bitsPerPixel: 8,
            channels: SceneTextureChannels.Indexed, colorSpace: SceneColorSpace.Srgb,
            colorSpaceProvenance: SceneValueProvenance.Assumed, colorSpaceEvidence: XnGineModelTextures.ColorSpaceEvidence,
            alphaMeaning: SceneAlphaMeaning.Straight, layout: "row-major");
    }

    private static SceneImageDerivation Frame0Derivation(string reason, int frames, SceneImagePayload? payload, int width,
        int height)
    {
        var details = new JsonObject { ["images"] = 1, ["frames"] = frames, ["image"] = 0, ["frame"] = 0 };
        return new SceneImageDerivation(XnGineModelTextures.Frame0Recipe, [], details.ToJsonString(), reason, payload,
            payload is null ? null : PngDescriptor(width, height));
    }

    private static DaggerfallSceneFlat Unresolved(int archive, int record, string name, string reason)
    {
        return new DaggerfallSceneFlat(archive, record, name, null, null, 0, 0, 0, 0, false, reason);
    }
}
