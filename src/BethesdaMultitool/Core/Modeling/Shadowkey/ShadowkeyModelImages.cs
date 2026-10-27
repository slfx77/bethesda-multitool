using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Imaging;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Shadowkey;

/// <summary>
///     The images and the palette of the Shadowkey documents (cut-2 plan decisions D3 and D10, sections 3.3 and 4.3):
///     mesh and sky skins as their exact 0x0RGB texel blocks with a lossless indexed PNG, zone <c>.ztx</c> textures as
///     their exact stored index bytes with an indexed PNG through the zone palette, and the zone palette itself as a
///     typed <see cref="ScenePalette" /> with the <c>.zlu</c> light table as its auxiliary table.
/// </summary>
/// <remarks>
///     <para>
///         Skins (D3): Original is the u16 little-endian 0x0RGB block the image's texels are read from (top row first);
///         the standard payload is an 8-bit indexed PNG whose PLTE lists the skin's distinct texels in first-appearance
///         order with each 4-bit channel times 17, which inverts exactly (the top nibble is clear on all 1,302,848 retail
///         texels, at most 233 distinct per skin). A skin with more than 256 colors (none on retail) gets a truecolor PNG.
///         No palette object is declared for a skin: a direct-color source has none, and a fabricated one would claim a
///         source object.
///     </para>
///     <para>
///         ⚑ A pack record's skin is drawn as the game draws it (reverse-engineered from <c>6R51.APP</c> 2026-10-12): its
///         texels are the DISPLAYED ones, the stored block one word later (<see cref="ShadowkeyMesh.DisplayedSkinTexels" />,
///         so Original is the record slice <see cref="ShadowkeyMesh.DisplayedSkinTexelBlock" />), and a texel equal to
///         0x0F0F on all 16 bits is KEYED: its PLTE entry gets tRNS alpha 0 (alpha 0 in the RGBA truecolor form), the
///         descriptor states Coverage alpha and the material is MASK. A sky's one image is the fixed 256 x 256 window its
///         own drawer shows (<see cref="ShadowkeyMesh.SkyTexels" />; Original the record slice
///         <see cref="ShadowkeyMesh.SkyTexelBlock" />), unkeyed: the sky span loop stores every texel with no compare.
///     </para>
///     <para>
///         Zone textures (D10): Original is the 16,384 stored index bytes, bottom row first as the file stores them; the
///         standard payload is an indexed PNG, top row first, with the zone palette in PLTE and NO tRNS: the game draws
///         the palette's magenta entry as a color (the <c>.ztx</c> rasterizers do not compare;
///         <see cref="ShadowkeyZonePalette" />); the image binds the palette through
///         <see cref="SceneImageSource.PaletteIndex" />.
///     </para>
///     <para>
///         Light-row variants (2026-10-26; <c>docs/formats/shadowkey-6r51-zone-textures-20261026.md</c>): the game draws a
///         zone texel as the 0x0RGB entry of its index in a <c>.zlu</c> row, never through the <c>.pal</c>, so the terrain
///         binds, per (texture, row) a triangle uses, a DERIVED image: the base image's indexed PNG with its PLTE replaced
///         by that row (each 4-bit channel times 17) and every other byte kept (<see cref="IndexedPngPalette.Replace" />,
///         the Battlespire light-ramp precedent), so the indices stay byte for byte the stored ones and the magenta entry
///         stays an opaque color. No typed palette is declared per variant.
///     </para>
/// </remarks>
internal static class ShadowkeyModelImages
{
    /// <summary>The container label of a skin's original texel block.</summary>
    public const string SkinContainer = "shadowkey-skin-rgb444";

    /// <summary>The container label of a <c>.ztx</c> texture's original index bytes.</summary>
    public const string TextureContainer = "shadowkey-ztx-indices";

    /// <summary>The container label of a <c>.ztx</c> texture drawn through a <c>.zlu</c> row (a derived image, no original).</summary>
    public const string LightRowContainer = "shadowkey-ztx-light-row";

    /// <summary>The derivation recipe of a light-row variant.</summary>
    public const string LightRowRecipe = "bmt.shadowkey.zone.light-row/1";

    /// <summary>The bytes of one <c>.zlu</c> row: 256 u16 entries.</summary>
    public const int LightRowBytes = ShadowkeyLightTable.PaletteEntries * 2;

    /// <summary>The standard payload's container.</summary>
    public const string PngContainer = "png";

