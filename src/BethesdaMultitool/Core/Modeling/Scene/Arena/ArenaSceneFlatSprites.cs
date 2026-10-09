using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     The flat images of one Arena scene (slice B11): each @FLATS name asked for once, through the scene's companion store
///     (loose first, then GLOBAL.BSA), read as ACD.EXE reads a flat and imaged through PAL.COL with palette index 0
///     transparent.
/// </summary>
/// <remarks>
///     <para>
///         Kind, as the flat loader 0000:BED8 picks it: the first letter of the extension, 'D' a <c>.DFA</c>, 'C' a
///         <c>.CFA</c>, anything else an <c>.IMG</c>. A name the author wrote with a leading '-' is never loaded
///         (0000:F248..F272, 0000:BEDF), so it draws nothing; no retail placement names one (0 of 21,299). A <c>.CFA</c> takes
///         the creature projector 0000:C539, whose scale factors are not traced, so it draws nothing here; no retail @FLATS
///         line names one.
///     </para>
///     <para>
///         An <c>.IMG</c> flat: the flat path reads only header +4/+6 (width, height) and the pixels from +12 (verifier
///         receipt <c>c3_header_reads_v107.json</c>: bytes {4..7, 12, 14, 15}, never +0..+3 or +8..+11). It is decoded by
///         <see cref="ArenaImgDecoder" /> (one decode path), which reads the same bytes exactly when the file is a headered
///         image with compression 0, as every retail flat .IMG is (218 of 218 named; the three 4,096-byte wall textures
///         listed with '-' are never placed); a file the decoder reads in another form (headerless, or compressed) draws
///         nothing and says why, and an embedded palette (header flag 0x0100) is ignored, as the flat path never sees it.
///     </para>
///     <para>
///         A <c>.DFA</c> flat: its size is header +6/+8 and the game's frame count its first byte (0000:BF76). Frame 0 is
///         decoded by <see cref="ArenaDfaDecoder" /> (the RLE first frame), measured equal to the game's own frame decoder
///         0000:5656 on six retail files (brazier, candle, torchpst, nlamp1, jster1, pudd: SHA-256 prefixes of the
///         investigator's <c>dfa_control.json</c>, 6/6); a multi-frame file's image is a frame-0 derivation
///         (<see cref="XnGineModelTextures.Frame0Recipe" />), which both writers report Degraded, and its sprite row states
///         the animation rule (<see cref="ArenaFlatRules.AnimationRule" />).
///     </para>
///     <para>
///         The image keeps the whole file as its original; a conversion read adds the indexed PNG of frame 0 (PLTE from
///         PAL.COL as the voxel textures expand it, tRNS making index 0 transparent: <see cref="TransparencyRuleId" />);
///         an inspection read decodes nothing. A sprite whose file reads but whose pixels do not decode, or whose palette
///         is unavailable, keeps its size and draws untextured (white), as the Battlespire and Daggerfall flats do.
///     </para>
/// </remarks>
internal sealed class ArenaSceneFlatSprites
{
    /// <summary>The per-sprite native row kind, targeting the sprite's image.</summary>
    public const string SpriteKind = "bmt.arena.flat.sprite";

    /// <summary>The payload version of a sprite row.</summary>
    public const int SpritePayloadVersion = 1;

    /// <summary>The original container of a static flat.</summary>
    public const string ImageContainer = "IMG";

    /// <summary>The original container of an animated flat.</summary>
    public const string AnimationContainer = "DFA";

    /// <summary>The transparency rule of the flats' palette.</summary>
    public const string TransparencyRuleId = "bmt.arena.palette.flat-index0-transparent/1";

    /// <summary>The pixel-preparation charge of one decoded sprite per texel and frame, beside 16 bytes a texel and 4 KiB.</summary>
    public const int BytesPerPixelCharge = ArenaSceneTextures.BytesPerPixelCharge;

