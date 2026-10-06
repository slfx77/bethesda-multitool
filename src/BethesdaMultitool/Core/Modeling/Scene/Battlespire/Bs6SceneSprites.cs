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
///     sprite's BSI image, image 0 frame 0, with an AxialY <see cref="SceneBillboard" />, in the cut-1c XnGine document
///     conventions (native units, +Y up), once per distinct name so the composer shares it.
/// </summary>
/// <remarks>
///     <para>
///         Resolution and image (the conventions of <c>XnGineModelTextures</c> for a BSI texture, re-stated because a flat
///         names its sprite while a mesh plane stores a base-40 key, and sprite names run to eight characters, past the
///         key's six): <c>NAME.BSI</c> is asked of the read context's companion resolver (BSI.BSA), read within
///         <see cref="Bs6SceneMemory.SpriteAllowance" />, its headers read without decoding, its CMAP kept as a typed
///         palette (<see cref="XnGineModelPalettes.AddCmap" />, 6-bit, index 0 opaque as BMT has always drawn Battlespire
///         flats); the image keeps the whole BSI entry as Original, and a conversion read adds an indexed PNG of frame 0
///         through the codec (a standard payload, or a frame-0 derivation when the entry holds more, which both writers
///         report Degraded). An inspection read decodes nothing.
///     </para>
///     <para>
///         Geometry (Assumed, as the legacy <c>Bs6FlatBillboard</c> states it): one world unit (256 native units) per pixel,
///         so a W x H sprite is a quad W x 256 wide and H x 256 tall, base centred on the node origin (the flat's POSI) and
///         standing up +Y, its readable side facing +Z, two triangles wound counter-clockwise seen from +Z, normals flat.
///         The material is the XnGine one: opaque, double-sided (the legacy export emitted the quad twice for that), lit,
///         metallic 0, roughness 1. UVs are exact: (0, 0) top-left to (1, 1) bottom-right.
///     </para>
///     <para>
///         Billboard (Assumed until GAME.EXE is read, RE item): CameraPosition aim locked about +Y with a fixed up, the
///         form <see cref="SceneNodePresentation" /> derives as AxialY in the +Y-up basis: XnGine flats are drawn turning
///         about the vertical axis to face the viewer (Daggerfall's flats do; Battlespire's billboard code is not read).
///         Both writers keep the quad at its rest pose and report the facing Degraded.
///     </para>
/// </remarks>
internal sealed class Bs6SceneSprites
{
    /// <summary>The source format of a sprite document (an intermediate the composition re-states).</summary>
    public const string SpriteFormat = "bmt.battlespire.bs6.flat";

    /// <summary>The native row kind of a sprite.</summary>
    public const string SpriteKind = "bmt.battlespire.bs6.sprite";

    /// <summary>The world units one sprite pixel spans (Assumed, the legacy <c>Bs6FlatBillboard.WorldUnitsPerPixel</c>).</summary>
    public const int WorldUnitsPerPixel = 1;

    /// <summary>The size rule every sprite quad follows.</summary>
    public const string SizeRule =
        "1 world unit (256 native units) per sprite pixel, base at POSI: a stated assumption of the legacy export " +
        "(Bs6FlatBillboard.WorldUnitsPerPixel); SCAL is not the size (0 on 2,262 of 2,272 retail flats)";

