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

    /// <summary>True when the document binds an image.</summary>
    public bool IsBound => Image is not null;
}

/// <summary>
///     The images of the placed objects' textures (BoS level plan, slice S9: "texture = the first type-2 slot after the
///     mesh slot (PS2 BosTexture, Xbox BosXboxTexture)"), one per object document, built as the level's slot-7 water image
///     is (<see cref="BosLevelSceneTextures" />) but with the world textures' alpha policy.
/// </summary>
/// <remarks>
///     <para>
///         PS2: the section is a <c>.tex</c> (<see cref="BosTexture" />, shape checked from its header on every read); the
///         image keeps the section as its original and, on a conversion read, adds an indexed PNG of the decoded PSMT8
///         indices with the CLUT's RGB in logical (CSM1-undone) order. Xbox: a P8 texture (<see cref="BosXboxTexture" />),
///         the indices and the stored palette's RGB as stored, the loader's saturation boost not applied
///         (<see cref="BosLevelSceneFormat.XboxSaturationRule" />).
///     </para>
///     <para>
///         Alpha: kept raw in the palette (PS2 0..0x80, Xbox 0..254) and not in the PNG, the image's alpha meaning Unknown
///         and the material opaque, as the world textures (spec 17.2: the object TEST state 0x507F5 enables an alpha test
///         whose polarity is not established; V-ALPHA). An inspection read decodes no pixel: the image carries its original
///         section only, and its width and height come from the header, so both purposes bind the same images.
///     </para>
///     <para>
///         Budget: each bound texture's width x height is charged to the level's texel budget
///         (<see cref="BosLevelSceneFormat.MaximumTexels" />), after the world's; a texture past it leaves its document
///         untextured with the reason. ⚑ Measured: object textures add at most 1,646,136 texels to a level (both discs).
///     </para>
/// </remarks>
internal sealed class BosLevelSceneObjectTextures
{
    /// <summary>The recipe of a PS2 object texture's PNG.</summary>
    public const string Ps2Recipe = "bmt.bos.object-texture.tex/1";

    /// <summary>The recipe of an Xbox object texture's PNG.</summary>
    public const string XboxRecipe = "bmt.bos.object-texture.xbox-tex/1";

    /// <summary>The derivation reason of an object texture's PNG.</summary>
    public const string DerivationReason =
        "indices as decoded; PLTE the palette's RGB in logical order; no tRNS: the alpha stays raw in the palette, its " +
        "meaning not established (spec 17.2)";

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
    /// <returns>The image and palette, or why the document is untextured.</returns>
    public BosLevelSceneObjectTexture Bind(uint tag, byte[] bytes, BosLevelSceneObjectSource source)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(source);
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