    /// <summary>The pixel-format namespace of the original descriptors.</summary>
    public const string PixelFormatNamespace = "bmt.shadowkey";

    /// <summary>The pixel-format code of a skin's texels.</summary>
    public const string SkinPixelFormat = "rgb444-le";

    /// <summary>The pixel-format code of a <c>.ztx</c> texture's indices.</summary>
    public const string TexturePixelFormat = "index8";

    /// <summary>The note of a skin's indexed PNG.</summary>
    public const string SkinNote = "0x0RGB 4:4:4 texels, nibble x17, indexed by first appearance";

    /// <summary>The note of a keyed skin's indexed PNG (a displayed texel is 0x0F0F).</summary>
    public const string SkinKeyedNote =
        "0x0RGB 4:4:4 texels, nibble x17, indexed by first appearance; the 0x0F0F entry has tRNS alpha 0 (the engine's " +
        "color key)";

    /// <summary>The note of a skin's truecolor PNG (more than 256 colors; none on retail).</summary>
    public const string SkinTruecolorNote = "0x0RGB 4:4:4 texels, nibble x17, RGB truecolor";

    /// <summary>The note of a keyed skin's truecolor PNG (more than 256 colors and a 0x0F0F texel; none on retail).</summary>
    public const string SkinKeyedTruecolorNote =
        "0x0RGB 4:4:4 texels, nibble x17, RGBA truecolor; 0x0F0F texels have alpha 0 (the engine's color key)";

    /// <summary>The layout a pack record's skin descriptor states: which texels the image holds and why.</summary>
    public const string DisplayedTexelsLayout =
        "row-major, top row first, u16 little-endian 0x0RGB; the DISPLAYED texels: the stored block one word later " +
        "(record word T + 4 + skin x w x h + v x w + u; 6R51.APP 0x10056F88/0x10056F8C, passed at 0x100577E4; " +
        "reverse-engineered 2026-10-12), so a row's last texel shows the next row's first and the final skin's last the " +
        "sequence-count word; 0x0F0F is keyed (the 10 mesh span rasterizers compare it and skip the pixel)";

    /// <summary>The layout a counted sky's descriptor states (<see cref="SkyWindowLayout" />).</summary>
    public const string SkyCountedLayout =
        "row-major, top row first, u16 little-endian 0x0RGB; the sky drawer's fixed 256 x 256 window, texel (u, v) at " +
        "record word T + 4 + 256 v + u whatever the texture header declares (6R51.APP 0x10057938, 0x10058170, " +
        "0x10056EA0, span loop 0x10056288..0x100562B0; reverse-engineered and verified 2026-10-12): on this counted " +
        "header shown texel n is stored texel n + 1 and the last one the sequence-count word; unkeyed (no compare), so " +
        "0x0F0F is drawn as a color";

    /// <summary>The layout an uncounted sky's descriptor states (<see cref="SkyWindowLayout" />).</summary>
    public const string SkyUncountedLayout =
        "row-major, top row first, u16 little-endian 0x0RGB; the sky drawer's fixed 256 x 256 window, texel (u, v) at " +
        "record word T + 4 + 256 v + u whatever the texture header declares (6R51.APP 0x10057938, 0x10058170, " +
        "0x10056EA0, span loop 0x10056288..0x100562B0; reverse-engineered and verified 2026-10-12): on this uncounted " +
        "header shown texel n is stored texel n + 2 up to n = 65,533, texel 65,534 the sequence-count word and texel " +
        "65,535 the first sequence's start word; unkeyed (no compare), so 0x0F0F is drawn as a color";

    /// <summary>The evidence of a skin's standard payload.</summary>
    public const string SkinEvidence =
        "top nibble clear on every texel of this skin; at most 256 distinct colors; x17 is invertible, so the PNG " +
        "reproduces every texel exactly";

    /// <summary>The note of a <c>.ztx</c> texture's indexed PNG.</summary>
    public const string TextureNote = "rows reversed: stored bottom row first; zone palette in PLTE";

    /// <summary>The evidence of a <c>.ztx</c> texture's standard payload.</summary>
    public const string TextureEvidence =
        "the 16,384 index bytes are the stored indices with the 128 rows in reverse order (ShadowkeyTextureBank, " +
        "settled by the orientable textures); PLTE is the zone .pal, 8-bit components";