    private readonly CancellationToken _cancellationToken;
    private readonly Dictionary<string, ArenaSceneFlatSprite> _byKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly IArenaSceneTextureCodec _codec;
    private readonly ModelReadContext _context;
    private readonly int _imageBase;
    private readonly List<SceneImage> _images = [];
    private readonly List<ArenaSceneFlatSprite> _order = [];
    private readonly int _paletteBase;
    private readonly List<JsonObject> _rows = [];
    private readonly XnGineCompanionFiles _store;
    private long _chargedBytes;
    private ScenePalette? _palette;
    private bool _paletteLoaded;
    private string? _paletteReason;

    /// <summary>Creates the sprite set of one scene read.</summary>
    /// <param name="context">The scene's read context (its purpose).</param>
    /// <param name="store">The scene's companion store.</param>
    /// <param name="codec">The pixel codec (a spy in tests; a conversion read only).</param>
    /// <param name="imageBase">The document index of this set's first image (after the voxel textures').</param>
    /// <param name="paletteBase">The document index of this set's palette (after the voxel textures').</param>
    /// <param name="cancellationToken">Cancels resolution and decoding.</param>
    public ArenaSceneFlatSprites(ModelReadContext context, XnGineCompanionFiles store, IArenaSceneTextureCodec codec,
        int imageBase, int paletteBase, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(codec);
        ArgumentOutOfRangeException.ThrowIfNegative(imageBase);
        ArgumentOutOfRangeException.ThrowIfNegative(paletteBase);
        _context = context;
        _store = store;
        _codec = codec;
        _imageBase = imageBase;
        _paletteBase = paletteBase;
        _cancellationToken = cancellationToken;
    }

    /// <summary>The transparency rule of the flats' palette (see <see cref="TransparencyRuleId" />).</summary>
    public static ScenePaletteRule TransparencyRule { get; } = new(TransparencyRuleId,
        SceneValueProvenance.ReverseEngineered, ArenaFlatRules.TransparencyRule);

    /// <summary>The images, in first-use order (document index = the set's base + position).</summary>
    public IReadOnlyList<SceneImage> Images => _images;

    /// <summary>The flats' palette (PAL.COL, index 0 transparent) when any image binds it, else none.</summary>
    public IReadOnlyList<ScenePalette> Palettes => _images.Count > 0 && _palette is { } palette ? [palette] : [];

    /// <summary>Every sprite asked for, in first-use order.</summary>
    public IReadOnlyList<ArenaSceneFlatSprite> Resolved => _order;

    /// <summary>The sprite of one @FLATS entry, resolved once per name.</summary>
    /// <param name="flat">The entry.</param>
    /// <returns>The sprite, drawable or with its reason.</returns>
    public ArenaSceneFlatSprite Resolve(ArenaInfFlat flat)
    {
        ArgumentNullException.ThrowIfNull(flat);
        _cancellationToken.ThrowIfCancellationRequested();
        var key = (flat.LeadingDash ? "-" : string.Empty) + flat.TextureName;
        if (!_byKey.TryGetValue(key, out var sprite))
        {
            sprite = Load(flat.TextureName, flat.LeadingDash);
            _byKey.Add(key, sprite);
            _order.Add(sprite);
        }

        return sprite;
    }

    /// <summary>One row per sprite image, targeting it, with the placements counted by the caller.</summary>
    /// <param name="placements">The drawn placements per document image index.</param>
    /// <param name="materials">The materials per document image index.</param>
    /// <returns>The rows.</returns>
    public IReadOnlyList<SceneNativeState> Rows(IReadOnlyDictionary<int, int> placements,
        IReadOnlyDictionary<int, List<int>> materials)
    {
        ArgumentNullException.ThrowIfNull(placements);
        ArgumentNullException.ThrowIfNull(materials);
        var rows = new List<SceneNativeState>(_rows.Count);
        for (var k = 0; k < _rows.Count; k++)
        {
            var image = _imageBase + k;
            var payload = (JsonObject)_rows[k].DeepClone();
            payload["placements"] = placements.GetValueOrDefault(image);
            payload["materials"] = new JsonArray(materials.TryGetValue(image, out var list)
                ? list.Select(static index => (JsonNode?)index).ToArray()
                : Array.Empty<JsonNode?>());
            rows.Add(new SceneNativeState(new SceneElementRef(SceneElementKind.Image, image), SpriteKind,
                SpritePayloadVersion, payload.ToJsonString()));
        }

        return rows;
    }

