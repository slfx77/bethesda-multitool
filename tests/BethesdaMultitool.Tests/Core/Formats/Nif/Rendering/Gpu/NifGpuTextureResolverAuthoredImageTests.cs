using System.Buffers.Binary;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     A texture request named .tga or .bmp resolves its .dds spelling first, then the stored file in one read, decoded
///     as the TGA or BMP it is when it is no DDS (CS-TGA-TEXTURES: the Elder Scrolls Construction Set discs ship their
///     loose meshes with loose .tga and .bmp textures and no .dds, so every one drew untextured). Synthetic loose files
///     only.
/// </summary>
public sealed class NifGpuTextureResolverAuthoredImageTests
{
    private static readonly byte[] Bc1Block = [0x00, 0xF8, 0x1F, 0x00, 0x1B, 0x6C, 0xB1, 0xE4];

    /// <summary>
    ///     A 2 x 2 32-bit TGA stored bottom row first (descriptor 0x08: origin bottom left) and no .dds spelling: the
    ///     payload is RGBA, top row first, level 0 the file's pixels and level 1 their 2 x 2 box average, rounded half
    ///     up. Near misses: a resolver that decodes only DDS returns null; a reader that ignores the origin returns the
    ///     rows swapped; a chain without level 1 has one mip. The receipts can be stated as tile dependencies: a
    ///     second, failed read of the same file would make the set null.
    /// </summary>
    [Fact]
    public void GetTexture_DecodesAStoredTgaWhenNoDdsSpellingExists()
    {
        var root = Directory.CreateTempSubdirectory("bmt-texture-authored-tga-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "textures"));
            File.WriteAllBytes(Path.Combine(root, "textures", "a.tga"), Tga32BottomLeft(2, 2,
            [
                30, 20, 10, 255, 60, 50, 40, 255, // stored first: the BOTTOM row, B G R A
                90, 80, 70, 128, 120, 110, 100, 64 // the top row
            ]));

            using var resolver = new NifGpuTextureResolver(AssetSourcePlan.FromPaths([root]));
            var texture = resolver.GetTexture(@"textures\a.tga");

            Assert.NotNull(texture);
            Assert.Equal(GpuTexturePayloadFormat.Rgba8, texture.Format);
            Assert.Equal((2, 2), (texture.Width, texture.Height));
            Assert.Equal(2, texture.MipCount);
            Assert.Equal("authored-image:TGA", texture.Derivation);
            Assert.False(texture.StoredSrgb);
            Assert.Equal(
                new byte[] { 70, 80, 90, 128, 100, 110, 120, 64, 10, 20, 30, 255, 40, 50, 60, 255 },
                texture.MipLevels[0].Bytes.ToArray());
            Assert.Equal((1, 1), (texture.MipLevels[1].Width, texture.MipLevels[1].Height));
            // (70 + 100 + 10 + 40 + 2) / 4 = 55, (80 + 110 + 20 + 50 + 2) / 4 = 65, (90 + 120 + 30 + 60 + 2) / 4 = 75,
            // (128 + 64 + 255 + 255 + 2) / 4 = 176.
            Assert.Equal(new byte[] { 55, 65, 75, 176 }, texture.MipLevels[1].Bytes.ToArray());

            Assert.NotEmpty(texture.AssetReadReceipts);
            Assert.NotNull(ActorTileDependencySet.TryCreate([], texture.AssetReadReceipts, [], out _));
            Assert.Single(texture.AssetReadReceipts,
                receipt => receipt.RequestedPath.EndsWith("a.tga", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     Both a.tga and a.dds stored: the .dds spelling draws (BC1, from the DDS), as Morrowind.exe's ResolveFile
    ///     tries it first and as every such request drew before. Near miss: the stored-first order would now draw the
    ///     TGA (RGBA).
    /// </summary>
    [Fact]
    public void GetTexture_PrefersTheDdsSpellingOverAStoredTga()
    {
        var root = Directory.CreateTempSubdirectory("bmt-texture-authored-both-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "textures"));
            File.WriteAllBytes(Path.Combine(root, "textures", "a.tga"), Tga32BottomLeft(1, 1, [1, 2, 3, 255]));
            File.WriteAllBytes(Path.Combine(root, "textures", "a.dds"), Bc1Dds());

            using var resolver = new NifGpuTextureResolver(AssetSourcePlan.FromPaths([root]));
            var texture = resolver.GetTexture(@"textures\a.tga");

            Assert.NotNull(texture);
            Assert.Equal(GpuTexturePayloadFormat.BC1, texture.Format);
            Assert.Equal(Bc1Block, Assert.Single(texture.MipLevels).Bytes.ToArray());
            // A plain DDS's derivation (NifTextureLoader.ConvertDdxNormalPairIfNeeded), never "authored-image:".
            Assert.Equal("single-source", texture.Derivation);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     A .dds spelling that exists but does not decode, beside a stored TGA: nothing draws. The rule chooses by
    ///     existence (ResolveFile as BMT reads it), so the stored file is tried only when no .dds spelling exists. Near
    ///     miss: a fallback on "the .dds drew nothing" would draw the TGA.
    /// </summary>
    [Fact]
    public void GetTexture_DoesNotPassOverAnExistingDdsThatDoesNotDecode()
    {
        var root = Directory.CreateTempSubdirectory("bmt-texture-authored-baddds-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "textures"));
            File.WriteAllBytes(Path.Combine(root, "textures", "a.tga"), Tga32BottomLeft(1, 1, [1, 2, 3, 255]));
            File.WriteAllBytes(Path.Combine(root, "textures", "a.dds"), new byte[64]);

            using var resolver = new NifGpuTextureResolver(AssetSourcePlan.FromPaths([root]));

            Assert.Null(resolver.GetTexture(@"textures\a.tga"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     A 2 x 1 24-bit BMP (rows bottom up, each padded to four bytes, B G R) and no .dds spelling: opaque RGBA, and
    ///     level 1 the average of the two pixels. Near miss: a resolver that decodes only DDS returns null.
    /// </summary>
    [Fact]
    public void GetTexture_DecodesAStoredBmpOpaque()
    {
        var root = Directory.CreateTempSubdirectory("bmt-texture-authored-bmp-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "textures"));
            File.WriteAllBytes(Path.Combine(root, "textures", "b.bmp"), Bmp24(2, 1, [30, 20, 10, 60, 50, 40, 0, 0]));

            using var resolver = new NifGpuTextureResolver(AssetSourcePlan.FromPaths([root]));
            var texture = resolver.GetTexture(@"textures\b.bmp");

            Assert.NotNull(texture);
            Assert.Equal(GpuTexturePayloadFormat.Rgba8, texture.Format);
            Assert.Equal("authored-image:BMP", texture.Derivation);
            Assert.Equal(new byte[] { 10, 20, 30, 255, 40, 50, 60, 255 }, texture.MipLevels[0].Bytes.ToArray());
            // (10 + 40 + 10 + 40 + 2) / 4 = 25, (20 + 50 + 20 + 50 + 2) / 4 = 35, (30 + 60 + 30 + 60 + 2) / 4 = 45.
            Assert.Equal(new byte[] { 25, 35, 45, 255 }, texture.MipLevels[1].Bytes.ToArray());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     A file named .tga whose bytes are no TGA (image type 0) and no DDS: no payload and no exception, as before.
    /// </summary>
    [Fact]
    public void GetTexture_DeclinesATgaNamedFileThatIsNoImage()
    {
        var root = Directory.CreateTempSubdirectory("bmt-texture-authored-bad-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "textures"));
            File.WriteAllBytes(Path.Combine(root, "textures", "bad.tga"), new byte[64]);

            using var resolver = new NifGpuTextureResolver(AssetSourcePlan.FromPaths([root]));

            Assert.Null(resolver.GetTexture(@"textures\bad.tga"));
            Assert.Null(NifGpuTextureResolver.DecodeAuthoredImage(new byte[64], @"textures\bad.tga"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     TGA-IDFIELD on the native viewer's route: a stored 24-bit TGA with a 16-byte image ID field (the length of
    ///     the Construction Set's TX_Guar_Body.tga, whose ID is its name) and no .dds spelling resolves to the file's
    ///     own pixels, the same level 0 as the identical image without the field. The file with the field is the one
    ///     that discriminates: the build-69 decode, which read the field as pixels, drew the ID text there (the Guar
    ///     purple and green). The ID-less file is a control that draws right before and after.
    /// </summary>
    [Fact]
    public void GetTexture_SkipsTheImageIdFieldOfAStoredTga()
    {
        var root = Directory.CreateTempSubdirectory("bmt-texture-authored-tga-id-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "textures"));
            byte[] bottomRowFirstBgr = [93, 123, 158, 107, 145, 73];
            File.WriteAllBytes(Path.Combine(root, "textures", "tx_guar_body.tga"),
                Tga24BottomLeft(2, 1, "TX_Guar_Body.tga"u8.ToArray(), bottomRowFirstBgr));
            File.WriteAllBytes(Path.Combine(root, "textures", "no_id.tga"),
                Tga24BottomLeft(2, 1, [], bottomRowFirstBgr));

            using var resolver = new NifGpuTextureResolver(AssetSourcePlan.FromPaths([root]));
            var withId = resolver.GetTexture(@"textures\tx_guar_body.tga");
            var withoutId = resolver.GetTexture(@"textures\no_id.tga");

            Assert.NotNull(withId);
            Assert.NotNull(withoutId);
            Assert.Equal("authored-image:TGA", withId.Derivation);
            Assert.Equal((2, 1), (withId.Width, withId.Height));
            byte[] expected = [158, 123, 93, 255, 73, 145, 107, 255];
            Assert.Equal(expected, withId.MipLevels[0].Bytes.ToArray());
            Assert.Equal(expected, withoutId.MipLevels[0].Bytes.ToArray());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     The persistent-cache revision is appended only to a .tga or .bmp request (any letter case) whose stored
    ///     spelling exists exactly; a .dds or .png request, or a .tga request with no stored file, keeps its key. Near
    ///     miss: a revision on every .tga request would throw away retail Morrowind's warm entries, whose archives hold
    ///     only .dds. Since TGA-IDFIELD a stored .tga request (any letter case) also takes |tga-id-v1, so an entry
    ///     decoded with an image ID field read as pixels is never served again, while a .bmp request keeps the key it
    ///     had. Near misses: the base code, which gives the .tga requests no second revision; a second revision on
    ///     the .bmp request too, which would throw away its warm entry though a BMP decodes as before.
    /// </summary>
    [Fact]
    public void ScopeAuthoredImageRevision_AppendsOnlyWhenTheStoredTgaOrBmpExists()
    {
        Func<string, bool> exists = _ => true;
        Func<string, bool> missing = _ => false;

        Assert.Equal("k|tga-bmp-v1|tga-id-v1",
            NifGpuTextureResolver.ScopeAuthoredImageRevision("k", @"textures\a.tga", exists));
        Assert.Equal("k|tga-bmp-v1|tga-id-v1",
            NifGpuTextureResolver.ScopeAuthoredImageRevision("k", @"TEXTURES\A.TGA", exists));
        Assert.Equal("k|tga-bmp-v1", NifGpuTextureResolver.ScopeAuthoredImageRevision("k", @"TEXTURES\A.BMP", exists));
        Assert.Equal("k", NifGpuTextureResolver.ScopeAuthoredImageRevision("k", @"textures\a.tga", missing));
        Assert.Equal("k", NifGpuTextureResolver.ScopeAuthoredImageRevision("k", @"textures\a.dds", exists));
        Assert.Equal("k", NifGpuTextureResolver.ScopeAuthoredImageRevision("k", @"textures\a.png", exists));
    }

    /// <summary>An uncompressed true-color 32-bit TGA, origin bottom left, with the given B G R A pixels.</summary>
    private static byte[] Tga32BottomLeft(int width, int height, byte[] bottomRowFirstBgra)
    {
        var header = new byte[18];
        header[2] = 2; // uncompressed true color
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(12), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(14), (ushort)height);
        header[16] = 32;
        header[17] = 0x08; // eight alpha bits; bit 5 clear: origin bottom left
        return [.. header, .. bottomRowFirstBgra];
    }

    /// <summary>An uncompressed 24-bit TGA, origin bottom left: header, image ID field, B G R pixels.</summary>
    private static byte[] Tga24BottomLeft(int width, int height, byte[] id, byte[] bottomRowFirstBgr)
    {
        var header = new byte[18];
        header[0] = (byte)id.Length; // the image ID field's length
        header[2] = 2; // uncompressed true color
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(12), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(14), (ushort)height);
        header[16] = 24;
        return [.. header, .. id, .. bottomRowFirstBgr];
    }

    /// <summary>A 24-bit BI_RGB BMP with a BITMAPINFOHEADER and the given padded, bottom-up B G R rows.</summary>
    private static byte[] Bmp24(int width, int height, byte[] paddedRows)
    {
        var bytes = new byte[54 + paddedRows.Length];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        Word(2, (uint)bytes.Length);
        Word(10, 54); // pixel data offset
        Word(14, 40); // BITMAPINFOHEADER size
        Word(18, (uint)width);
        Word(22, (uint)height); // positive: bottom-up
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(26), 1); // planes
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(28), 24); // bits per pixel
        Word(34, (uint)paddedRows.Length); // image size
        paddedRows.CopyTo(bytes, 54);
        return bytes;

        void Word(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
    }

    /// <summary>A 4 x 4 single-level DDS holding <see cref="Bc1Block" /> (FourCC DXT1).</summary>
    private static byte[] Bc1Dds()
    {
        var bytes = new byte[128 + 8];
        "DDS "u8.CopyTo(bytes);
        Word(4, 124); // DDS_HEADER size
        Word(8, 0x81007); // caps, height, width, pixel format, linear size
        Word(12, 4); // height
        Word(16, 4); // width
        Word(20, 8); // linear size: one BC1 block
        Word(28, 1); // mip count
        Word(76, 32); // DDS_PIXELFORMAT size
        Word(80, 0x4); // DDPF_FOURCC
        "DXT1"u8.CopyTo(bytes.AsSpan(84));
        Word(108, 0x1000); // DDSCAPS_TEXTURE
        Bc1Block.CopyTo(bytes, 128);
        return bytes;

        void Word(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
    }
}
