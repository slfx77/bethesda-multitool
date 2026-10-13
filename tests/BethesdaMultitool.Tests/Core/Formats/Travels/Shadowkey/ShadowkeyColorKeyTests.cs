using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Shadowkey.ShadowkeyModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     The texture rules reverse-engineered from <c>6R51.APP</c> on 2026-10-12 (an investigator and an independent
///     verifier, binding where they differ: <c>TestOutput/shadowkey-colorkey-re-20261012</c> and its <c>-verify-</c>
///     sibling), on synthetic records. A mesh skin is drawn one word later than it is stored (record word
///     <c>T + 4 + s x w x h + n</c> against the stored <c>T + 3 + s x w x h + n</c>), so a row's last texel shows the next
///     row's first, a skin's last the next skin's first and the final skin's last the sequence-count word; a displayed
///     texel equal to 0x0F0F on all 16 bits is a cutout (alpha 0, MASK) and its near misses are drawn. A zone texture is not
///     keyed: the palette's magenta entry 6 is drawn as a color. A sprite keys a palette ENTRY of 0x0F0F, not an index.
///     The mesh and zone tests fail under the old readings (the stored texel; the key drawn opaque; the zone key
///     transparent).
/// </summary>
public sealed class ShadowkeyColorKeyTests
{
    /// <summary>Skin 0 of the two-skin record: 4x2, a distinct red step per texel.</summary>
    private static readonly ushort[] Skin0 = [0x0100, 0x0200, 0x0300, 0x0400, 0x0500, 0x0600, 0x0700, 0x0800];

    /// <summary>Skin 1 of the two-skin record: a distinct green step per texel.</summary>
    private static readonly ushort[] Skin1 = [0x0010, 0x0020, 0x0030, 0x0040, 0x0050, 0x0060, 0x0070, 0x0080];

    /// <summary>A one-frame record with two 4x2 skins and <paramref name="sequences" /> sequences (the stored count word).</summary>
    private static byte[] TwoSkinRecord(ushort[] skin0, ushort[] skin1, int sequences = 3)
    {
        return new ShadowkeyTestBuilder.Record
        {
            Positions = ShadowkeyTestBuilder.GoldenFrame0, Uvs = ShadowkeyTestBuilder.GoldenUvs,
            Faces = ShadowkeyTestBuilder.GoldenFaces, Skins = 2, Width = 4, Height = 2, Texels = [.. skin0, .. skin1],
            Sequences = Enumerable.Repeat((0, 1, 1), sequences).ToArray()
        }.Build();
    }

    /// <summary>The u16 words of a record slice.</summary>
    private static ushort[] Words(byte[] bytes, int offset, int length)
    {
        var words = new ushort[length / 2];
        for (var i = 0; i < words.Length; i++)
        {
            words[i] = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset + 2 * i));
        }

        return words;
    }

    /// <summary>
    ///     The displayed texels are the stored ones one word later, read across the whole texel area: (u 3, v 0), the first
    ///     row's last texel, shows the second row's first; skin 0's last texel shows skin 1's first; skin 1's last texel is
    ///     the sequence-count word 3. The displayed block is the stored block two bytes later with the same length, inside
    ///     the record, and both the viewer decode and the document image draw it. Control: the stored reading differs.
    /// </summary>
    [Fact]
    public void TheDisplayedTexels_AreTheStoredOnesOneWordLater_AcrossRowsSkinsAndTheSequenceCount()
    {
        var bytes = TwoSkinRecord(Skin0, Skin1);
        var mesh = ShadowkeyMesh.Parse(bytes, "two-skins.bin");
        ushort[] shown0 = [0x0200, 0x0300, 0x0400, 0x0500, 0x0600, 0x0700, 0x0800, 0x0010];
        ushort[] shown1 = [0x0020, 0x0030, 0x0040, 0x0050, 0x0060, 0x0070, 0x0080, 0x0003];

        Assert.Equal(shown0, mesh.DisplayedSkinTexels(0));
        Assert.Equal(shown1, mesh.DisplayedSkinTexels(1));
        Assert.Equal(Skin0[4], mesh.DisplayedSkinTexels(0)[3]);
        // The parse and the tiling keep the stored words.
        Assert.Equal(Skin0, mesh.Textures.Skins[0]);
        Assert.Equal(Skin1, mesh.Textures.Skins[1]);
        for (var skin = 0; skin < 2; skin++)
        {
            var (stored, storedLength) = mesh.SkinTexelBlock(skin);
            var (offset, length) = mesh.DisplayedSkinTexelBlock(skin);
            Assert.Equal(stored + ShadowkeyMesh.DisplayedTexelShiftBytes, offset);
            Assert.Equal(storedLength, length);
            Assert.Equal(mesh.DisplayedSkinTexels(skin), Words(bytes, offset, length));
        }

        var (last, lastLength) = mesh.DisplayedSkinTexelBlock(1);
        Assert.Equal(mesh.Section("sequence-count").Offset + 2, last + lastLength);
        Assert.True(last + lastLength <= bytes.Length);

        var viewer = mesh.DecodeSkin(0).ToDecodedTexture().Pixels;
        Assert.Equal(ExpandTexels(shown0), viewer);
        Assert.NotEqual(ExpandTexels(Skin0), viewer);

        var document = ReadMesh(bytes).Document;
        Assert.Equal(ExpandTexels(shown0), StandardPng(document.Images[0]).Rgba());
        Assert.Equal(ExpandTexels(shown1), StandardPng(document.Images[1]).Rgba());
        Assert.Equal(bytes.AsSpan(last, lastLength).ToArray(), document.Images[1].Source!.Original!.CopyContent());
    }

    /// <summary>
    ///     A displayed 0x0F0F is a cutout: alpha 0, its color kept, the skin's material MASK; the near misses 0x0F0E,
    ///     0x1F0F, 0x0E0F, 0x8F0F and 0x0F1F (two of which expand to the same 8-bit magenta) stay opaque, as the emulated
    ///     rasterizers drew them. Control: the old opaque reading keys nothing, and the stored reading would key texel 1,
    ///     which shows the near miss 0x0F0E here.
    /// </summary>
    [Fact]
    public void ADisplayedKeyTexel_IsACutout_AndItsNearMissesStayOpaque()
    {
        ushort[] skin0 = [0x0123, 0x0F0F, 0x0F0E, 0x1F0F, 0x0E0F, 0x8F0F, 0x0F1F, 0x0456];
        ushort[] shown0 = [0x0F0F, 0x0F0E, 0x1F0F, 0x0E0F, 0x8F0F, 0x0F1F, 0x0456, 0x0010];
        var bytes = TwoSkinRecord(skin0, Skin1);
        var mesh = ShadowkeyMesh.Parse(bytes, "keyed.bin");

        var viewer = mesh.DecodeSkin(0).ToDecodedTexture().Pixels;
        Assert.Equal(new byte[] { 0, 255, 255, 255, 255, 255, 255, 255 },
            Enumerable.Range(0, 8).Select(i => viewer[i * 4 + 3]).ToArray());
        Assert.Equal(new byte[] { 255, 0, 255 }, viewer.AsSpan(0, 3).ToArray());
        Assert.Equal(new byte[] { 255, 0, 255, 255 }, viewer.AsSpan(2 * 4, 4).ToArray());
        Assert.Equal(1, mesh.KeyedTexelCount(0));
        Assert.Equal(0, mesh.KeyedTexelCount(1));

        var document = ReadMesh(bytes).Document;
        Assert.Equal(SceneAlphaMode.Mask, document.Materials[0].AlphaMode);
        Assert.Equal(0.5f, document.Materials[0].AlphaCutoff);
        Assert.Equal(SceneAlphaMode.Opaque, document.Materials[1].AlphaMode);
        var png = StandardPng(document.Images[0]);
        Assert.Equal(3, png.ColorType);
        Assert.Equal(new byte[] { 0 }, png.Alpha);
        Assert.Equal(ExpandKeyedTexels(shown0), png.Rgba());
        Assert.Equal(SceneAlphaMeaning.Coverage, document.Images[0].Source!.Descriptor.AlphaMeaning);
        Assert.Empty(StandardPng(document.Images[1]).Alpha);
    }

    /// <summary>
    ///     A 0x0F0F stored as skin 0's first texel is never displayed (displayed texel 0 is stored texel 1), so nothing is
    ///     cut and the material is opaque. Control: the old keyed reading cut that texel.
    /// </summary>
    [Fact]
    public void AStoredKeyThatIsNeverDisplayed_CutsNothing()
    {
        ushort[] skin0 = [0x0F0F, 0x0200, 0x0300, 0x0400, 0x0500, 0x0600, 0x0700, 0x0800];
        var bytes = TwoSkinRecord(skin0, Skin1);
        var mesh = ShadowkeyMesh.Parse(bytes, "hidden-key.bin");

        Assert.Equal(0, mesh.KeyedTexelCount(0));
        Assert.All(Enumerable.Range(0, 8), i => Assert.Equal(255, mesh.DecodeSkin(0).ToDecodedTexture().Pixels[i * 4 + 3]));
        var document = ReadMesh(bytes).Document;
        Assert.All(document.Materials, static material => Assert.Equal(SceneAlphaMode.Opaque, material.AlphaMode));
        Assert.Empty(StandardPng(document.Images[0]).Alpha);
    }

    /// <summary>
    ///     A zone texture is not keyed: the four .ztx rasterizers store the light-table value with no compare, so a texel
    ///     indexing the palette's magenta entry 6 is drawn magenta, even though the light table maps entry 6 to 0x0F0F at
    ///     every bank and level. The image has no tRNS, the zone palette no transparent index, and the legacy palette keeps
    ///     entry 6 opaque. Control: the light table built from the same palette does pin entry 6 to 0x0F0F.
    /// </summary>
    [Fact]
    public void AZoneTexelThroughMagentaEntrySix_IsDrawnAsAnOpaqueColor()
    {
        var paletteRgb = ShadowkeyTestBuilder.Zone.DefaultPalette();
        var stored = new byte[ShadowkeyTextureBank.TextureLength];
        stored[5] = 6;

        var image = ShadowkeyModelImages.Texture("t.ztx00", stored, paletteRgb, 0, null);

        var png = StandardPng(image);
        Assert.Empty(png.Alpha);
        Assert.Equal(SceneAlphaMeaning.Opaque, image.Source!.Descriptor.AlphaMeaning);
        // Stored row 0 is the picture's bottom row (127), so stored texel 5 is pixel (5, 127).
        Assert.Equal(6, png.Samples[127 * 128 + 5]);
        Assert.Equal(new byte[] { 255, 0, 255, 255 }, png.Rgba().AsSpan((127 * 128 + 5) * 4, 4).ToArray());

        var legacy = ShadowkeyZonePalette.Parse(paletteRgb, "t.pal");
        Assert.Equal(((byte)255, (byte)0, (byte)255, (byte)255), legacy.GetEntry(6));
        var table = ShadowkeyLightTable.Synthesize(legacy, "t.zlu");
        Assert.Equal(ShadowkeyLightTable.ColourKeyEntry, table.Lookup(0, 25, 6));
        Assert.Equal(ShadowkeyLightTable.ColourKeyEntry, table.Lookup(3, 63, 6));
        var tableBytes = new byte[ShadowkeyLightTable.PayloadLength];
        var entries = table.Entries.Span;
        for (var i = 0; i < entries.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(tableBytes.AsSpan(i * 2), entries[i]);
        }

        var palette = ShadowkeyModelImages.ZonePalette("t", paletteRgb, tableBytes, null, null);
        Assert.Empty(palette.TransparentIndices);
        Assert.Null(palette.TransparencyRule);
        Assert.Equal(new ScenePaletteEntry(0xFF, 0x00, 0xFF, 255), palette.Entries[6]);
    }

    /// <summary>
    ///     A sprite keys a palette ENTRY equal to 0x0F0F, whatever its index, as the game's 2D blit and billboard do (the
    ///     emulated billboard drew 24 of 28 pixels with entry 5 = 0x0F0F and all 28 with 0x0F0E or 0x1F0F). Here pixel
    ///     index 1 holds the key and is cut, index 2 holds the near miss 0x0F0E and is drawn, index 6 (the zone palettes'
    ///     magenta slot) holds an ordinary color and is drawn, and the UNUSED slot 15 also holds 0x0F0F and cuts nothing.
    ///     With entry 1 made a near miss and entry 5 the key, the index-1 pixel is drawn and the index-5 pixel cut.
    /// </summary>
    [Fact]
    public void ASpriteKeysThePaletteEntry_NotTheIndex_AndAnUnusedKeyEntryCutsNothing()
    {
        static ShadowkeySprite Sprite(Action<ushort[]> fill)
        {
            var palette = new ushort[Palette.EntryCount];
            Array.Fill(palette, ShadowkeySprite.PaletteFiller);
            palette[0] = 0x0123;
            palette[1] = 0x0F0F;
            palette[2] = 0x0F0E;
            palette[5] = 0x0456;
            palette[6] = 0x0789;
            palette[15] = 0x0F0F;
            fill(palette);
            var bytes = new List<byte>();
            void U16(int value)
            {
                bytes.Add((byte)value);
                bytes.Add((byte)(value >> 8));
            }

            U16(5);
            U16(1);
            foreach (var entry in palette)
            {
                U16(entry);
            }

            U16(0);
            U16(5);
            bytes.AddRange(new byte[] { 0, 1, 2, 6, 5 });
            return ShadowkeySpritePack.ParseSprite(bytes.ToArray(), 0, "sprite");
        }

        static byte[] Alphas(ShadowkeySprite sprite)
        {
            var pixels = sprite.ToImage().ToDecodedTexture().Pixels;
            return Enumerable.Range(0, sprite.Width).Select(i => pixels[i * 4 + 3]).ToArray();
        }

        Assert.Equal(new byte[] { 255, 0, 255, 255, 255 }, Alphas(Sprite(static _ => { })));
        Assert.Equal(new byte[] { 255, 255, 255, 255, 0 }, Alphas(Sprite(static palette =>
        {
            palette[1] = 0x0F0E;
            palette[5] = 0x0F0F;
        })));
    }
}