    /// <summary>The game's kind letter: the first character after the first '.', upper-cased, or '\0' without one.</summary>
    /// <param name="name">The @FLATS name.</param>
    /// <returns>'D', 'C', another letter, or '\0'.</returns>
    public static char KindLetter(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var dot = name.IndexOf('.', StringComparison.Ordinal);
        return dot >= 0 && dot + 1 < name.Length ? char.ToUpperInvariant(name[dot + 1]) : '\0';
    }

    private ArenaSceneFlatSprite Load(string name, bool leadingDash)
    {
        var culture = CultureInfo.InvariantCulture;
        if (leadingDash)
        {
            return Unresolved(name, "the @FLATS line carries a leading '-', which the flat loader skips (0000:F248..F272, " +
                                    "0000:BEDF), so the game loads no image for it");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return Unresolved(name, "the @FLATS line names no file");
        }

        var letter = KindLetter(name);
        if (letter == 'C')
        {
            return Unresolved(name, "a .CFA flat takes the creature projector 0000:C539, whose scale factors are not " +
                                    "traced (no retail @FLATS line names one)");
        }

        var file = _store.TryRead(name, out var reason);
        _cancellationToken.ThrowIfCancellationRequested();
        if (file is null)
        {
            return Unresolved(name, reason ?? "the companion resolver found no file");
        }

        var animated = letter == 'D';
        int width, height, frames;
        if (animated)
        {
            if (file.Bytes.Length < 12)
            {
                return Unresolved(name, string.Create(culture,
                    $"{file.FileName} is {file.Bytes.Length} bytes, shorter than the 12-byte .DFA header"));
            }

            frames = file.Bytes[0];
            width = BinaryPrimitives.ReadUInt16LittleEndian(file.Bytes.AsSpan(6));
            height = BinaryPrimitives.ReadUInt16LittleEndian(file.Bytes.AsSpan(8));
            if (frames == 0)
            {
                return Unresolved(name, file.FileName + " declares no frame (the game's frame choice would divide by 0)");
            }
        }
        else
        {
            ArenaImgLayout layout;
            try
            {
                layout = ArenaImgDecoder.ReadLayout(file.Bytes, file.FileName);
            }
            catch (InvalidDataException error)
            {
                return Unresolved(name, file.FileName + " does not read as an Arena image: " + error.Message);
            }

            if (layout.Form != ArenaImgForm.Headered)
            {
                return Unresolved(name, string.Create(culture,
                    $"{file.FileName} reads as a {layout.Form} image, not a headered flat: the game's flat path would take " +
                    $"its first bytes as the header's size (no retail placement names such a file)"));
            }

            if (layout.Compression != 0)
            {
                return Unresolved(name, string.Create(culture,
                    $"{file.FileName} declares compression 0x{layout.Compression:X2}: the game's flat path draws the bytes " +
                    $"from +12 raw and never reads header +8..+11 (every retail flat .IMG is uncompressed)"));
            }

            width = layout.Width;
            height = layout.Height;
            frames = 1;
        }

        if (width <= 0 || height <= 0)
        {
            return Unresolved(name, string.Create(culture, $"{file.FileName} declares an empty image ({width} x {height})"));
        }

        return Image(name, file, animated, width, height, frames);
    }

