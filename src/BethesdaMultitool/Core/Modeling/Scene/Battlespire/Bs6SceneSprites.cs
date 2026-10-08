using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     Builds the billboard document of each distinct flat sprite (cut-2 SCENE-3D plan, slice S1, "Flats"): a quad of the
///     sprite's bound BSI image, frame 0, sized, centered and faced as GAME.EXE draws a BS6 FLAT, with a camera-plane
///     <see cref="SceneBillboard" /> locked about +Y, in the cut-1c XnGine document conventions (native units, +Y up), once
///     per distinct name so the composer shares it. Only the FLADs GAME.EXE draws reach it: the reader keeps the markers
///     (<see cref="Bs6FlatRules" />) as native rows and never asks for their sprites.
/// </summary>
/// <remarks>
///     <para>
///         Resolution and image (the conventions of <c>XnGineModelTextures</c> for a BSI texture, re-stated because a flat
///         names its sprite while a mesh plane stores a base-40 key, and sprite names run to eight characters, past the
///         key's six): <c>NAME.BSI</c> is asked of the read context's companion resolver (BSI.BSA), read within
///         <see cref="Bs6SceneMemory.SpriteAllowance" />, its headers read without decoding. GAME.EXE keys the name by its
///         first six characters and loads the first BSI.BSA entry matching <c>key*.BSI</c>, which for every FLAD it draws
///         is the entry of the name itself. The image GAME.EXE binds is the entry's LAST
///         (<see cref="Bs6FlatRules.BoundImage" />; the only one on every retail flat sprite); its display palette is kept
///         as a typed palette (<see cref="XnGineModelPalettes.AddBsi" />: the HICL GAME.EXE draws a FLAT through at full
///         light, the CMAP only for an image without one; index 0 opaque as BMT has always drawn Battlespire flats); the
///         image keeps the whole BSI entry as Original, and a conversion read adds an indexed PNG of frame 0
///         through the codec (a standard payload, or a frame-0 derivation when the entry holds more, which both writers
///         report Degraded). An inspection read decodes nothing.
///     </para>
///     <para>
///         Anchor, read from GAME.EXE V1.5 and emulated (RE-28 B1, verified independently; <see cref="AnchorRule" />):
///         sub_3D724 submits every BS6 FLAT (object type 0x21) with the constant flags 1 (0x3DBC0), which selects the
///         centered corner handler sub_8B840 (jump table 0xF50DC, entries 0 and 1): the corners are the flat's position
///         plus the flat matrix times (+-W s / 2, +-H s / 2), s the size of one texel, and the loader adds nothing to POSI
///         (0x253F2..0x25407, then sub_25B21 only buckets the object). So the quad is CENTERED on the node origin (the
///         flat's POSI); a retail control agrees: the fire sprites (flmw00, flmw01, flam00) stand on the fire pits,
///         torches and fireplaces below them for 55 of 62 placements when centered, for 0 of 62 when base-anchored
///         (receipt <c>bs6_flat_anchor_control.json</c>, TestOutput/xngine-chirality-v2-20261006).
///     </para>
///     <para>
///         Size, read from GAME.EXE V1.5, emulated on the retail bytes and verified independently 2026-10-07
///         (<see cref="SizeRule" />, <see cref="SizeRuleId" />): GAME.EXE draws a texel s16[record +0x16] / 256 world units
///         across on both axes (0x8B747..0x8B76A) and adds a constant 0 for a FLAT (0x3DBBE), so SCAL never enters, and
///         record +0x16 is the bound image's BHDR +22 copied verbatim (<see cref="BsiImageHeader.DrawScale" />). In native
///         units (256 per world unit) a texel is exactly DrawScale across, so a W x H sprite is W x DrawScale wide and
///         H x DrawScale tall: W x 256 by H x 256 for the three fire sprites, 66 to 125 per texel for the 15 character
///         sprites, which the former assumption of one world unit per texel drew two to four times too large. A
///         non-positive DrawScale (no retail sprite) leaves the sprite unresolved.
///     </para>
///     <para>
///         The quad stands up +Y, its readable side facing +Z, two triangles wound counter-clockwise seen from +Z, normals
///         flat. The material is the XnGine one: opaque, double-sided (the legacy export emitted the quad twice for that),
///         lit, metallic 0, roughness 1. UVs run (0, 0) top-left to (1, 1) bottom-right, u along the quad's +X (the
///         camera's right) and v down it, as GAME.EXE draws a flat (RE-28 U7 to U9: read, emulated and verified): the
///         flat's texture origin is the (-h, top) corner (0x8B7DC..0x8B803), u runs along column 0 of the flat matrix and v
///         along column 1 (0x89F6C..0x8A084), the rasterizers write left to right, and the only mirror, bit 0x20 of the
///         flags (0x8BC22..0x8BC51), never reaches a FLAT, which is submitted with the constant flags 1.
///     </para>
///     <para>
///         Billboard, read from GAME.EXE and emulated (<see cref="FacingEvidence" />): one flat matrix per frame from the
///         camera pitch alone makes all flats parallel and upright, facing along the camera's horizontal forward:
///         camera-plane aim locked about +Y (<see cref="SceneBillboardAxisFrame.Document" />, rigid, no separate roll),
///         never toward the camera position. Shared has no legacy presentation mode for that declaration
///         (<see cref="SceneNodePresentation" /> derives only the unlocked camera plane and the position-aimed AxialY, and
///         its source validation rejects a legacy billboard that disagrees with the typed one), so the node carries the
///         exact typed billboard and no presentation, as the Daggerfall and Redguard scenes' flats do: Shared's presentation
///         workspace evaluates it as declared, the GLB writer keeps the rest pose (Degraded) with the declaration in its
///         extras, and the Blender package builds the document-locked facing constraint.
///     </para>
/// </remarks>
internal sealed class Bs6SceneSprites
{
    /// <summary>The source format of a sprite document (an intermediate the composition re-states).</summary>
    public const string SpriteFormat = "bmt.battlespire.bs6.flat";

