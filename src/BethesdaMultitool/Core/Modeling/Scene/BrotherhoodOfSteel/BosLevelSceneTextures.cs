using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The images and palettes of a level's world document (BoS level plan, slice S4: "one image per element (palettized,
///     lossless)"): one image per textured element, decoded from its texture-pack descriptor (slice S3), one palette per
///     distinct palette block, and the slot-7 water texture.
/// </summary>
/// <remarks>
///     <para>
///         World textures: the encoded texture is spread over its chunk (its data area, its 16 x 16 blocks and a palette
///         block other textures of the chunk share, spec 9.3 to 9.5), so no per-texture original exists; each image is a
///         DERIVED image (<see cref="DecodeRecipe" />) whose details name the chunk and descriptor, with the pack kept as raw
///         bytes in <c>bmt.bos.level.textures</c> under full native detail. A conversion read decodes it
///         (<see cref="BosWorldTextureCodec" />) into an indexed PNG of the indices exactly as decoded and the LOGICAL
///         palette's RGB (PS2 un-swizzled through the GS CSM1 order, Xbox as stored, spec 9.7) with no tRNS: lossless in
///         the indices and colors. Alpha is kept raw in the palette (PS2 0..0x80, Xbox 0..255); what it means is not
///         established (spec 17.2), so the images declare <see cref="SceneAlphaMeaning.Unknown" />, the PNG carries none
///         and every element material is opaque. Texels of omitted blocks are index 0 (never sampled, spec 9.4). The Xbox
///         loader's saturation boost is not applied (<see cref="BosLevelSceneFormat.XboxSaturationRule" />): the colors
///         are the disc's. An inspection read decodes no pixel: its images carry the provenance and no payload.
///     </para>
///     <para>
///         Water: the slot-7 section is a PS2 <c>.tex</c> (<see cref="BosTexture" />) or an Xbox P8 texture
///         (<see cref="BosXboxTexture" />); its image keeps the section as its original and, on a conversion read, adds an
///         indexed PNG whose tRNS is the alpha the water's blend material uses
///         (<see cref="BosLevelSceneFormat.WaterAlphaRule" />): the PS2 CLUT alpha read with BosTexture's GS convention,
///         or the Xbox palette's stored alpha byte.
///     </para>
/// </remarks>
internal sealed class BosLevelSceneTextures
{
    /// <summary>The container of a world texture image (a descriptor of a texture-pack chunk).</summary>
    public const string WorldTextureContainer = "bmt.bos.world-texture";

    /// <summary>The container of a world texture palette (a palette block's 256 stored colors).</summary>
    public const string PaletteContainer = "bmt.bos.world-texture-palette";

    /// <summary>The container of the slot-7 water texture (a PS2 <c>.tex</c> section).</summary>
    public const string WaterContainer = "bmt.bos.tex";

    /// <summary>The container of the slot-7 water texture on the Xbox (a P8 texture section).</summary>
    public const string XboxWaterContainer = "bmt.bos.xbox-tex";

    /// <summary>The standard PNG container.</summary>
    public const string PngContainer = "png";

    /// <summary>The source pixel-format namespace.</summary>
    public const string PixelFormatNamespace = "bmt.bos";

    /// <summary>The recipe of a world texture image.</summary>
    public const string DecodeRecipe = "bmt.bos.world-texture-decode/1";

    /// <summary>The recipe of the water texture's PNG.</summary>
    public const string WaterRecipe = "bmt.bos.tex-gs-alpha/1";

    /// <summary>The recipe of the Xbox water texture's PNG.</summary>
    public const string XboxWaterRecipe = "bmt.bos.xbox-tex-alpha/1";

    /// <summary>The palette expansion rule of a PS2 world texture palette.</summary>
    public const string PaletteRuleId = "bmt.bos.world-palette.csm1/1";

    /// <summary>The palette expansion rule of an Xbox world texture palette.</summary>
    public const string XboxPaletteRuleId = "bmt.bos.world-palette.linear/1";

    /// <summary>The palette expansion rule of the water texture's CLUT.</summary>
    public const string WaterPaletteRuleId = "bmt.bos.tex-clut.csm1/1";