    /// <summary>Builds a drawable sprite's image (see the type remarks), or the reason it draws untextured.</summary>
    private ArenaSceneFlatSprite Image(string name, XnGineCompanionFile file, bool animated, int width, int height,
        int frames)
    {
        var culture = CultureInfo.InvariantCulture;
        var palette = LoadPalette();
        if (palette is null)
        {
            return new ArenaSceneFlatSprite(name, animated, width, height, frames, null, null, _paletteReason);
        }

        var container = animated ? AnimationContainer : ImageContainer;
        var frame0 = animated && frames > 1
            ? string.Create(culture,
                $"1 image, {frames} frames; frame 0 only (the game shows frame (counter mod 256) mod {frames} of one " +
                $"global counter)")
            : null;
        SceneStandardImagePayload? standard = null;
        var derivation = frame0 is null ? null : Frame0Derivation(frame0, frames, null, width, height);
        if (_context.Purpose != ModelReadPurpose.Inspection)
        {
            byte[] png;
            try
            {
                png = Encode(file, animated, width, height, frames, palette);
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or ArgumentException)
            {
                return new ArenaSceneFlatSprite(name, animated, width, height, frames, null, null,
                    string.Create(culture, $"{file.FileName} frame 0 does not decode: {error.Message}"));
            }

            var payload = new SceneImagePayload(XnGineModelTextures.PngContainer, png);
            if (frame0 is not null)
            {
                derivation = Frame0Derivation(frame0, frames, payload, width, height);
            }
            else
            {
                standard = new SceneStandardImagePayload(payload, Descriptor(width, height, null, null, true, true),
                    "indices unchanged; palette expanded by " + palette.ExpansionRule.Id + "; index 0 transparent by " +
                    TransparencyRuleId,
                    string.Create(culture,
                        $"{(animated ? "frame 0, the .DFA's only frame, decoded by ArenaDfaDecoder" : "the image decoded by ArenaImgDecoder")} " +
                        $"from {file.FileName} and written unchanged as 8-bit PNG palette samples; PLTE holds the " +
                        $"{palette.Entries.Count} entries of palette '{palette.Name}' exactly as expanded; tRNS makes index 0 " +
                        $"transparent ({TransparencyRuleId})"));
            }
        }

        var descriptor = Descriptor(width, height, animated ? "dfa/rle-frame0-deltas" : "img/headered",
            animated ? "rle-02-frame0" : null, false, !animated);
        var source = new SceneImageSource(container, descriptor, new SceneImagePayload(container, file.Bytes),
            new SceneSourceLocation(file.Identity, animated ? "frame:0" : "image", 0, file.Bytes.Length,
                file.Item.Reference), standard, derivation: derivation, origin: SceneImageOrigin.SourceReference,
            paletteIndex: _paletteBase);
        _images.Add(new SceneImage(name, source));
        var index = _imageBase + _images.Count - 1;
        _rows.Add(SpriteRow(name, file, animated, width, height, frames, standard, derivation));
        return new ArenaSceneFlatSprite(name, animated, width, height, frames, index, null, null);
    }