    /// <summary>The color-space evidence of every Shadowkey image.</summary>
    public const string ColorSpaceEvidence =
        "N-Gage display colors; the engine applies no transfer function the files state (Assumed)";

    /// <summary>The expansion rule id of a zone palette.</summary>
    public const string PaletteExpansionRule = "shadowkey.pal.rgb8";

    /// <summary>The interpretation rule id of the <c>.zlu</c> auxiliary table.</summary>
    public const string LightTableRule = "shadowkey.zlu.light-ramp";

    /// <summary>The auxiliary table's name and storage encoding.</summary>
    public const string LightTableName = "zlu";

    /// <summary>The auxiliary table's storage encoding.</summary>
    public const string LightTableEncoding = "u16le[4][64][256] 0x0RGB";

    /// <summary>
    ///     A skin's image: the original texel block and the lossless PNG (see the type remarks).
    /// </summary>
    /// <param name="name">The image name.</param>
    /// <param name="texels">
    ///     The skin's texels as drawn, top row first: a pack record's displayed texels
    ///     (<see cref="ShadowkeyMesh.DisplayedSkinTexels" />), a sky's window (<see cref="ShadowkeyMesh.SkyTexels" />).
    /// </param>
    /// <param name="block">
    ///     The record bytes those texels are read from, exactly <c>2 x width x height</c>: a pack record's displayed block
    ///     (<see cref="ShadowkeyMesh.DisplayedSkinTexelBlock" />), a sky's window
    ///     (<see cref="ShadowkeyMesh.SkyTexelBlock" />).
    /// </param>
    /// <param name="width">The texture width (256 for a sky, whatever its header says).</param>
    /// <param name="height">The texture height (256 for a sky, whatever its header says).</param>
    /// <param name="location">The block's source location, or null.</param>
    /// <param name="keyed">
    ///     True for a pack record's skin, which the game draws through its color key (a 0x0F0F texel is a cutout); false
    ///     for a sky, whose rasterizer does not compare.
    /// </param>
    /// <param name="layout">
    ///     The layout the original descriptor states: <see cref="DisplayedTexelsLayout" /> for a pack record's skin,
    ///     <see cref="SkyWindowLayout" /> of its texture header for a sky.
    /// </param>
    public static SceneImage Skin(string name, IReadOnlyList<ushort> texels, ReadOnlySpan<byte> block, int width,
        int height, SceneSourceLocation? location, bool keyed, string layout)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(texels);
        ArgumentNullException.ThrowIfNull(layout);
        if (texels.Count != width * height || block.Length != 2 * texels.Count)
        {
            throw new ArgumentException("A skin's texels and its block must both cover width x height texels.",
                nameof(texels));
        }

        var cutout = keyed && KeyedTexelCount(texels) > 0;
        var descriptor = new SceneTextureDescriptor(width, height, pixelFormatNamespace: PixelFormatNamespace,
            pixelFormatCode: SkinPixelFormat, bitsPerPixel: 16, channels: SceneTextureChannels.Rgb,
            colorSpace: SceneColorSpace.Srgb, colorSpaceProvenance: SceneValueProvenance.Assumed,
            colorSpaceEvidence: ColorSpaceEvidence,
            alphaMeaning: cutout ? SceneAlphaMeaning.Coverage : SceneAlphaMeaning.Opaque,
            layout: layout);
        SceneStandardImagePayload standard;
        if (TryFirstAppearancePalette(texels, out var palette, out var indices))
        {
            byte[] alpha = [];
            if (cutout)
            {
                var key = KeyPaletteIndex(texels, indices);
                alpha = new byte[key + 1];
                Array.Fill(alpha, (byte)255);
                alpha[key] = 0;
            }

            var png = ShadowkeyIndexedPng.EncodeIndexed(width, height, indices, palette, alpha);
            standard = new SceneStandardImagePayload(new SceneImagePayload(PngContainer, png),
                StandardDescriptor(width, height, 8, SceneTextureChannels.Indexed), cutout ? SkinKeyedNote : SkinNote,
                SkinEvidence);
        }
        else if (cutout)
        {
            var rgba = new byte[texels.Count * 4];
            for (var i = 0; i < texels.Count; i++)
            {
                rgba[i * 4] = Expand((texels[i] >> 8) & 0xF);
                rgba[i * 4 + 1] = Expand((texels[i] >> 4) & 0xF);
                rgba[i * 4 + 2] = Expand(texels[i] & 0xF);
                rgba[i * 4 + 3] = texels[i] == ShadowkeyMesh.MagentaColourKey ? (byte)0 : (byte)255;
            }

            var png = ShadowkeyIndexedPng.EncodeRgba(width, height, rgba);
            standard = new SceneStandardImagePayload(new SceneImagePayload(PngContainer, png),
                StandardDescriptor(width, height, 32, SceneTextureChannels.Rgba), SkinKeyedTruecolorNote, SkinEvidence);
        }
        else
        {
            var rgb = new byte[texels.Count * 3];
            for (var i = 0; i < texels.Count; i++)
            {
                rgb[i * 3] = Expand((texels[i] >> 8) & 0xF);
                rgb[i * 3 + 1] = Expand((texels[i] >> 4) & 0xF);
                rgb[i * 3 + 2] = Expand(texels[i] & 0xF);
            }

            var png = ShadowkeyIndexedPng.EncodeRgb(width, height, rgb);
            standard = new SceneStandardImagePayload(new SceneImagePayload(PngContainer, png),
                StandardDescriptor(width, height, 24, SceneTextureChannels.Rgb), SkinTruecolorNote, SkinEvidence);
        }