    /// <summary>The palette expansion rule of the Xbox water texture's palette.</summary>
    public const string XboxWaterPaletteRuleId = "bmt.bos.xbox-tex-palette.linear/1";

    /// <summary>The color space evidence every image states.</summary>
    public const string ColorSpaceEvidence =
        "8-bit display colors of a console palette, read as sRGB (Assumed; the PS2 GS applies no color space, and the " +
        "Xbox draws A8R8G8B8 palettes as stored after its saturation boost, which is not applied)";

    /// <summary>Why an inspection read's world texture image carries no payload.</summary>
    public const string InspectionReason =
        "an inspection read decodes no pixel; a conversion read decodes the descriptor into an indexed PNG";

    /// <summary>The derivation reason every world texture image states.</summary>
    public const string DecodeReason =
        "decoded from its texture-pack descriptor (spec 9.3 to 9.7, BosWorldTextureCodec): the encoded texture shares its " +
        "chunk's palette block and data with the chunk's other textures, so no per-texture original exists; the pack is " +
        "kept as raw bytes in bmt.bos.level.textures under full native detail; indices as decoded (omitted blocks index " +
        "0), palette in logical order, alpha raw in the palette and not in the PNG (its meaning is not established)";

    /// <summary>The evidence of a world texture palette's expansion.</summary>
    public const string PaletteEvidence =
        "a palette block's 256 stored RGBA colors (spec 9.5) in logical order: on the PS2 logical index i is at stored " +
        "position i with bits 3 and 4 swapped (GS CSM1, spec 9.7 [C 0x001A0CC0]); bytes as stored; alpha raw (PS2 " +
        "0..0x80), its meaning not established (spec 17.2)";

    /// <summary>The evidence of an Xbox world texture palette's expansion.</summary>
    public const string XboxPaletteEvidence =
        "a palette block's 256 stored RGBA colors (spec 9.5), stored and read linearly on the Xbox (spec 9.7 [C Xbox " +
        "0x00084710]); bytes as stored; alpha raw (0..255: 0 where the PS2 alpha is 0, else 2a - 1), its meaning not " +
        "established (spec 17.2); the loader's saturation boost not applied";

    /// <summary>The evidence of the Xbox water texture's palette expansion.</summary>
    public const string XboxWaterPaletteEvidence =
        "the P8 texture's 1,024-byte RGBA palette at its data offset, read linearly as BosXboxTexture reads it; alpha raw " +
        "(the byte the loader writes into A8R8G8B8); the saturation boost not applied";

    /// <summary>The evidence of the water texture's CLUT expansion.</summary>
    public const string WaterPaletteEvidence =
        "the .tex CLUT transfer (a 16 x 16 PSMCT32 image in CSM1 order) as BosTexture reads it, in logical order; alpha " +
        "raw (0..0x80)";

    private readonly IBosLevelSceneTextureCodec _codec;
    private readonly CancellationToken _cancellationToken;
    private readonly List<SceneImage> _images = [];
    private readonly BosLevelSceneInputs _inputs;
    private readonly Dictionary<(int Cell, long Offset), int> _paletteByBlock = new();
    private readonly Dictionary<(int Cell, long Offset), string> _paletteProblems = new();
    private readonly List<ScenePalette> _palettes = [];
    private readonly ModelReadPurpose _purpose;
    private (int? Image, string? Reason)? _water;