    /// <summary>Decodes frame 0 through the codec within the flats' pixel budget and writes its indexed PNG.</summary>
    private byte[] Encode(XnGineCompanionFile file, bool animated, int width, int height, int frames, ScenePalette palette)
    {
        // ArenaDfaDecoder decodes every frame, so a .DFA is charged for all of them.
        var charge = (long)width * height * (BytesPerPixelCharge + frames) + 4096;
        if (charge > ArenaSceneMemory.FlatWorkingAllowance - _chargedBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"its {charge} pixel bytes exceed what is left of the {ArenaSceneMemory.FlatWorkingAllowance}-byte flat budget"));
        }

        _chargedBytes += charge;
        var decoded = animated
            ? _codec.DecodeDfaFrame(file.Bytes, file.FileName, 0)
            : _codec.DecodeImage(file.Bytes, file.FileName, 0);
        _cancellationToken.ThrowIfCancellationRequested();
        if (decoded.Width != width || decoded.Height != height)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"the decoder returned {decoded.Width} x {decoded.Height} where the header reads {width} x {height}"));
        }

        var png = _codec.EncodeIndexedPng(width, height, decoded.Indices, XnGineModelPalettes.PlteBytes(palette),
            XnGineModelPalettes.TransparencyBytes(palette));
        _cancellationToken.ThrowIfCancellationRequested();
        return png;
    }

    /// <summary>PAL.COL with index 0 transparent, loaded once, or null with <see cref="_paletteReason" />.</summary>
    private ScenePalette? LoadPalette()
    {
        if (_paletteLoaded)
        {
            return _palette;
        }

        _paletteLoaded = true;
        var file = _store.TryRead(ArenaLevelLibrary.PaletteName, out var reason);
        if (file is null)
        {
            _paletteReason = "PAL.COL is unavailable: " + reason;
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
            new ReadOnlyMemory<byte>(bytes), XnGineModelPalettes.ExpandRgb8(bytes.AsSpan(8, Palette.RgbByteCount)),
            new ScenePaletteRule(ArenaSceneTextures.PaletteRuleId, SceneValueProvenance.ReverseEngineered,
                ArenaSceneTextures.PaletteEvidence),
            new SceneSourceLocation(file.Identity, "palette", 0, bytes.Length, file.Item.Reference),
            transparentIndices: [0], transparencyRule: TransparencyRule);
        return _palette;
    }

    private static JsonObject SpriteRow(string name, XnGineCompanionFile file, bool animated, int width, int height,
        int frames, SceneStandardImagePayload? standard, SceneImageDerivation? derivation)
    {
        var header = file.Bytes;
        string payload;
        if (standard is not null)
        {
            payload = "standard";
        }
        else if (derivation?.Payload is not null)
        {
            payload = "frame-0 derivation (" + XnGineModelTextures.Frame0Recipe + ")";
        }
        else
        {
            payload = "none (inspection read: header only)";
        }

        var row = new JsonObject
        {
            ["sprite"] = name,
            ["companion"] = file.RequestedName,
            ["companionReference"] = file.Identity,
            ["companionSha256"] = file.Sha256,
            ["length"] = header.Length,
            ["form"] = animated ? AnimationContainer : ImageContainer,
            ["width"] = width,
            ["height"] = height,
            ["frames"] = frames,
            ["payload"] = payload,
            ["transparencyRule"] = TransparencyRuleId
        };
        if (animated)
        {
            row["frameCountWord"] = BinaryPrimitives.ReadUInt16LittleEndian(header);
            row["animationRule"] = ArenaFlatRules.AnimationRule;
            row["decoder"] = "ArenaDfaDecoder: frame 0 is the RLE first frame, equal to the game's 0000:5656 on six " +
                             "retail .DFA files (SHA-256 prefixes, 6/6)";
        }
        else
        {
            row["headerOffset"] = new JsonArray(BinaryPrimitives.ReadUInt16LittleEndian(header),
                BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(2)));
            row["headerOffsetRule"] = "header +0..+3 are never read for a flat (0000:C746)";
            row["embeddedPalette"] = (BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(8)) & 0x0100) != 0;
            row["embeddedPaletteRule"] = "never read for a flat: the flat path reads header +4..+7 and the pixels from " +
                                         "+12 only; the flat draws through PAL.COL";
            row["decoder"] = "ArenaImgDecoder: a headered image with compression 0, the bytes from +12 as the game " +
                             "draws them";
        }

        return row;
    }

    private static SceneTextureDescriptor Descriptor(int width, int height, string? code, string? compression,
        bool png, bool rowMajor)
    {
        return new SceneTextureDescriptor(width, height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height)],
            pixelFormatNamespace: png ? null : ArenaSceneTextures.PixelFormatNamespace, pixelFormatCode: png ? null : code,
            bitsPerPixel: 8, channels: SceneTextureChannels.Indexed, compression: compression,
            colorSpace: SceneColorSpace.Srgb, colorSpaceProvenance: SceneValueProvenance.Assumed,
            colorSpaceEvidence: XnGineModelTextures.ColorSpaceEvidence, alphaMeaning: SceneAlphaMeaning.Straight,
            layout: rowMajor ? "row-major" : null);
    }

    private static SceneImageDerivation Frame0Derivation(string reason, int frames, SceneImagePayload? payload,
        int width, int height)
    {
        var details = new JsonObject { ["images"] = 1, ["frames"] = frames, ["image"] = 0, ["frame"] = 0 };
        return new SceneImageDerivation(XnGineModelTextures.Frame0Recipe, [], details.ToJsonString(), reason, payload,
            payload is null ? null : Descriptor(width, height, null, null, true, true));
    }

    private static ArenaSceneFlatSprite Unresolved(string name, string reason)
    {
        return new ArenaSceneFlatSprite(name, false, 0, 0, 0, null, reason, null);
    }
}