        var source = new SceneImageSource(SkinContainer, descriptor, new SceneImagePayload(SkinContainer, block),
            location, standard, origin: SceneImageOrigin.SourceReference);
        return new SceneImage(name, source);
    }

    /// <summary>
    ///     The layout a sky's descriptor states: <see cref="SkyCountedLayout" /> or <see cref="SkyUncountedLayout" />, which
    ///     name the window's shift from the stored texels on that header.
    /// </summary>
    public static string SkyWindowLayout(ShadowkeyTextureHeader header)
    {
        return header == ShadowkeyTextureHeader.Counted ? SkyCountedLayout : SkyUncountedLayout;
    }

    /// <summary>The first-appearance palette index of the key texel (the caller has checked that one exists).</summary>
    private static int KeyPaletteIndex(IReadOnlyList<ushort> texels, byte[] indices)
    {
        for (var i = 0; i < texels.Count; i++)
        {
            if (texels[i] == ShadowkeyMesh.MagentaColourKey)
            {
                return indices[i];
            }
        }

        throw new InvalidOperationException("The skin holds no 0x0F0F texel.");
    }

    /// <summary>
    ///     The skin's first-appearance palette (RGB, each channel times 17) and index image, or false when the skin holds
    ///     more than 256 distinct texels.
    /// </summary>
    public static bool TryFirstAppearancePalette(IReadOnlyList<ushort> texels, out byte[] palette, out byte[] indices)
    {
        ArgumentNullException.ThrowIfNull(texels);
        var lookup = new Dictionary<ushort, byte>(256);
        var colors = new List<ushort>(256);
        indices = new byte[texels.Count];
        for (var i = 0; i < texels.Count; i++)
        {
            if (!lookup.TryGetValue(texels[i], out var index))
            {
                if (colors.Count == 256)
                {
                    palette = [];
                    indices = [];
                    return false;
                }

                index = (byte)colors.Count;
                lookup.Add(texels[i], index);
                colors.Add(texels[i]);
            }

            indices[i] = index;
        }

        palette = new byte[colors.Count * 3];
        for (var i = 0; i < colors.Count; i++)
        {
            palette[i * 3] = Expand((colors[i] >> 8) & 0xF);
            palette[i * 3 + 1] = Expand((colors[i] >> 4) & 0xF);
            palette[i * 3 + 2] = Expand(colors[i] & 0xF);
        }

        return true;
    }

    /// <summary>The number of texels equal to the color key 0x0F0F on all 16 bits.</summary>
    public static int KeyedTexelCount(IReadOnlyList<ushort> texels)
    {
        ArgumentNullException.ThrowIfNull(texels);
        var count = 0;
        foreach (var texel in texels)
        {
            if (texel == ShadowkeyMesh.MagentaColourKey)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    ///     One <c>.ztx</c> texture's image: the stored 16,384 index bytes (bottom row first) and the indexed PNG (top row
    ///     first) through the zone palette, bound to palette <paramref name="paletteIndex" />. Opaque: the game keys no
    ///     zone texel (see the type remarks), so the palette's magenta entry is drawn as a color.
    /// </summary>
    /// <param name="name">The image name.</param>
    /// <param name="stored">The stored index bytes, bottom row first.</param>
    /// <param name="paletteRgb">The zone palette's 768 bytes.</param>
    /// <param name="paletteIndex">The zone palette's document index.</param>
    /// <param name="location">The stored bytes' location in the inflated <c>.ztx</c>, or null.</param>
    public static SceneImage Texture(string name, ReadOnlySpan<byte> stored, ReadOnlySpan<byte> paletteRgb,
        int paletteIndex, SceneSourceLocation? location)
    {
        ArgumentNullException.ThrowIfNull(name);
        const int side = ShadowkeyTextureBank.TextureWidth;
        if (stored.Length != ShadowkeyTextureBank.TextureLength || paletteRgb.Length != ShadowkeyZonePalette.FileLength)
        {
            throw new ArgumentException("A .ztx texture is 128 x 128 indices through a 768-byte palette.", nameof(stored));
        }

        var topDown = TopDown(stored);
        var png = ShadowkeyIndexedPng.EncodeIndexed(side, side, topDown, paletteRgb);
        var descriptor = new SceneTextureDescriptor(side, side, pixelFormatNamespace: PixelFormatNamespace,
            pixelFormatCode: TexturePixelFormat, bitsPerPixel: 8, channels: SceneTextureChannels.Indexed,
            colorSpace: SceneColorSpace.Srgb, colorSpaceProvenance: SceneValueProvenance.Assumed,
            colorSpaceEvidence: ColorSpaceEvidence, alphaMeaning: SceneAlphaMeaning.Opaque,
            layout: "row-major, bottom row first, one palette index per texel");
        var standard = new SceneStandardImagePayload(new SceneImagePayload(PngContainer, png),
            StandardDescriptor(side, side, 8, SceneTextureChannels.Indexed), TextureNote, TextureEvidence);
        var source = new SceneImageSource(TextureContainer, descriptor, new SceneImagePayload(TextureContainer, stored),
            location, standard, origin: SceneImageOrigin.SourceReference, paletteIndex: paletteIndex);
        return new SceneImage(name, source);
    }

    /// <summary>
    ///     A <c>.ztx</c> texture drawn through <c>.zlu</c> row <paramref name="row" /> (see the type remarks): a derived
    ///     image whose payload is the base image's indexed PNG with the row as its PLTE, input the base image.
    /// </summary>
    /// <param name="name">The image name.</param>
    /// <param name="texture">The base image (<see cref="Texture" />).</param>
    /// <param name="textureImageIndex">The base image's document index.</param>
    /// <param name="textureIndex">The <c>.ztx</c> texture the base image holds.</param>
    /// <param name="lightTable">The zone's <c>.zlu</c>.</param>
    /// <param name="row">The row, 0..255.</param>
    /// <param name="rowBytes">The row's 512 stored bytes (for the derivation's digest).</param>
    /// <exception cref="InvalidDataException">The row is outside 0..255.</exception>
    public static SceneImage LightRowVariant(string name, SceneImage texture, int textureImageIndex, int textureIndex,
        ShadowkeyLightTable lightTable, int row, ReadOnlySpan<byte> rowBytes)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(texture);
        ArgumentNullException.ThrowIfNull(lightTable);
        if (row is < 0 or >= ShadowkeyLightTable.RowCount)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{lightTable.Name}': a face draws through row {row}, outside the {ShadowkeyLightTable.RowCount} rows of the light table."));
        }

        var standard = texture.Source?.StandardPayload ??
                       throw new InvalidOperationException("A .ztx base image carries its indexed PNG.");
        var png = IndexedPngPalette.Replace(standard.Payload.Content, lightTable.RowPaletteRgb(row));
        var culture = CultureInfo.InvariantCulture;
        var details = new JsonObject
        {
            ["texture"] = textureIndex,
            ["row"] = row,
            ["faceRule"] = ShadowkeyZoneShading.FaceRuleId,
            ["lightRule"] = ShadowkeyZoneShading.LightRuleId,
            ["zluRowSha256"] = Convert.ToHexStringLower(SHA256.HashData(rowBytes)),
            ["expansion"] = "each 4-bit channel of the row's 0x0RGB entry times 17 (Assumed)"
        };
        var reason = string.Create(culture,
            $"6r51.app draws texture {textureIndex:00} through .zlu row {row} (the texel's entry in that row; 0x1005DF84..0x1005DF94)");
        var derivation = new SceneImageDerivation(LightRowRecipe, [textureImageIndex], details.ToJsonString(), reason,
            new SceneImagePayload(PngContainer, png), standard.Descriptor);
        var source = new SceneImageSource(LightRowContainer, standard.Descriptor, null, derivation: derivation,
            origin: SceneImageOrigin.Derived);
        return new SceneImage(name, source);
    }

    /// <summary>The 128 stored rows reversed (the file stores the bottom row first).</summary>
    public static byte[] TopDown(ReadOnlySpan<byte> stored)
    {
        const int side = ShadowkeyTextureBank.TextureWidth;
        var topDown = new byte[stored.Length];
        for (var row = 0; row < ShadowkeyTextureBank.TextureHeight; row++)
        {
            stored.Slice(row * side, side).CopyTo(topDown.AsSpan((ShadowkeyTextureBank.TextureHeight - 1 - row) * side));
        }

        return topDown;
    }

    /// <summary>
    ///     The zone palette (D10): Rgb8 entries with alpha 255 and the <c>.zlu</c> as its auxiliary table. No transparent
    ///     index: the game draws the magenta entry (6 in 13 retail zones), whose <c>.zlu</c> value is 0x0F0F at every bank
    ///     and level, as a color, because the <c>.ztx</c> rasterizers store that value with no compare (reverse-engineered
    ///     from <c>6R51.APP</c> 2026-10-12; <see cref="ShadowkeyZonePalette" />).
    /// </summary>
    /// <param name="stem">The zone stem (the palette's name and container are <c>&lt;stem&gt;.pal</c>).</param>
    /// <param name="paletteRgb">The 768 bytes of the <c>.pal</c>.</param>
    /// <param name="lightTable">The inflated <c>.zlu</c> (131,072 bytes).</param>
    /// <param name="paletteLocation">The <c>.pal</c> location, or null.</param>
    /// <param name="lightTableLocation">The inflated <c>.zlu</c> location, or null.</param>
    public static ScenePalette ZonePalette(string stem, ReadOnlySpan<byte> paletteRgb, ReadOnlySpan<byte> lightTable,
        SceneSourceLocation? paletteLocation, SceneSourceLocation? lightTableLocation)
    {
        ArgumentNullException.ThrowIfNull(stem);
        if (paletteRgb.Length != ShadowkeyZonePalette.FileLength)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{stem}.pal': a Shadowkey palette is {ShadowkeyZonePalette.FileLength} bytes, got {paletteRgb.Length}."));
        }

        var entries = new ScenePaletteEntry[paletteRgb.Length / 3];
        for (var i = 0; i < entries.Length; i++)
        {
            entries[i] = new ScenePaletteEntry(paletteRgb[i * 3], paletteRgb[i * 3 + 1], paletteRgb[i * 3 + 2], 255);
        }

        var table = new ScenePaletteTable(LightTableName, LightTableEncoding, stem + ".zlu", lightTable,
            lightTableLocation, new ScenePaletteRule(LightTableRule, SceneValueProvenance.ReverseEngineered,
                "256 rows of 256 0x0RGB entries; a pixel shows row (L >> 8) + k (6R51.APP 0x1005DAA8..0x1005DF94); " +
                "ShadowkeyLightTable.Synthesize reproduces it from the .pal on 21 of 21 zones; the game never opens the " +
                ".pal"));
        var container = stem + ".pal";
        return new ScenePalette(container, ScenePaletteEncoding.Rgb8, container, (ReadOnlyMemory<byte>?)paletteRgb.ToArray(), entries,
            new ScenePaletteRule(PaletteExpansionRule, SceneValueProvenance.Authored,
                "8-bit components used as stored; the maximum component is 255 in 21 of 21 retail palettes, so no " +
                "6-bit promotion applies"),
            paletteLocation, auxiliaryTables: new[] { table });
    }

    private static SceneTextureDescriptor StandardDescriptor(int width, int height, int bitsPerPixel,
        SceneTextureChannels channels)
    {
        return new SceneTextureDescriptor(width, height, bitsPerPixel: bitsPerPixel, channels: channels,
            colorSpace: SceneColorSpace.Srgb, colorSpaceProvenance: SceneValueProvenance.Assumed,
            colorSpaceEvidence: ColorSpaceEvidence, layout: "row-major");
    }

    /// <summary>Replicates a 4-bit channel into 8 bits (<c>v x 17</c>).</summary>
    private static byte Expand(int value)
    {
        return (byte)(value * 17);
    }
}