    /// <summary>Creates the builder for one level read.</summary>
    /// <param name="inputs">The loaded level.</param>
    /// <param name="purpose">The read's purpose: an inspection read decodes no pixel.</param>
    /// <param name="codec">Every pixel operation (a spy in tests).</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    public BosLevelSceneTextures(BosLevelSceneInputs inputs, ModelReadPurpose purpose, IBosLevelSceneTextureCodec codec,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(codec);
        _inputs = inputs;
        _purpose = purpose;
        _codec = codec;
        _cancellationToken = cancellationToken;
    }

    /// <summary>The one sampler every image binds: repeat (retail UVs never leave [0, 1], so it is not exercised).</summary>
    public static IReadOnlyList<SceneSampler> Samplers { get; } = [new(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat)];

    /// <summary>The images, in the order bound.</summary>
    public IReadOnlyList<SceneImage> Images => _images;

    /// <summary>The palettes, in the order first bound.</summary>
    public IReadOnlyList<ScenePalette> Palettes => _palettes;

    /// <summary>World textures a conversion read decoded.</summary>
    public int Decoded { get; private set; }

    /// <summary>True when images carry decoded payloads (a conversion read).</summary>
    public bool DecodesPixels => _purpose != ModelReadPurpose.Inspection;

    /// <summary>Texels bound so far (width x height summed over the world texture images), within <see cref="BosLevelSceneFormat.MaximumTexels" />.</summary>
    public long Texels { get; private set; }

    private string PackIdentity => _inputs.PackCompanion?.Identity ?? _inputs.Reference.ToString();

    private AssetReference? PackReference => _inputs.PackCompanion?.Item.Reference;

    private long PackBase => _inputs.Level.TexturePack?.Offset ?? 0;

    /// <summary>Binds one drawable element's texture: its image, or why it is untextured (see the type remarks).</summary>
    /// <param name="element">The element.</param>
    /// <returns>The binding.</returns>
    public BosLevelSceneTextureBinding Bind(BosWorldElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        _cancellationToken.ThrowIfCancellationRequested();
        var culture = CultureInfo.InvariantCulture;
        if (element.TextureCell == 0)
        {
            return new BosLevelSceneTextureBinding
            {
                CellZero = true,
                UntexturedReason = "texture cell 0: the element names no texture"
            };
        }

        if (_inputs.Pack is not { } pack)
        {
            return new BosLevelSceneTextureBinding
            {
                UntexturedReason = "the texture pack does not read: " + (_inputs.PackProblem ?? "not located")
            };
        }

        if (!pack.TryFind(element, out var chunk, out var descriptor))
        {
            return new BosLevelSceneTextureBinding
            {
                UntexturedReason = string.Create(culture,
                    $"cell {element.TextureCell} offset 0x{element.DescriptorOffset:X} names no descriptor of the pack")
            };
        }

        var located = new BosLevelSceneTextureBinding
        {
            Width = descriptor.Width,
            Height = descriptor.Height,
            Chunk = chunk,
            Descriptor = descriptor
        };
        if (descriptor.Problem is { } problem)
        {
            return Untextured(located, problem);
        }

        var texels = (long)descriptor.Width * descriptor.Height;
        if (Texels + texels > BosLevelSceneFormat.MaximumTexels)
        {
            return Untextured(located, string.Create(culture,
                $"its {texels} texels would pass the level's {BosLevelSceneFormat.MaximumTexels}-texel budget ({Texels} bound)"));
        }

        if (PaletteOf(chunk, descriptor, out var paletteProblem) is not { } palette)
        {
            return Untextured(located, paletteProblem);
        }

        if (WorldImage(chunk, descriptor, palette, out var imageProblem) is not { } image)
        {
            return Untextured(located, imageProblem);
        }

        Texels += texels;
        return new BosLevelSceneTextureBinding
        {
            ImageIndex = image,
            PaletteIndex = palette,
            Width = descriptor.Width,
            Height = descriptor.Height,
            Chunk = chunk,
            Descriptor = descriptor
        };
    }

    /// <summary>The water image (built once): its index, or why there is none.</summary>
    /// <returns>The image index and the reason it is null.</returns>
    public (int? Image, string? Reason) Water()
    {
        _water ??= BuildWater();
        return _water.Value;
    }

    /// <summary>A descriptor's own bytes (one stride), as stored.</summary>
    /// <param name="descriptor">The descriptor.</param>
    /// <returns>The hex text.</returns>
    public static string RawHex(BosWorldTextureDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        return Convert.ToHexString(descriptor.Raw.Span);
    }

    private static BosLevelSceneTextureBinding Untextured(BosLevelSceneTextureBinding located, string reason)
    {
        return new BosLevelSceneTextureBinding
        {
            Width = located.Width,
            Height = located.Height,
            Chunk = located.Chunk,
            Descriptor = located.Descriptor,
            UntexturedReason = string.Create(CultureInfo.InvariantCulture,
                $"cell {located.Chunk!.CellNumber} descriptor 0x{located.Descriptor!.Offset:X}: {reason}")
        };
    }

    /// <summary>The palette of a descriptor's palette block, added once per distinct block.</summary>
    private int? PaletteOf(BosWorldTextureChunk chunk, BosWorldTextureDescriptor descriptor, out string problem)
    {
        var key = (chunk.CellNumber, descriptor.PaletteBlockOffset);
        problem = string.Empty;
        if (_paletteByBlock.TryGetValue(key, out var known))
        {
            return known;
        }

        if (_paletteProblems.TryGetValue(key, out var failed))
        {
            problem = failed;
            return null;
        }

        if (!BosWorldTexturePalette.TryRead(chunk.Bytes.Span, descriptor.PaletteBlockOffset, chunk.Platform,
                out var palette, out var error))
        {
            _paletteProblems[key] = error;
            problem = error;
            return null;
        }

        var culture = CultureInfo.InvariantCulture;
        var offset = (int)descriptor.PaletteBlockOffset;
        var stored = chunk.Bytes.Slice(offset, BosWorldTexturePalette.ColourCount * 4);
        var location = new SceneSourceLocation(PackIdentity,
            string.Create(culture, $"cell:{chunk.CellNumber}/palette@0x{offset:X}"),
            PackBase + chunk.PackOffset + offset, stored.Length, PackReference);
        var rule = chunk.Platform == BosPlatform.Ps2
            ? new ScenePaletteRule(PaletteRuleId, SceneValueProvenance.ReverseEngineered, PaletteEvidence)
            : new ScenePaletteRule(XboxPaletteRuleId, SceneValueProvenance.ReverseEngineered, XboxPaletteEvidence);
        _palettes.Add(new ScenePalette(string.Create(culture, $"cell {chunk.CellNumber} palette 0x{offset:X}"),
            ScenePaletteEncoding.Rgba8, PaletteContainer, stored, Entries(palette.Colours), rule, location));
        var index = _palettes.Count - 1;
        _paletteByBlock[key] = index;
        return index;
    }

    /// <summary>The image of one world texture descriptor (see the type remarks), or null with the reason.</summary>
    private int? WorldImage(BosWorldTextureChunk chunk, BosWorldTextureDescriptor descriptor, int palette,
        out string problem)
    {
        var culture = CultureInfo.InvariantCulture;
        problem = string.Empty;
        var stride = BosWorldTexturePack.DescriptorStride(chunk.Platform);
        var location = new SceneSourceLocation(PackIdentity,
            string.Create(culture, $"cell:{chunk.CellNumber}/descriptor@0x{descriptor.Offset:X}"),
            PackBase + chunk.PackOffset + descriptor.Offset, stride, PackReference);
        var details = new JsonObject
        {
            ["cell"] = chunk.CellNumber,
            ["chunkPackOffset"] = chunk.PackOffset,
            ["descriptorOffset"] = descriptor.Offset,
            ["width"] = descriptor.Width,
            ["height"] = descriptor.Height,
            ["paletteBlockOffset"] = descriptor.PaletteBlockOffset,
            ["blocks"] = descriptor.Blocks.Count,
            ["missingBlocks"] = descriptor.MissingBlocks,
            ["platform"] = chunk.Platform.ToString()
        }.ToJsonString();
        SceneImageSource source;
        if (!DecodesPixels)
        {
            source = new SceneImageSource(WorldTextureContainer,
                SourceDescriptor(descriptor.Width, descriptor.Height, chunk.Platform), null, location,
                derivation: new SceneImageDerivation(DecodeRecipe, [], details, DecodeReason),
                origin: SceneImageOrigin.Derived, missingReason: InspectionReason, paletteIndex: palette);
        }
        else
        {
            if (!_codec.TryDecodeWorldTexture(chunk, descriptor, out var image, out var error))
            {
                problem = "does not decode: " + error;
                return null;
            }

            var png = _codec.EncodeIndexedPng(image.Width, image.Height, image.Indices, Rgb(image.Palette), []);
            var payload = new SceneImagePayload(PngContainer, png);
            source = new SceneImageSource(WorldTextureContainer,
                SourceDescriptor(descriptor.Width, descriptor.Height, chunk.Platform), null, location,
                derivation: new SceneImageDerivation(DecodeRecipe, [], details, DecodeReason, payload,
                    PngDescriptor(descriptor.Width, descriptor.Height, SceneAlphaMeaning.Unknown)),
                origin: SceneImageOrigin.Derived, paletteIndex: palette);
            Decoded++;
        }

        _images.Add(new SceneImage(string.Create(culture, $"cell{chunk.CellNumber}@0x{descriptor.Offset:X}"), source));
        return _images.Count - 1;
    }

    /// <summary>The slot-7 water image (see the type remarks), or null with the reason.</summary>
    private (int? Image, string? Reason) BuildWater()
    {
        var culture = CultureInfo.InvariantCulture;
        if (_inputs.WaterTexture is not { } bytes)
        {
            return (null, "the slot-7 water texture does not resolve: " + (_inputs.WaterTextureProblem ?? "absent"));
        }

        if (_inputs.Level.Platform == BosPlatform.Xbox)
        {
            return BuildXboxWater(bytes);
        }

        if (!BosTexture.IsTexture(bytes))
        {
            return (null, "the slot-7 section is not a PS2 .tex (BosTexture shape)");
        }

        var width = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2));
        var identity = _inputs.WaterCompanion?.Identity ?? _inputs.Reference.ToString();
        var section = _inputs.Level.Slots[BosLevelRecord.WaterTextureSlot].Section;
        var location = new SceneSourceLocation(identity, "slot:7", section.Offset, bytes.Length,
            _inputs.WaterCompanion?.Item.Reference);
        var descriptor = new SceneTextureDescriptor(width, height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height)],
            pixelFormatNamespace: PixelFormatNamespace, pixelFormatCode: "tex/psmt8", bitsPerPixel: 8,
            channels: SceneTextureChannels.Indexed, colorSpace: SceneColorSpace.Srgb,
            colorSpaceProvenance: SceneValueProvenance.Assumed, colorSpaceEvidence: ColorSpaceEvidence,
            alphaMeaning: SceneAlphaMeaning.Straight, layout: "gs-block");
        var original = new SceneImagePayload(WaterContainer, bytes);
        if (!DecodesPixels)
        {
            _images.Add(new SceneImage("water", new SceneImageSource(WaterContainer, descriptor, original, location,
                origin: SceneImageOrigin.SourceReference)));
            return (_images.Count - 1, null);
        }

        if (!_codec.TryDecodeTexture(bytes, _inputs.FileName + " water texture", out var texture, out var error))
        {
            return (null, "the slot-7 water texture does not decode: " + error);
        }

        if (texture.Clut is not { } clut || texture.Indices is not { } indices || texture.Uploads.Count == 0)
        {
            return (null, "the slot-7 water texture is true color, which the water quad does not bind");
        }

        var clutUpload = texture.Uploads[0];
        var palette = new ScenePalette("water", ScenePaletteEncoding.Rgba8, WaterContainer,
            (ReadOnlyMemory<byte>)bytes.AsMemory(clutUpload.DataOffset, clutUpload.Length), Entries(clut),
            new ScenePaletteRule(WaterPaletteRuleId, SceneValueProvenance.ReverseEngineered, WaterPaletteEvidence),
            new SceneSourceLocation(identity, "slot:7/clut", section.Offset + clutUpload.DataOffset, clutUpload.Length,
                _inputs.WaterCompanion?.Item.Reference));
        _palettes.Add(palette);
        var paletteIndex = _palettes.Count - 1;
        var transparency = new byte[clut.Length];
        for (var i = 0; i < clut.Length; i++)
        {
            var alpha = (byte)(clut[i] >> 24);
            transparency[i] = texture.AlphaIsFlag ? FlagAlpha(alpha) : BosTexture.ScaleAlpha(alpha);
        }

        var png = _codec.EncodeIndexedPng(texture.Width, texture.Height, indices, Rgb(clut), transparency);
        var details = new JsonObject
        {
            ["width"] = texture.Width,
            ["height"] = texture.Height,
            ["alphaIsFlag"] = texture.AlphaIsFlag,
            ["coveredTexels"] = texture.CoveredTexels
        }.ToJsonString();
        var derivation = new SceneImageDerivation(WaterRecipe, [], details,
            string.Create(culture, $"indices as decoded; PLTE the CLUT's RGB; tRNS: {BosLevelSceneFormat.WaterAlphaRule}"),
            new SceneImagePayload(PngContainer, png),
            PngDescriptor(texture.Width, texture.Height, SceneAlphaMeaning.Straight));
        _images.Add(new SceneImage("water", new SceneImageSource(WaterContainer, descriptor, original, location,
            derivation: derivation, origin: SceneImageOrigin.SourceReference, paletteIndex: paletteIndex)));
        return (_images.Count - 1, null);
    }

    /// <summary>
    ///     The Xbox slot-7 water image: the P8 section (<see cref="BosXboxTexture" />) as its original, and on a conversion
    ///     read an indexed PNG of its indices with the stored palette's RGB and its stored alpha as the tRNS (see
    ///     <see cref="BosLevelSceneFormat.WaterAlphaRule" />); or null with the reason.
    /// </summary>
    private (int? Image, string? Reason) BuildXboxWater(byte[] bytes)
    {
        if (!BosXboxTexture.IsTexture(bytes))
        {
            return (null, "the slot-7 section is not an Xbox P8 texture (BosXboxTexture shape)");
        }

        var width = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2));
        var identity = _inputs.WaterCompanion?.Identity ?? _inputs.Reference.ToString();
        var section = _inputs.Level.Slots[BosLevelRecord.WaterTextureSlot].Section;
        var location = new SceneSourceLocation(identity, "slot:7", section.Offset, bytes.Length,
            _inputs.WaterCompanion?.Item.Reference);
        var descriptor = new SceneTextureDescriptor(width, height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height)],
            pixelFormatNamespace: PixelFormatNamespace, pixelFormatCode: "xbox-tex/p8", bitsPerPixel: 8,
            channels: SceneTextureChannels.Indexed, colorSpace: SceneColorSpace.Srgb,
            colorSpaceProvenance: SceneValueProvenance.Assumed, colorSpaceEvidence: ColorSpaceEvidence,
            alphaMeaning: SceneAlphaMeaning.Straight, layout: "row-major");
        var original = new SceneImagePayload(XboxWaterContainer, bytes);
        if (!DecodesPixels)
        {
            _images.Add(new SceneImage("water", new SceneImageSource(XboxWaterContainer, descriptor, original, location,
                origin: SceneImageOrigin.SourceReference)));
            return (_images.Count - 1, null);
        }

        if (!_codec.TryDecodeXboxTexture(bytes, _inputs.FileName + " water texture", out var texture, out var error))
        {
            return (null, "the slot-7 water texture does not decode: " + error);
        }

        var paletteBytes = bytes.AsMemory(texture.DataOffset, BosXboxTexture.PaletteLength);
        _palettes.Add(new ScenePalette("water", ScenePaletteEncoding.Rgba8, XboxWaterContainer,
            (ReadOnlyMemory<byte>)paletteBytes, Entries(texture.Palette),
            new ScenePaletteRule(XboxWaterPaletteRuleId, SceneValueProvenance.ReverseEngineered,
                XboxWaterPaletteEvidence),
            new SceneSourceLocation(identity, "slot:7/palette", section.Offset + texture.DataOffset,
                BosXboxTexture.PaletteLength, _inputs.WaterCompanion?.Item.Reference)));
        var paletteIndex = _palettes.Count - 1;
        var transparency = new byte[texture.Palette.Length];
        for (var i = 0; i < transparency.Length; i++)
        {
            transparency[i] = (byte)(texture.Palette[i] >> 24);
        }

        var png = _codec.EncodeIndexedPng(texture.Width, texture.Height, texture.Indices, Rgb(texture.Palette),
            transparency);
        var details = new JsonObject
        {
            ["width"] = texture.Width,
            ["height"] = texture.Height,
            ["flags"] = texture.Flags,
            ["dataOffset"] = texture.DataOffset,
            ["saturationBoosted"] = texture.IsSaturationBoosted
        }.ToJsonString();
        var derivation = new SceneImageDerivation(XboxWaterRecipe, [], details,
            "indices as stored; PLTE the palette's RGB as stored (the loader's saturation boost not applied); tRNS: " +
            BosLevelSceneFormat.WaterAlphaRule,
            new SceneImagePayload(PngContainer, png),
            PngDescriptor(texture.Width, texture.Height, SceneAlphaMeaning.Straight));
        _images.Add(new SceneImage("water", new SceneImageSource(XboxWaterContainer, descriptor, original, location,
            derivation: derivation, origin: SceneImageOrigin.SourceReference, paletteIndex: paletteIndex)));
        return (_images.Count - 1, null);
    }

    /// <summary>A flag alpha (0 or 1 on every sampled texel) as 0 or 255, as BosTexture renders it.</summary>
    private static byte FlagAlpha(byte alpha)
    {
        return alpha == 0 ? (byte)0 : (byte)255;
    }

    /// <summary>The source descriptor of a world texture: indexed, Huffman-coded 16 x 16 blocks, alpha meaning unknown.</summary>
    private static SceneTextureDescriptor SourceDescriptor(int width, int height, BosPlatform platform)
    {
        return new SceneTextureDescriptor(width > 0 ? width : (int?)null, height > 0 ? height : (int?)null,
            mipLevels: width > 0 && height > 0
                ? new[] { new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height) }
                : null,
            pixelFormatNamespace: PixelFormatNamespace,
            pixelFormatCode: platform == BosPlatform.Ps2 ? "world-texture/psmt8" : "world-texture/p8", bitsPerPixel: 8,
            channels: SceneTextureChannels.Indexed, compression: "huffman-16x16-blocks", colorSpace: SceneColorSpace.Srgb,
            colorSpaceProvenance: SceneValueProvenance.Assumed, colorSpaceEvidence: ColorSpaceEvidence,
            alphaMeaning: SceneAlphaMeaning.Unknown, layout: "16x16-blocks-row-major");
    }

    /// <summary>The descriptor of an indexed PNG payload.</summary>
    private static SceneTextureDescriptor PngDescriptor(int width, int height, SceneAlphaMeaning alpha)
    {
        return new SceneTextureDescriptor(width, height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height)], bitsPerPixel: 8,
            channels: SceneTextureChannels.Indexed, colorSpace: SceneColorSpace.Srgb,
            colorSpaceProvenance: SceneValueProvenance.Assumed, colorSpaceEvidence: ColorSpaceEvidence,
            alphaMeaning: alpha, layout: "row-major");
    }

    /// <summary>Packed R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24 colors as palette entries, alpha raw.</summary>
    private static ScenePaletteEntry[] Entries(uint[] colors)
    {
        var entries = new ScenePaletteEntry[colors.Length];
        for (var i = 0; i < colors.Length; i++)
        {
            var color = colors[i];
            entries[i] = new ScenePaletteEntry((byte)color, (byte)(color >> 8), (byte)(color >> 16),
                (byte)(color >> 24));
        }

        return entries;
    }

    /// <summary>Packed colors as PLTE bytes (R, G, B per entry).</summary>
    private static byte[] Rgb(uint[] colors)
    {
        var rgb = new byte[colors.Length * 3];
        for (var i = 0; i < colors.Length; i++)
        {
            rgb[i * 3] = (byte)colors[i];
            rgb[i * 3 + 1] = (byte)(colors[i] >> 8);
            rgb[i * 3 + 2] = (byte)(colors[i] >> 16);
        }

        return rgb;
    }
}