    /// <summary>The facing evidence every sprite billboard declares.</summary>
    public const string FacingEvidence =
        "Assumed: XnGine flats turn about the vertical axis to face the viewer, as Daggerfall's flats do (recalled); " +
        "Battlespire's billboard routine in GAME.EXE is not read";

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
    public static SceneBillboard Billboard { get; } = new(SceneBillboardAim.CameraPosition, Vector3.UnitY, true,
        Vector3.Zero, Vector3.Zero, null, Vector3.UnitZ, Vector3.UnitY, SceneBillboardRoll.FixedUp, null,
        facingProvenance: SceneValueProvenance.Assumed, facingEvidence: FacingEvidence);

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
    ///     bottom-right, bottom-left, normals zero (flat shading derives them).
    /// </summary>
    /// <param name="width">The sprite width in pixels.</param>
    /// <param name="height">The sprite height in pixels.</param>
    /// <returns>The vertices.</returns>
    public static SceneVertex[] QuadVertices(int width, int height)
    {
        var scale = WorldUnitsPerPixel * Bs6SceneUnits.NativeUnitsPerWorldUnit;
        var half = width * scale / 2f;
        var top = (float)height * scale;
        var white = Vector4.One;
        return
        [
            new SceneVertex(new Vector3(-half, top, 0f), Vector3.Zero, white, new Vector2(0f, 0f)),
            new SceneVertex(new Vector3(half, top, 0f), Vector3.Zero, white, new Vector2(1f, 0f)),
            new SceneVertex(new Vector3(half, 0f, 0f), Vector3.Zero, white, new Vector2(1f, 1f)),
            new SceneVertex(new Vector3(-half, 0f, 0f), Vector3.Zero, white, new Vector2(0f, 1f))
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

        if (headers.Images.Count == 0 || headers.Images[0].Width <= 0 || headers.Images[0].Height <= 0)
        {
            return Unresolved(name, file.FileName + " holds no drawable image");
        }

        var image = headers.Images[0];
        var palettes = new XnGineModelPalettes();
        var paletteIndex = palettes.AddCmap(file, image, out var paletteReason);
        var frame0 = headers.Images.Count > 1 || image.FrameCount > 1
            ? string.Create(culture, $"{headers.Images.Count} images, {image.FrameCount} frames; image 0 frame 0 only")
            : null;
        var images = new List<SceneImage>(1);
        var diagnostics = new List<SceneDiagnostic>();
        string? imageReason = null;
        if (paletteIndex is { } palette)
        {
            var built = BuildImage(name, file, headers, image, palettes.Palettes[palette], palette, frame0);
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

        var document = BuildDocument(name, image.Width, image.Height, images, palettes.Palettes, diagnostics,
            SpriteRow(name, file, headers, image, paletteIndex, frame0, images.Count > 0, imageReason));
        return new Bs6SceneSprite(name, document, Bs6SceneMeshes.PlacementShape(document), image.Width, image.Height,
            frame0 is not null && images.Count > 0, null);
    }

    private (SceneImage? Image, string? Reason) BuildImage(string name, XnGineCompanionFile file,
        BsiFileHeaders headers, BsiImageHeader image, ScenePalette palette, int paletteIndex, string? frame0)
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
        var derivation = frame0 is null ? null : Frame0Derivation(frame0, headers.Images.Count, image.FrameCount, null,
            image.Width, image.Height);
        if (_context.Purpose != ModelReadPurpose.Inspection)
        {
            byte[] png;
            try
            {
                var codec = new Bs6SceneTextureCodec(_codec, _cancellationToken);
                var indices = codec.DecodeBsiImageFrame0(file.Bytes, file.FileName, 0);
                png = codec.EncodeIndexedPng(image.Width, image.Height, indices,
                    XnGineModelPalettes.PlteBytes(palette), XnGineModelPalettes.TransparencyBytes(palette));
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException)
            {
                return (null, string.Create(culture, $"{file.FileName} image 0 does not decode: {error.Message}"));
            }

            var payload = new SceneImagePayload(XnGineModelTextures.PngContainer, png);
            if (frame0 is not null)
            {
                derivation = Frame0Derivation(frame0, headers.Images.Count, image.FrameCount, payload, image.Width,
                    image.Height);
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

    private static ModelDocument BuildDocument(string name, int width, int height, IReadOnlyList<SceneImage> images,
        IReadOnlyList<ScenePalette> palettes, IReadOnlyList<SceneDiagnostic> diagnostics, JsonObject row)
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
        var primitive = new ScenePrimitive(name.ToLowerInvariant(), QuadVertices(width, height), QuadIndices,
            materialIndex: 0, normalMode: SceneNormalMode.Flat)
        {
            NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat)
        };
        var node = new SceneNode(name.ToLowerInvariant(), Matrix4x4.Identity, meshIndex: 0,
            presentation: SceneNodePresentation.FromSourceBillboard(Billboard, Bs6SceneUnits.Basis))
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
            nativeStates: [new SceneNativeState(target, SpriteKind, 1, row.ToJsonString())], palettes: palettes);
    }

    private static JsonObject SpriteRow(string name, XnGineCompanionFile file, BsiFileHeaders headers,
        BsiImageHeader image, int? paletteIndex, string? frame0, bool textured, string? reason)
    {
        return new JsonObject
        {
            ["sprite"] = name,
            ["companion"] = file.RequestedName,
            ["companionReference"] = file.Identity,
            ["companionSha256"] = file.Sha256,
            ["width"] = image.Width,
            ["height"] = image.Height,
            ["frames"] = image.FrameCount,
            ["images"] = headers.Images.Count,
            ["compression"] = image.Compression,
            ["palette"] = paletteIndex,
            ["textured"] = textured,
            ["untexturedReason"] = reason,
            ["frame0"] = frame0,
            ["worldUnitsPerPixel"] = WorldUnitsPerPixel,
            ["sizeRule"] = SizeRule,
            ["billboard"] = "AxialY: CameraPosition aim locked about +Y, fixed up (Assumed)"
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

    private static SceneImageDerivation Frame0Derivation(string reason, int images, int frames,
        SceneImagePayload? payload, int width, int height)
    {
        var details = new JsonObject { ["images"] = images, ["frames"] = frames, ["image"] = 0, ["frame"] = 0 };
        return new SceneImageDerivation(XnGineModelTextures.Frame0Recipe, [], details.ToJsonString(), reason, payload,
            payload is null ? null : PngDescriptor(width, height));
    }

    private static Bs6SceneSprite Unresolved(string name, string reason)
    {
        return new Bs6SceneSprite(name, null, null, 0, 0, false, reason);
    }
}