    /// <summary>The native row kind of a sprite.</summary>
    public const string SpriteKind = "bmt.battlespire.bs6.sprite";

    /// <summary>
    ///     The payload version of a sprite row: 2 since 2026-10-07 (the bound image's index, its BHDR +22 draw scale and
    ///     <see cref="SizeRuleId" />, where version 1 carried an assumed <c>worldUnitsPerPixel</c>).
    /// </summary>
    public const int SpritePayloadVersion = 2;

    /// <summary>
    ///     The id of the size rule every sprite quad follows. Version 2 since 2026-10-07, BHDR +22 / 256 world units per
    ///     texel, traced; version 1, unnamed until then, was one world unit per texel (Assumed).
    /// </summary>
    public const string SizeRuleId = "bmt.battlespire.bs6.flat-size/2";

    /// <summary>The size rule every sprite quad follows.</summary>
    public const string SizeRule =
        "W x s by H x s world units, s = s16 BHDR +22 / 256 of the bound (last) image, so DrawScale native units per " +
        "texel; read from GAME.EXE V1.5, emulated on the retail bytes and verified (2026-10-07): sub_8B6F0 reads fild " +
        "word [record +0x16] at 0x8B747, record being a verbatim copy of the image's BHDR (sub_741C8 copies each BHDR " +
        "at 0x7436F; the last is bound), scaled by the 1/256 double at 0xD9734 (0x89DCA); a FLAT adds a constant 0 " +
        "(0x3DBBE), so SCAL is not the size (0 on 2,262 of 2,272 retail flats); retail: 256 on the three fire sprites, " +
        "66 to 125 on the 15 character sprites";

    /// <summary>The anchor rule every sprite quad follows.</summary>
    public const string AnchorRule =
        "centered on POSI, read from GAME.EXE V1.5 and emulated (RE-28 B1, verified): sub_3D724 submits every BS6 FLAT " +
        "(object type 0x21, created at 0x2535F) with the constant flags 1 (0x3DBC0), selecting the centered corner " +
        "handler sub_8B840 (jump table 0xF50DC entries 0 and 1; corners pos + M(+-W s / 2, +-H s / 2)), and the loader " +
        "adds nothing after POSI (0x253F2..0x25407, sub_25B21 only buckets); retail control: the fire sprites stand on " +
        "the fire pits, torches and fireplaces below them for 55 of 62 placements centered, 0 of 62 base-anchored";

