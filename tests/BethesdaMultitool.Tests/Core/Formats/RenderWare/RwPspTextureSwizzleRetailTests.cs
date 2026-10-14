using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.RenderWare;

/// <summary>
///     The legible-text control for the PSP block unswizzle. The January 31, 2007 boot sequence's
///     <c>LegalScreen</c> raster (512 x 512, Indexed8, a 512-byte row pitch) reads as the copyright notice,
///     "The Elder Scrolls IV: Oblivion (c) 2006 Bethesda Softworks LLC ... Uses Bink Video", only when its
///     16-byte by 8-row blocks are put back in place; read in row order it is striped noise. Palette, alpha
///     and pixel-count checks cannot tell the two apart, which is why this pin exists.
/// </summary>
/// <remarks>All hashes were established on October 13, 2026 by two independent Python decoders (the
/// verifier's and the implementer's), which agree on both readings. Only the 791,940-byte entry is read.</remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class RwPspTextureSwizzleRetailTests
{
    private const string EntryHash = "8319353CEF1B6E381E19E8EBD69AC47C3D5108A0856A0D967E8C5E6DF29A09DA";
    private const string DictionaryHash = "3CAD3099AC52E90D41E439144A465843A15A79319E994C20159E98FC31842C5D";
    private const string BodyHash = "CE5D6B16CBB37BB8C525CB48EA5391524EDCFE22CFB93E881F39D5388985969A";
    private const string UnswizzledHash = "F9DE60626BDEF24421574B5EC1F9EF72DFD72B7CB0378F8F0BBE46A9B1E0DACF";
    private const string LinearHash = "CCFE6B3BEB998DADAE4AFB6B5B98658F7EFC061C0F6E11297833461B6F611816";

    /// <summary>
    ///     ⚑ The decoder returns the legible image, and the near miss is live: the same retail body with the
    ///     swizzle bit cleared decodes in row order to the striped image BMT produced until 2026-10-13.
    /// </summary>
    [Fact]
    public void LegalScreenDecodesToItsLegibleUnswizzledImage()
    {
        var bytes = ReadPinnedEntry();
        var resource = Assert.Single(OblivionPspResourceReader.ReadResources(bytes));
        Assert.Equal("rwID_TEXDICTIONARY", resource.TypeName);
        Assert.Equal(176, resource.HeaderLength);
        Assert.Equal(276, resource.PayloadOffset);
        Assert.Equal(790168, resource.PayloadLength);
        Assert.True(resource.IsRenderWareStream);
        Assert.Equal(RwChunk.TextureDictionary, resource.RootChunkType);
        var source = bytes.AsSpan(resource.PayloadOffset, resource.PayloadLength);
        Assert.Equal(DictionaryHash, Hash(source));

        var origin = new RwPspTextureDictionaryOrigin("original:OblivionPSP:2007-1-31:GR.ARC",
            17, "BootSequence", 52164320, bytes.Length, 0, resource.PayloadOffset, resource.AuthoringPath);
        var dictionary = RwPspTextureDictionaryReader.TryRead(source, origin, 1024 * 1024, out var dictionaryError);
        Assert.Null(dictionaryError);
        Assert.NotNull(dictionary);
        Assert.Equal(0x00090003u, dictionary.RawStructureWord);
        Assert.Equal(3, dictionary.Rasters.Count);
        Assert.Equal("LegalScreen", dictionary.Rasters[0].ExactName);
        Assert.Equal("ClimaxScreen", dictionary.Rasters[1].ExactName);
        Assert.Equal("BethesdaScreen", dictionary.Rasters[2].ExactName);
        var candidates = dictionary.FindExactName("LegalScreen");
        Assert.Equal(RwPspTextureCandidateStatus.Unique, candidates.Status);
        var raster = Assert.Single(candidates.Occurrences);
        Assert.Same(dictionary.Rasters[0], raster);
        Assert.Equal((28, 40), (raster.Chunk.HeaderOffset, raster.Structure.HeaderOffset));
        Assert.Equal(BodyHash, Hash(raster.Structure.Payload.Span));
        Assert.Equal(1u, BinaryPrimitives.ReadUInt32LittleEndian(raster.Structure.Payload.Span[0x60..]));

        var texture = raster.TryDecode(4 * 1024 * 1024, out var decodeError);
        Assert.Null(decodeError);
        Assert.NotNull(texture);
        Assert.Equal("LegalScreen", texture.Name);
        Assert.Empty(texture.MaskName);
        Assert.Equal(RwPspPixelFormat.Indexed8, texture.Format);
        Assert.Equal((512, 512, 1), (texture.Width, texture.Height, texture.MipCount));
        Assert.Equal(1u, texture.SwizzleWord);
        Assert.True(texture.IsSwizzled);
        Assert.Equal(0x1102u, texture.FilterAddressingWord);
        Assert.Equal(UnswizzledHash, Hash(texture.Rgba));
        Assert.NotEqual(LinearHash, Hash(texture.Rgba));

        // The near miss: clearing bit 0 of +0x60 on a copy selects row order and reproduces the striped image.
        var rowOrder = raster.Structure.Payload.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(rowOrder.AsSpan(0x60), 0);
        var linear = RwPspTexture.TryParse(rowOrder);
        Assert.NotNull(linear);
        Assert.False(linear.IsSwizzled);
        Assert.Equal(LinearHash, Hash(linear.Rgba));
        Assert.Equal(BodyHash, Hash(raster.Structure.Payload.Span));
        Assert.Equal(EntryHash, Hash(bytes));
    }

    /// <summary>Reads only the fixed BootSequence entry, never the full pack.</summary>
    /// <returns>The bounded original entry after exact metadata and content checks.</returns>
    private static byte[] ReadPinnedEntry()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Travels.OblivionPspBuild("2007-1-31");
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("Oblivion PSP 2007-1-31"));
        Assert.NotNull(build);
        var pack = Path.Combine(build, "PSP_GAME", "USRDIR", "GR.ARC");
        Assert.True(File.Exists(pack), $"The named original PSP archive is missing: {pack}");
        Assert.Equal(193893322L, new FileInfo(pack).Length);
        var archive = OblivionPspArchive.Parse(pack);
        Assert.True(archive.IsTagged);
        Assert.Equal(138, archive.Entries.Count);
        var entry = Assert.Single(archive.Entries, static value => value.Name == "BootSequence");
        Assert.Equal(entry, archive.Entries[17]);
        Assert.Equal(52164320L, entry.Offset);
        Assert.Equal(791940L, entry.Size);
        var bytes = new byte[checked((int)entry.Size)];
        using var stream = File.OpenRead(pack);
        stream.Position = entry.Offset;
        stream.ReadExactly(bytes);
        Assert.Equal(EntryHash, Hash(bytes));
        return bytes;
    }

    /// <summary>Computes a stable full-buffer SHA256 without retaining or copying private payloads.</summary>
    /// <param name="bytes">The source or decoded bytes to identify.</param>
    /// <returns>The uppercase hexadecimal content digest.</returns>
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
