using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>One object texture as an object document binds it: its image and palette, or why the document is untextured.</summary>
internal sealed class BosLevelSceneObjectTexture
{
    /// <summary>The image, or null when untextured.</summary>
    public SceneImage? Image { get; init; }

    /// <summary>The image's palette, or null (an inspection read, or untextured).</summary>
    public ScenePalette? Palette { get; init; }

    /// <summary>The texture's width from its header (0 when it does not read).</summary>
    public int Width { get; init; }

    /// <summary>The texture's height from its header (0 when it does not read).</summary>
    public int Height { get; init; }

    /// <summary>Why the document is untextured, or null.</summary>
    public string? UntexturedReason { get; init; }

    /// <summary>How the bound texture's alpha is drawn (<see cref="BosObjectAlpha" />), or null when untextured.</summary>
    public BosLevelSceneObjectAlpha? Alpha { get; init; }

    /// <summary>True when the document binds an image.</summary>
    public bool IsBound => Image is not null;
}

/// <summary>What the binding mesh says about how an object texture's alpha is drawn (<see cref="BosObjectAlpha" />).</summary>
internal sealed record BosLevelSceneObjectAlphaContext
{
    /// <summary>Where a PS2 class comes from.</summary>
    public const string Ps2ClassSource = "PS2 mesh +0x18 (ALPHA_1)";

    /// <summary>Where an Xbox class comes from when the flags give it.</summary>
    public const string XboxFlagsClassSource = "Xbox mesh +0x10 flags & 0x18";

    /// <summary>Where an Xbox class comes from when the measured exception table gives it.</summary>
    public const string XboxTableClassSource = "BosObjectAlphaTable (the PS2 twin's ALPHA_1, measured)";

    /// <summary>The mesh's class.</summary>
    public required BosObjectAlphaClass Class { get; init; }

    /// <summary>Where the class came from (the constants).</summary>
    public required string ClassSource { get; init; }

    /// <summary>The PS2 mesh's ALPHA_1 register value at <c>+0x18</c>, raw; null on the Xbox.</summary>
    public ulong? Alpha1 { get; init; }

    /// <summary>The PS2 mesh's ALPHA_2 FIX at <c>+0x20</c>; null on the Xbox.</summary>
    public byte? Alpha2Fix { get; init; }

    /// <summary>The mesh's <c>+0x10</c> flags (PS2 u16, Xbox render-flags byte).</summary>
    public required int MeshFlags { get; init; }

    /// <summary>True when the drawn batches draw with blending off (PS2: every context-1 PRIM ABE clear; Xbox: the table).</summary>
    public required bool Unblended { get; init; }

    /// <summary>PS2: context-1 PRIM tags of the drawn submeshes with blending on (0x15C); 0 on the Xbox.</summary>
    public int BlendedTags { get; init; }

    /// <summary>PS2: context-1 PRIM tags of the drawn submeshes with blending off (0x11C); 0 on the Xbox.</summary>
    public int UnblendedTags { get; init; }
}

/// <summary>The alpha decision of an object document's texture (<see cref="BosObjectAlpha.Decide" />).</summary>
internal sealed record BosLevelSceneObjectAlpha
{
    /// <summary>The binding mesh's part of the decision.</summary>
    public required BosLevelSceneObjectAlphaContext Context { get; init; }

    /// <summary>True for a texture bound only to ALPHA_1 0x48 meshes (its Xbox palette stores a' = 2a).</summary>
    public required bool AdditiveTexture { get; init; }

    /// <summary>False when the section's texels could not be counted (the mode is then Opaque).</summary>
    public required bool Counted { get; init; }

    /// <summary>The texture's uploaded texels by PS2 alpha band.</summary>
    public required BosObjectAlphaCounts Counts { get; init; }

    /// <summary>
    ///     Xbox: the uploaded texels the Xbox's ALPHA_REF 0x40 test discards (<see cref="BosObjectAlpha.XboxDiscarded" />),
    ///     which decide a mesh without 0x88 or 0x10; null on the PS2.
    /// </summary>
    public int? XboxDiscarded { get; init; }