    /// <summary>The facing evidence every sprite billboard declares.</summary>
    public const string FacingEvidence =
        "read from GAME.EXE V1.5 and emulated (RE-28 U7 and B1, verified independently): each frame sub_89E18 builds " +
        "the flat matrix from build(camera pitch [0xF4EDC], 0, 0) (0x89E3B..0x89E7C; the identity when the debug value " +
        "[0xF5908] is 100) scaled by positive factors, and stores its columns U = M(1, 0, 0) and V = M(0, 1, 0) " +
        "(0x89F6C..0x8A084); sub_8B6F0 puts every flat's corners at its view position plus that matrix times its " +
        "corner offsets through the handler table 0xF50DC (0x8B7CB): all flats are parallel and upright, their width " +
        "along the camera's horizontal right, their normal the camera's horizontal forward (camera-plane aim locked " +
        "about the vertical, never toward the camera position); a BS6 FLAT is submitted with the constant flags 1 " +
        "(0x3DBC0), so it is never mirrored";

    private readonly Dictionary<string, Bs6SceneSprite> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationToken _cancellationToken;
    private readonly IXnGineTextureCodec _codec;
    private readonly ModelReadContext _context;
    private readonly ModelSourceItem _level;
    private readonly List<Bs6SceneSprite> _order = [];

    /// <summary>Creates the builder for one level read.</summary>
    /// <param name="level">The level occurrence whose companions are resolved.</param>
    /// <param name="context">The level's read context (resolver and purpose).</param>
    /// <param name="codec">The pixel codec (a spy in tests; a conversion read only).</param>
    /// <param name="cancellationToken">Cancels resolution and reads.</param>
    public Bs6SceneSprites(ModelSourceItem level, ModelReadContext context, IXnGineTextureCodec codec,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(codec);
        _level = level;
        _context = context;
        _codec = codec;
        _cancellationToken = cancellationToken;
    }

    /// <summary>Every sprite resolved so far, in first-use order.</summary>
    public IReadOnlyList<Bs6SceneSprite> Resolved => _order;

    /// <summary>The billboard every sprite quad declares (see the type remarks).</summary>
    public static SceneBillboard Billboard { get; } = new(SceneBillboardAim.CameraPlane, Vector3.UnitY, true,
        Vector3.Zero, Vector3.Zero, null, Vector3.UnitZ, Vector3.UnitY, null, SceneBillboardAxisFrame.Document,
        facingProvenance: SceneValueProvenance.ReverseEngineered, facingEvidence: FacingEvidence);

    /// <summary>Resolves one sprite name once.</summary>
    /// <param name="name">The FILN name.</param>
    /// <returns>The sprite, resolved or with its reason.</returns>
    public Bs6SceneSprite Resolve(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        _cancellationToken.ThrowIfCancellationRequested();
        if (!_byName.TryGetValue(name, out var sprite))
        {
            sprite = Load(name);
            _byName.Add(name, sprite);
            _order.Add(sprite);
        }

        return sprite;
    }