        var name = Name(tag);
        var descriptor = Descriptor(width, height, ps2);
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
                Height = height
            };
        }

        var decoded = ps2 ? DecodePs2(bytes, name, source) : DecodeXbox(bytes, name, source);
        if (decoded.Problem is { } problem)
        {
            return Untextured(width, height, problem);
        }

        var png = _codec.EncodeIndexedPng(width, height, decoded.Indices!, Rgb(decoded.Colors!), []);
        var details = new JsonObject
        {
            ["tag"] = Hex(tag),
            ["width"] = width,
            ["height"] = height,
            ["platform"] = _platform.ToString()
        }.ToJsonString();
        var derivation = new SceneImageDerivation(ps2 ? Ps2Recipe : XboxRecipe, [], details, DerivationReason,
            new SceneImagePayload(BosLevelSceneTextures.PngContainer, png), PngDescriptor(width, height));
        Texels += texels;
        DecodedCount++;
        return new BosLevelSceneObjectTexture
        {
            Image = new SceneImage(name, new SceneImageSource(container, descriptor, original, location,
                derivation: derivation, origin: SceneImageOrigin.SourceReference, paletteIndex: 0)),
            Palette = decoded.Palette,
            Width = width,
            Height = height
        };
    }

    /// <summary>The image name of a texture tag.</summary>
    /// <param name="tag">The tag.</param>
    /// <returns><c>#XXXXXXXX</c>.</returns>
    public static string Name(uint tag)
    {
        return string.Create(CultureInfo.InvariantCulture, $"#{tag:X8}");
    }

    private static BosLevelSceneObjectTexture Untextured(int width, int height, string reason)
    {
        return new BosLevelSceneObjectTexture { Width = width, Height = height, UntexturedReason = reason };
    }

    /// <summary>A PS2 <c>.tex</c>: its indices, its CLUT in logical order and its palette row, or the problem.</summary>
    private Decoded DecodePs2(byte[] bytes, string name, BosLevelSceneObjectSource source)
    {
        if (!_codec.TryDecodeTexture(bytes, name, out var texture, out var error))
        {
            return new Decoded(null, null, null, "the .tex does not decode: " + error);
        }

        if (texture.Clut is not { } clut || texture.Indices is not { } indices || texture.Uploads.Count == 0)
        {
            return new Decoded(null, null, null, "the .tex is true color (flag 0x20), which an indexed image cannot hold");
        }

        var upload = texture.Uploads[0];
        var palette = new ScenePalette(name, ScenePaletteEncoding.Rgba8, BosLevelSceneTextures.WaterContainer,
            (ReadOnlyMemory<byte>)bytes.AsMemory(upload.DataOffset, upload.Length), Entries(clut),
            new ScenePaletteRule(BosLevelSceneTextures.WaterPaletteRuleId, SceneValueProvenance.ReverseEngineered,
                BosLevelSceneTextures.WaterPaletteEvidence),
            source.Location(upload.Length, "/clut", upload.DataOffset));
        return new Decoded(indices, clut, palette, null);
    }

    /// <summary>An Xbox P8 texture: its indices, its stored palette and its palette row, or the problem.</summary>
    private Decoded DecodeXbox(byte[] bytes, string name, BosLevelSceneObjectSource source)
    {
        if (!_codec.TryDecodeXboxTexture(bytes, name, out var texture, out var error))
        {
            return new Decoded(null, null, null, "the P8 texture does not decode: " + error);
        }

        var palette = new ScenePalette(name, ScenePaletteEncoding.Rgba8, BosLevelSceneTextures.XboxWaterContainer,
            (ReadOnlyMemory<byte>)bytes.AsMemory(texture.DataOffset, BosXboxTexture.PaletteLength),
            Entries(texture.Palette),
            new ScenePaletteRule(BosLevelSceneTextures.XboxWaterPaletteRuleId, SceneValueProvenance.ReverseEngineered,
                BosLevelSceneTextures.XboxWaterPaletteEvidence),
            source.Location(BosXboxTexture.PaletteLength, "/palette", texture.DataOffset));
        return new Decoded(texture.Indices, texture.Palette, palette, null);
    }

    /// <summary>The source descriptor of an object texture: indexed, alpha meaning unknown.</summary>
    private static SceneTextureDescriptor Descriptor(int width, int height, bool ps2)
    {
        return new SceneTextureDescriptor(width, height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height)],
            pixelFormatNamespace: BosLevelSceneTextures.PixelFormatNamespace,
            pixelFormatCode: ps2 ? "tex/psmt8" : "xbox-tex/p8", bitsPerPixel: 8, channels: SceneTextureChannels.Indexed,
            colorSpace: SceneColorSpace.Srgb, colorSpaceProvenance: SceneValueProvenance.Assumed,
            colorSpaceEvidence: BosLevelSceneTextures.ColorSpaceEvidence, alphaMeaning: SceneAlphaMeaning.Unknown,
            layout: ps2 ? "gs-block" : "row-major");
    }

    /// <summary>The descriptor of an indexed PNG payload without tRNS.</summary>
    private static SceneTextureDescriptor PngDescriptor(int width, int height)
    {
        return new SceneTextureDescriptor(width, height,
            mipLevels: [new SceneTextureMip(0, SceneTextureMipPresence.Authored, width, height)], bitsPerPixel: 8,
            channels: SceneTextureChannels.Indexed, colorSpace: SceneColorSpace.Srgb,
            colorSpaceProvenance: SceneValueProvenance.Assumed,
            colorSpaceEvidence: BosLevelSceneTextures.ColorSpaceEvidence, alphaMeaning: SceneAlphaMeaning.Unknown,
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

    /// <summary>A decoded texture's indices, packed colors and palette row, or why it does not decode.</summary>
    private sealed record Decoded(byte[]? Indices, uint[]? Colors, ScenePalette? Palette, string? Problem);
}