    /// <summary>The mode the document's material draws with.</summary>
    public required BosObjectAlphaMode Mode { get; init; }

    /// <summary>The rule the mode follows: the PS2's object rule, or on the Xbox the Xbox's own draw.</summary>
    public string RuleId => XboxDiscarded is null
        ? BosLevelSceneFormat.ObjectAlphaRuleId
        : BosLevelSceneFormat.ObjectXboxAlphaRuleId;
}

/// <summary>
///     The images of the placed objects' textures (BoS level plan, slice S9: "texture = the first type-2 slot after the
///     mesh slot (PS2 BosTexture, Xbox BosXboxTexture)"), one per object document, built as the level's slot-7 water image
///     is (<see cref="BosLevelSceneTextures" />), their alpha lowered by the object rule (<see cref="BosObjectAlpha" />).
/// </summary>
/// <remarks>
///     <para>
///         PS2: the section is a <c>.tex</c> (<see cref="BosTexture" />, shape checked from its header on every read); the
///         image keeps the section as its original and, on a conversion read, adds an indexed PNG of the decoded PSMT8
///         indices with the CLUT's RGB in logical (CSM1-undone) order. Xbox: a P8 texture (<see cref="BosXboxTexture" />),
///         the indices and the palette's RGB through the clump upload's saturation boost, which the console applies when
///         it creates the texture (<see cref="BosLevelSceneFormat.XboxSaturationRule" />; skipped only when the header sets
///         bit 0x08, which no retail texture does); the palette row keeps the stored colors.
///     </para>
///     <para>
///         Alpha (OBJ-ALPHA, <see cref="BosLevelSceneFormat.ObjectAlphaRule" />): on the PS2 the binding mesh's class and
///         blending (<see cref="BosLevelSceneObjectAlphaContext" />) and the texture's uploaded texels counted by alpha band
///         (<see cref="BosTexture.TryCountStoredAlpha" />; no image decoded, so an inspection read decides as a conversion
///         read does) choose the mode, and the PNG's tRNS is <see cref="BosObjectAlpha.Transparency" /> of the stored
///         palette; on the Xbox the Xbox's own draw does (<see cref="BosLevelSceneFormat.ObjectXboxAlphaRule" />): the
///         mesh's render flags (&amp; 0x88 additive; &amp; 0x10 without 0x88 opaque, reflect.xpu's alpha not read) and the
///         uploaded texels the 0x40 test discards
///         (<see cref="BosXboxTexture.TryCountStoredAlpha" />, <see cref="BosObjectAlpha.XboxDecide" />), the tRNS
///         <see cref="BosObjectAlpha.XboxTransparency" /> of the STORED alpha. None when Opaque; the Xbox boost never
///         changes alpha, so the order of the two does not matter; RGB as drawn. The source and the
///         PNG declare the surface drawn: Opaque, Coverage (Mask) or Straight (Blend); an environment weight or an unused
///         alpha is not declared Auxiliary, which Shared's world lowering and glTF image preparation refuse (the slice-S10
///         precedent), and is stated in the derivation and the native rows instead. The palette row keeps the stored
///         alpha (PS2 0..0x80, Xbox 0..254).
///     </para>
///     <para>
///         Budget: each bound texture's width x height is charged to the level's texel budget
///         (<see cref="BosLevelSceneFormat.MaximumTexels" />), after the world's; a texture past it leaves its document
///         untextured with the reason. ⚑ Measured: object textures add at most 1,646,136 texels to a level (both discs).
///     </para>
/// </remarks>
internal sealed class BosLevelSceneObjectTextures
{
    /// <summary>The recipe of a PS2 object texture's PNG (2: the tRNS of the object alpha rule).</summary>
    public const string Ps2Recipe = "bmt.bos.object-texture.tex/2";

    /// <summary>
    ///     The recipe of an Xbox object texture's PNG (2: the tRNS of the object alpha rule; 3: the PLTE through the
    ///     loader's saturation boost; 4: the tRNS of the Xbox's own draw, <see cref="BosLevelSceneFormat.ObjectXboxAlphaRuleId" />).
    /// </summary>
    public const string XboxRecipe = "bmt.bos.object-texture.xbox-tex/4";