    /// <summary>
    ///     The quad's four vertices in native units for a W x H sprite (see the type remarks): top-left, top-right,
    ///     bottom-right, bottom-left, centered on the origin as GAME.EXE's handler sub_8B840 centers a FLAT on its POSI,
    ///     normals zero (flat shading derives them).
    /// </summary>
    /// <param name="width">The sprite width in pixels.</param>
    /// <param name="height">The sprite height in pixels.</param>
    /// <param name="drawScale">
    ///     The bound image's BHDR +22 (<see cref="BsiImageHeader.DrawScale" />): one texel spans drawScale / 256 world
    ///     units, so drawScale native units.
    /// </param>
    /// <returns>The vertices.</returns>
    public static SceneVertex[] QuadVertices(int width, int height, int drawScale)
    {
        var scale = Bs6FlatRules.WorldUnitsPerTexel(drawScale) * Bs6SceneUnits.NativeUnitsPerWorldUnit;
        var half = width * scale / 2f;
        var top = height * scale / 2f;
        var white = Vector4.One;
        return
        [
            new SceneVertex(new Vector3(-half, top, 0f), Vector3.Zero, white, new Vector2(0f, 0f)),
            new SceneVertex(new Vector3(half, top, 0f), Vector3.Zero, white, new Vector2(1f, 0f)),
            new SceneVertex(new Vector3(half, -top, 0f), Vector3.Zero, white, new Vector2(1f, 1f)),
            new SceneVertex(new Vector3(-half, -top, 0f), Vector3.Zero, white, new Vector2(0f, 1f))
        ];
    }

    /// <summary>The quad's triangles, counter-clockwise seen from +Z.</summary>
    public static IReadOnlyList<int> QuadIndices { get; } = [0, 3, 2, 0, 2, 1];

    private Bs6SceneSprite Load(string name)
    {
        var culture = CultureInfo.InvariantCulture;
        if (string.IsNullOrWhiteSpace(name))
        {
            return Unresolved(name, "the flat names no sprite");
        }

        var companions = new XnGineCompanionFiles(_level, _context, Bs6SceneMemory.SpriteAllowance, _cancellationToken);
        var requested = name.ToUpperInvariant() + ".BSI";
        var file = companions.TryRead(requested, out var reason);
        _cancellationToken.ThrowIfCancellationRequested();
        if (file is null)
        {
            return Unresolved(name, reason!);
        }

        BsiFileHeaders headers;
        try
        {
            headers = BsiFile.ReadHeaders(file.Bytes, file.FileName);
        }
        catch (InvalidDataException error)
        {
            return Unresolved(name, file.FileName + " does not read: " + error.Message);
        }

        if (headers.Images.Count == 0)
        {
            return Unresolved(name, file.FileName + " holds no drawable image");
        }

        var imageIndex = Bs6FlatRules.BoundImage(headers.Images.Count);
        var image = headers.Images[imageIndex];
        if (image.Width <= 0 || image.Height <= 0)
        {
            return Unresolved(name, file.FileName + " holds no drawable image");
        }

        if (image.DrawScale <= 0)
        {
            return Unresolved(name, string.Create(culture,
                $"{file.FileName} image {imageIndex} has BHDR +22 = {image.DrawScale}: GAME.EXE would draw it " +
                $"zero-sized or turned a half turn (no retail flat sprite does)"));
        }

        var palettes = new XnGineModelPalettes();
        var paletteIndex = palettes.AddBsi(file, image, out var paletteReason);
        var frame0 = headers.Images.Count > 1 || image.FrameCount > 1
            ? string.Create(culture,
                $"{headers.Images.Count} images, {image.FrameCount} frames; image {imageIndex} (the bound one) " +
                $"frame 0 only")
            : null;
        var images = new List<SceneImage>(1);
        var diagnostics = new List<SceneDiagnostic>();
        string? imageReason = null;
        if (paletteIndex is { } palette)
        {
            var built = BuildImage(name, file, headers, image, imageIndex, palettes.Palettes[palette], palette, frame0);
            if (built.Image is { } sceneImage)
            {
                images.Add(sceneImage);
            }
            else
            {
                imageReason = built.Reason;
            }
        }
        else
        {
            imageReason = paletteReason;
        }

        if (imageReason is not null)
        {
            diagnostics.Add(Bs6SceneDiagnostics.Create(Bs6SceneDiagnostics.SpriteUntextured, string.Create(culture,
                $"flat sprite {name}: {imageReason}; the quad is placed untextured (white)")));
        }

        var document = BuildDocument(name, image.Width, image.Height, image.DrawScale, images, palettes.Palettes,
            diagnostics, SpriteRow(name, file, headers, image, imageIndex, paletteIndex, frame0, images.Count > 0,
                imageReason));
        return new Bs6SceneSprite(name, document, Bs6SceneMeshes.PlacementShape(document), image.Width, image.Height,
            frame0 is not null && images.Count > 0, null);
    }

    private (SceneImage? Image, string? Reason) BuildImage(string name, XnGineCompanionFile file,
        BsiFileHeaders headers, BsiImageHeader image, int imageIndex, ScenePalette palette, int paletteIndex,
        string? frame0)
    {
        var culture = CultureInfo.InvariantCulture;
        var compression = image.Compression == 0 ? null : string.Create(culture, $"line-table-{image.Compression}");
        var descriptor = new SceneTextureDescriptor(image.Width, image.Height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, image.Width, image.Height)],
            pixelFormatNamespace: XnGineModelTextures.PixelFormatNamespace, pixelFormatCode: "bsi-image",
            bitsPerPixel: 8, channels: SceneTextureChannels.Indexed, compression: compression,
            colorSpace: SceneColorSpace.Srgb, colorSpaceProvenance: SceneValueProvenance.Assumed,
            colorSpaceEvidence: XnGineModelTextures.ColorSpaceEvidence, alphaMeaning: SceneAlphaMeaning.Opaque,
            layout: image.Compression == 0 ? "row-major" : null);
        var original = new SceneImagePayload(XnGineModelTextures.BsiContainer, file.Bytes);
        var location = new SceneSourceLocation(file.Identity, "entry", 0, file.Bytes.Length, file.Item.Reference);
        SceneStandardImagePayload? standard = null;
        var derivation = frame0 is null ? null : Frame0Derivation(frame0, headers.Images.Count, imageIndex,
            image.FrameCount, null, image.Width, image.Height);
        if (_context.Purpose != ModelReadPurpose.Inspection)
        {
            byte[] png;
            try
            {
                var codec = new Bs6SceneTextureCodec(_codec, _cancellationToken);
                var indices = codec.DecodeBsiImageFrame0(file.Bytes, file.FileName, imageIndex);
                png = codec.EncodeIndexedPng(image.Width, image.Height, indices,
                    XnGineModelPalettes.PlteBytes(palette), XnGineModelPalettes.TransparencyBytes(palette));
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException)
            {
                return (null, string.Create(culture,
                    $"{file.FileName} image {imageIndex} does not decode: {error.Message}"));
            }

            var payload = new SceneImagePayload(XnGineModelTextures.PngContainer, png);
            if (frame0 is not null)
            {
                derivation = Frame0Derivation(frame0, headers.Images.Count, imageIndex, image.FrameCount, payload,
                    image.Width, image.Height);
            }
            else
            {
                standard = new SceneStandardImagePayload(payload, PngDescriptor(image.Width, image.Height),
                    "indices unchanged; palette expanded by " + palette.ExpansionRule.Id,
                    string.Create(culture,
                        $"frame 0, image 0's only frame and the entry's only image, decoded by BsiFile from {file.FileName} " +
                        $"(compression {image.Compression}) and written unchanged as 8-bit PNG palette samples; PLTE holds " +
                        $"the {palette.Entries.Count} entries of palette '{palette.Name}' exactly as expanded; no tRNS (the " +
                        $"palette declares no transparent index)"));
            }
        }

        var source = new SceneImageSource(XnGineModelTextures.BsiContainer, descriptor, original, location, standard,
            derivation: derivation, origin: SceneImageOrigin.SourceReference, paletteIndex: paletteIndex);
        return (new SceneImage(name.ToLowerInvariant(), source), null);
    }

    private static ModelDocument BuildDocument(string name, int width, int height, int drawScale,
        List<SceneImage> images, IReadOnlyList<ScenePalette> palettes, IReadOnlyList<SceneDiagnostic> diagnostics,
        JsonObject row)
    {
        var textured = images.Count > 0;
        var material = new SceneMaterial(name.ToLowerInvariant(), Vector4.One,
            textured ? new SceneTextureBinding(0, 0) : null, alphaMode: SceneAlphaMode.Opaque, alphaCutoff: 0.5f,
            doubleSided: true, unlit: false)
        {
            LightingModel = SceneLightingModel.MetallicRoughness,
            MetallicFactor = 0f,
            RoughnessFactor = 1f
        };
        var primitive = new ScenePrimitive(name.ToLowerInvariant(), QuadVertices(width, height, drawScale), QuadIndices,
            materialIndex: 0, normalMode: SceneNormalMode.Flat)
        {
            NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat)
        };

        // The exact typed billboard and no legacy presentation: SceneNodePresentation.FromSourceBillboard has no mode for a
        // document-locked camera-plane facing (it throws), and an AxialY presentation beside it fails Shared's source
        // validation (the legacy billboard must equal the one TryDeriveBillboard derives from the typed declaration).
        var node = new SceneNode(name.ToLowerInvariant(), Matrix4x4.Identity, meshIndex: 0)
        {
            Role = SceneNodeRole.Transform,
            Billboard = Billboard
        };
        var samplers = new List<SceneSampler>(1);
        if (textured)
        {
            samplers.Add(new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat));
        }

        var target = textured
            ? new SceneElementRef(SceneElementKind.Image, 0)
            : new SceneElementRef(SceneElementKind.Document);
        return new ModelDocument(SpriteFormat, name.ToLowerInvariant(),
            [new SceneDefinition(name.ToLowerInvariant(), [0])], [node],
            [new SceneMesh(name.ToLowerInvariant(), [primitive])], materials: [material], images: images,
            samplers: samplers, diagnostics: diagnostics, units: Bs6SceneUnits.Units, sourceBasis: Bs6SceneUnits.Basis,
            nativeStates: [new SceneNativeState(target, SpriteKind, SpritePayloadVersion, row.ToJsonString())],
            palettes: palettes);
    }

    private static JsonObject SpriteRow(string name, XnGineCompanionFile file, BsiFileHeaders headers,
        BsiImageHeader image, int imageIndex, int? paletteIndex, string? frame0, bool textured, string? reason)
    {
        return new JsonObject
        {
            ["sprite"] = name,
            ["companion"] = file.RequestedName,
            ["companionReference"] = file.Identity,
            ["companionSha256"] = file.Sha256,
            ["image"] = imageIndex,
            ["width"] = image.Width,
            ["height"] = image.Height,
            ["drawScale"] = image.DrawScale,
            ["frames"] = image.FrameCount,
            ["images"] = headers.Images.Count,
            ["compression"] = image.Compression,
            ["palette"] = paletteIndex,
            ["textured"] = textured,
            ["untexturedReason"] = reason,
            ["frame0"] = frame0,
            ["sizeRuleId"] = SizeRuleId,
            ["sizeRule"] = SizeRule,
            ["anchorRule"] = AnchorRule,
            ["billboard"] =
                "CameraPlane aim locked about document +Y (axis frame Document, rigid, no roll): GAME.EXE's facing " +
                "(ReverseEngineered)"
        };
    }

    private static SceneTextureDescriptor PngDescriptor(int width, int height)
    {
        return new SceneTextureDescriptor(width, height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height)], bitsPerPixel: 8,
            channels: SceneTextureChannels.Indexed, colorSpace: SceneColorSpace.Srgb,
            colorSpaceProvenance: SceneValueProvenance.Assumed, colorSpaceEvidence: XnGineModelTextures.ColorSpaceEvidence,
            alphaMeaning: SceneAlphaMeaning.Opaque, layout: "row-major");
    }

    private static SceneImageDerivation Frame0Derivation(string reason, int images, int image, int frames,
        SceneImagePayload? payload, int width, int height)
    {
        var details = new JsonObject { ["images"] = images, ["frames"] = frames, ["image"] = image, ["frame"] = 0 };
        return new SceneImageDerivation(XnGineModelTextures.Frame0Recipe, [], details.ToJsonString(), reason, payload,
            payload is null ? null : PngDescriptor(width, height));
    }

    private static Bs6SceneSprite Unresolved(string name, string reason)
    {
        return new Bs6SceneSprite(name, null, null, 0, 0, false, reason);
    }
}