    /// <summary>The 256 bins of a stored-alpha histogram.</summary>
    private const int AlphaBins = 256;

    private readonly CancellationToken _cancellationToken;
    private readonly IBosLevelSceneTextureCodec _codec;
    private readonly BosPlatform _platform;
    private readonly ModelReadPurpose _purpose;

    /// <summary>Creates the builder for one level read.</summary>
    /// <param name="platform">The level's console.</param>
    /// <param name="purpose">The read's purpose: an inspection read decodes no pixel.</param>
    /// <param name="codec">Every pixel operation (a spy in tests).</param>
    /// <param name="worldTexels">The texels the world bound before the objects.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    public BosLevelSceneObjectTextures(BosPlatform platform, ModelReadPurpose purpose, IBosLevelSceneTextureCodec codec,
        long worldTexels, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(codec);
        _platform = platform;
        _purpose = purpose;
        _codec = codec;
        _cancellationToken = cancellationToken;
        Texels = worldTexels;
    }

    /// <summary>Texels bound so far, the world's included.</summary>
    public long Texels { get; private set; }

    /// <summary>Object texture images a conversion read decoded.</summary>
    public int DecodedCount { get; private set; }

    /// <summary>
    ///     The power-of-two size the Xbox loader creates a texture at (0x00084EC0 rounds width and height up), which an
    ///     Xbox object UV addresses (the scene's <c>bmt.bos.level.object-uv/1</c> rule).
    /// </summary>
    /// <param name="size">The stored width or height.</param>
    /// <returns>The smallest power of two not below it.</returns>
    public static int PowerOfTwo(int size)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        var p = 1;
        while (p < size)
        {
            p <<= 1;
        }

        return p;
    }

    /// <summary>Binds one texture section (see the type remarks).</summary>
    /// <param name="tag">The texture tag.</param>
    /// <param name="bytes">The section.</param>
    /// <param name="source">Where the section lies: its clump's identity and reference and its offset there.</param>
    /// <param name="context">What the binding mesh says about the alpha.</param>
    /// <returns>The image and palette, or why the document is untextured.</returns>
    public BosLevelSceneObjectTexture Bind(uint tag, byte[] bytes, BosLevelSceneObjectSource source,
        BosLevelSceneObjectAlphaContext context)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);
        _cancellationToken.ThrowIfCancellationRequested();
        var location = source.Location(bytes.Length);
        var ps2 = _platform == BosPlatform.Ps2;
        if (ps2 ? !BosTexture.IsTexture(bytes) : !BosXboxTexture.IsTexture(bytes))
        {
            return Untextured(0, 0, ps2
                ? "the section is not a PS2 .tex (BosTexture: +0x10 = 0x80, +0x1C = 0, +6 x 16 + 0x80 = its length, or that " +
                  "followed by a zero pad of at most 224 bytes in whole qwords)"
                : "the section is not an Xbox P8 texture (BosXboxTexture: flag 0x4000, data offset + 1024 + w x h = its length)");
        }

        var width = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2));
        var texels = (long)width * height;
        if (Texels + texels > BosLevelSceneFormat.MaximumTexels)
        {
            return Untextured(width, height, string.Create(CultureInfo.InvariantCulture,
                $"its {texels} texels would pass the level's {BosLevelSceneFormat.MaximumTexels}-texel budget ({Texels} bound)"));
        }

        var alpha = Alpha(tag, bytes, context, ps2);
        var meaning = Meaning(alpha.Mode);
        var name = Name(tag);
        var descriptor = Descriptor(width, height, ps2, meaning);
        var container = ps2 ? BosLevelSceneTextures.WaterContainer : BosLevelSceneTextures.XboxWaterContainer;
        var original = new SceneImagePayload(container, bytes);
        if (_purpose == ModelReadPurpose.Inspection)
        {
            Texels += texels;
            return new BosLevelSceneObjectTexture
            {
                Image = new SceneImage(name, new SceneImageSource(container, descriptor, original, location,
                    origin: SceneImageOrigin.SourceReference)),
                Width = width,
                Height = height,
                Alpha = alpha
            };
        }

        var decoded = ps2 ? DecodePs2(bytes, name, source) : DecodeXbox(bytes, name, source);
        if (decoded.Problem is { } problem)
        {
            return Untextured(width, height, problem);
        }

        var transparency = ps2
            ? BosObjectAlpha.Transparency(decoded.Colors!, _platform, alpha.AdditiveTexture, context.Class, alpha.Mode)
            : BosObjectAlpha.XboxTransparency(decoded.Colors!, alpha.Mode);
        var png = _codec.EncodeIndexedPng(width, height, decoded.Indices!, Rgb(decoded.Drawn!), transparency);
        var derivation = new SceneImageDerivation(ps2 ? Ps2Recipe : XboxRecipe, [],
            Details(tag, width, height, alpha, decoded.Boosted),
            ps2
                ? BosLevelSceneFormat.ObjectAlphaLowering(context.Class, alpha.Mode)
                : XboxLowering(decoded.Boosted) + "; " +
                  BosLevelSceneFormat.ObjectXboxAlphaLowering(alpha.Mode, context.MeshFlags),
            new SceneImagePayload(BosLevelSceneTextures.PngContainer, png), PngDescriptor(width, height, meaning));
        Texels += texels;
        DecodedCount++;
        return new BosLevelSceneObjectTexture
        {
            Image = new SceneImage(name, new SceneImageSource(container, descriptor, original, location,
                derivation: derivation, origin: SceneImageOrigin.SourceReference, paletteIndex: 0)),
            Palette = decoded.Palette,
            Width = width,
            Height = height,
            Alpha = alpha
        };
    }

    /// <summary>The image name of a texture tag.</summary>
    /// <param name="tag">The tag.</param>
    /// <returns><c>#XXXXXXXX</c>.</returns>
    public static string Name(uint tag)
    {
        return string.Create(CultureInfo.InvariantCulture, $"#{tag:X8}");
    }

    /// <summary>The surface a mode draws, as the source and the PNG declare it.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>Opaque, Coverage (Mask) or Straight (Blend and Additive).</returns>
    public static SceneAlphaMeaning Meaning(BosObjectAlphaMode mode)
    {
        return mode switch
        {
            BosObjectAlphaMode.Mask => SceneAlphaMeaning.Coverage,
            BosObjectAlphaMode.Blend or BosObjectAlphaMode.Additive => SceneAlphaMeaning.Straight,
            _ => SceneAlphaMeaning.Opaque
        };
    }

    private static BosLevelSceneObjectTexture Untextured(int width, int height, string reason)
    {
        return new BosLevelSceneObjectTexture { Width = width, Height = height, UntexturedReason = reason };
    }

    /// <summary>
    ///     The decision: the uploaded texels counted (both purposes alike), then the PS2's rule by band and class, or on the
    ///     Xbox the Xbox's own draw by the render flags and the texels its 0x40 test discards.
    /// </summary>
    private BosLevelSceneObjectAlpha Alpha(uint tag, byte[] bytes, BosLevelSceneObjectAlphaContext context, bool ps2)
    {
        var additive = BosObjectAlphaTable.IsAdditiveTexture(tag);
        var stored = new int[AlphaBins];
        var counted = ps2
            ? BosTexture.TryCountStoredAlpha(bytes, stored)
            : BosXboxTexture.TryCountStoredAlpha(bytes, stored);
        var counts = counted ? BosObjectAlpha.Counts(_platform, stored, additive) : default;
        if (ps2)
        {
            return new BosLevelSceneObjectAlpha
            {
                Context = context,
                AdditiveTexture = additive,
                Counted = counted,
                Counts = counts,
                Mode = counted
                    ? BosObjectAlpha.Decide(context.Class, context.Unblended, counts)
                    : BosObjectAlphaMode.Opaque
            };
        }

        var discarded = counted ? BosObjectAlpha.XboxDiscarded(stored) : 0;
        return new BosLevelSceneObjectAlpha
        {
            Context = context,
            AdditiveTexture = additive,
            Counted = counted,
            Counts = counts,
            XboxDiscarded = discarded,
            Mode = counted ? BosObjectAlpha.XboxDecide(context.MeshFlags, discarded) : BosObjectAlphaMode.Opaque
        };
    }

    /// <summary>
    ///     The derivation details: the tag, the size, the console and the alpha decision with its inputs; on the Xbox also
    ///     whether the PLTE carries the loader's saturation boost.
    /// </summary>
    private string Details(uint tag, int width, int height, BosLevelSceneObjectAlpha alpha, bool boosted)
    {
        var context = alpha.Context;
        var details = new JsonObject
        {
            ["tag"] = Hex(tag),
            ["width"] = width,
            ["height"] = height,
            ["platform"] = _platform.ToString(),
            ["alphaClass"] = context.Class.ToString(),
            ["alpha1"] = context.Alpha1 is { } alpha1 ? Hex(alpha1) : null,
            ["alphaClassSource"] = context.ClassSource,
            ["unblended"] = context.Unblended,
            ["additiveTexture"] = alpha.AdditiveTexture,
            ["alphaMode"] = alpha.Mode.ToString(),
            ["alphaRule"] = alpha.RuleId,
            ["alphaMeaning"] = alpha.XboxDiscarded is null
                ? BosLevelSceneFormat.ObjectAlphaMeaning(context.Class)
                : BosLevelSceneFormat.ObjectXboxAlphaMeaning(context.MeshFlags),
            ["texels"] = alpha.Counts.Texels,
            ["low"] = alpha.Counts.Low,
            ["graded"] = alpha.Counts.Graded,
            ["holes"] = alpha.Counts.Holes,
            ["xboxAlpha"] = XboxAlphaNote(alpha)
        };
        if (_platform == BosPlatform.Xbox)
        {
            details["saturationBoosted"] = boosted;
            details["saturationRuleId"] = BosLevelSceneFormat.XboxSaturationRuleId;
            details["xboxAdditive"] = BosObjectAlpha.IsXboxAdditive(context.MeshFlags);
            details["xboxDiscarded"] = alpha.XboxDiscarded;
        }

        return details.ToJsonString();
    }

    /// <summary>How an Xbox object image's PLTE is made (the derivation reason's first clause).</summary>
    /// <param name="boosted">True when the header leaves bit 0x08 clear and the loader boosts the palette.</param>
    /// <returns>The clause.</returns>
    private static string XboxLowering(bool boosted)
    {
        return boosted
            ? "the palette's RGB through the Xbox loader's saturation boost first, alpha unchanged (" +
              BosLevelSceneFormat.XboxSaturationRuleId + ")"
            : "the palette's RGB as stored: the header's bit 0x08 suppresses the Xbox loader's saturation boost (" +
              BosLevelSceneFormat.XboxSaturationRuleId + ")";
    }

    /// <summary>How an Xbox texture's stored alpha was read back, or null on the PS2.</summary>
    private string? XboxAlphaNote(BosLevelSceneObjectAlpha alpha)
    {
        if (_platform != BosPlatform.Xbox)
        {
            return null;
        }

        return (alpha.AdditiveTexture ? "a = a' / 2 (additive-only texture)" : "a = (256 - a') / 2") +
               " for the PS2 bands; the mode from the stored a' by the Xbox's own draw";
    }

    /// <summary>A PS2 <c>.tex</c>: its indices, its CLUT in logical order and its palette row, or the problem.</summary>
    private Decoded DecodePs2(byte[] bytes, string name, BosLevelSceneObjectSource source)
    {
        if (!_codec.TryDecodeTexture(bytes, name, out var texture, out var error))
        {
            return Decoded.Refused("the .tex does not decode: " + error);
        }

        if (texture.Clut is not { } clut || texture.Indices is not { } indices || texture.Uploads.Count == 0)
        {
            return Decoded.Refused("the .tex is true color (flag 0x20), which an indexed image cannot hold");
        }

        var upload = texture.Uploads[0];
        var palette = new ScenePalette(name, ScenePaletteEncoding.Rgba8, BosLevelSceneTextures.WaterContainer,
            (ReadOnlyMemory<byte>)bytes.AsMemory(upload.DataOffset, upload.Length), Entries(clut),
            new ScenePaletteRule(BosLevelSceneTextures.WaterPaletteRuleId, SceneValueProvenance.ReverseEngineered,
                BosLevelSceneTextures.WaterPaletteEvidence),
            source.Location(upload.Length, "/clut", upload.DataOffset));
        return new Decoded(indices, clut, clut, false, palette, null);
    }

    /// <summary>
    ///     An Xbox P8 texture: its indices, its stored palette, the palette the console draws (through the clump upload's
    ///     saturation boost unless the header sets bit 0x08) and its palette row, or the problem.
    /// </summary>
    private Decoded DecodeXbox(byte[] bytes, string name, BosLevelSceneObjectSource source)
    {
        if (!_codec.TryDecodeXboxTexture(bytes, name, out var texture, out var error))
        {
            return Decoded.Refused("the P8 texture does not decode: " + error);
        }

        var palette = new ScenePalette(name, ScenePaletteEncoding.Rgba8, BosLevelSceneTextures.XboxWaterContainer,
            (ReadOnlyMemory<byte>)bytes.AsMemory(texture.DataOffset, BosXboxTexture.PaletteLength),
            Entries(texture.Palette),
            new ScenePaletteRule(BosLevelSceneTextures.XboxWaterPaletteRuleId, SceneValueProvenance.ReverseEngineered,
                BosLevelSceneTextures.XboxWaterPaletteEvidence),
            source.Location(BosXboxTexture.PaletteLength, "/palette", texture.DataOffset));
        var boosted = texture.IsSaturationBoosted;
        var drawn = boosted ? BosXboxTexture.BoostPalette(texture.Palette) : texture.Palette;
        return new Decoded(texture.Indices, texture.Palette, drawn, boosted, palette, null);
    }

    /// <summary>The source descriptor of an object texture: indexed, declaring the surface its mode draws.</summary>
    private static SceneTextureDescriptor Descriptor(int width, int height, bool ps2, SceneAlphaMeaning meaning)
    {
        return new SceneTextureDescriptor(width, height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height)],
            pixelFormatNamespace: BosLevelSceneTextures.PixelFormatNamespace,
            pixelFormatCode: ps2 ? "tex/psmt8" : "xbox-tex/p8", bitsPerPixel: 8, channels: SceneTextureChannels.Indexed,
            colorSpace: SceneColorSpace.Srgb, colorSpaceProvenance: SceneValueProvenance.Assumed,
            colorSpaceEvidence: BosLevelSceneTextures.ColorSpaceEvidence, alphaMeaning: meaning,
            layout: ps2 ? "gs-block" : "row-major");
    }

    /// <summary>The descriptor of an indexed PNG payload (with a tRNS unless Opaque).</summary>
    private static SceneTextureDescriptor PngDescriptor(int width, int height, SceneAlphaMeaning meaning)
    {
        return new SceneTextureDescriptor(width, height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height)], bitsPerPixel: 8,
            channels: SceneTextureChannels.Indexed, colorSpace: SceneColorSpace.Srgb,
            colorSpaceProvenance: SceneValueProvenance.Assumed,
            colorSpaceEvidence: BosLevelSceneTextures.ColorSpaceEvidence, alphaMeaning: meaning,
            layout: "row-major");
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

    private static string Hex(uint value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{value:X8}");
    }

    private static string Hex(ulong value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{value:X16}");
    }

    /// <summary>
    ///     A decoded texture's indices, its stored packed colors (what the alpha rule reads), the packed colors the console
    ///     draws (the PLTE; the Xbox's through the loader's boost), whether the Xbox boost applies, and its palette row; or
    ///     why it does not decode.
    /// </summary>
    private sealed record Decoded(
        byte[]? Indices,
        uint[]? Colors,
        uint[]? Drawn,
        bool Boosted,
        ScenePalette? Palette,
        string? Problem)
    {
        /// <summary>A texture that does not decode, with the reason.</summary>
        public static Decoded Refused(string problem)
        {
            return new Decoded(null, null, null, false, null, problem);
        }
    }
}
