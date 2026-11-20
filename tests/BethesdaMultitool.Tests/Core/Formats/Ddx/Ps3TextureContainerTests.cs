using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Ddx;

/// <summary>
///     The New Vegas PlayStation 3 texture container's reader (<see cref="Ps3TextureContainer" />) over containers this
///     test builds from small DDS files and zlib (<see cref="SyntheticPs3Texture" />): one stream, two streams, a mip
///     count of 0, a 4 x 4 DXT1 with three levels, RGB of 24 and 32 bits, each guard refusing with a sentence and no
///     exception, the near misses the two readers scored (the streams in stored order, a header left unswapped, a
///     container cut short after its mark), and the DDS decoder's 4096 limit, which the largest PS3 texture
///     (4096 x 2048) passes.
/// </summary>
public sealed class Ps3TextureContainerTests
{
    /// <summary>
    ///     An 8 x 8 DXT1 with four levels in one stream (the shape of <c>textures\clutter\chalk.ddx</c>, the reports'
    ///     worked example) rebuilds into the DDS it was made from, byte for byte, header included.
    /// </summary>
    [Fact]
    public void OneStream_RebuildsTheDdsByteForByte()
    {
        var dds = SyntheticPs3Texture.FourCc("DXT1", 8, 8, 4, SyntheticPs3Texture.Stamped(56, 1));
        var container = SyntheticPs3Texture.Container(dds);

        Assert.True(Ps3TextureContainer.TryRebuild(container, out var rebuilt, out var refusal), refusal);
        Assert.Equal(dds, rebuilt);
        Assert.Equal(dds, Ps3TextureContainer.Rebuild(container));
    }

    /// <summary>
    ///     A 64 x 32 DXT1 with seven levels in two streams rebuilds with stream 1 (the top level) first. Near miss: the
    ///     streams in the order they are stored (stream 0, then stream 1), which is not the DDS.
    /// </summary>
    [Fact]
    public void TwoStreams_PutTheTopLevelFirst()
    {
        var payload = SyntheticPs3Texture.Stamped(SyntheticPs3Texture.BlockChainBytes(64, 32, 7, 8), 2);
        var dds = SyntheticPs3Texture.FourCc("DXT1", 64, 32, 7, payload);
        var top = SyntheticPs3Texture.BlockLevelBytes(64, 32, 8);
        var container = SyntheticPs3Texture.Container(dds, top, twoStreams: true);
        byte[] storedOrder = [.. dds.AsSpan(0, 128), .. dds.AsSpan(128 + top), .. dds.AsSpan(128, top)];

        Assert.True(Ps3TextureContainer.TryRebuild(container, out var rebuilt, out var refusal), refusal);
        Assert.Equal(dds, rebuilt);
        Assert.NotEqual(dds, storedOrder);
        Assert.NotEqual(storedOrder, rebuilt);
    }

    /// <summary>A DXT5 and a DXT3 in two streams rebuild too (16-byte blocks).</summary>
    [Theory]
    [InlineData("DXT5")]
    [InlineData("DXT3")]
    public void SixteenByteBlocks_Rebuild(string fourCc)
    {
        var payload = SyntheticPs3Texture.Stamped(SyntheticPs3Texture.BlockChainBytes(64, 64, 7, 16), 3);
        var dds = SyntheticPs3Texture.FourCc(fourCc, 64, 64, 7, payload);
        var container = SyntheticPs3Texture.Container(dds, SyntheticPs3Texture.BlockLevelBytes(64, 64, 16), true);

        Assert.True(Ps3TextureContainer.TryRebuild(container, out var rebuilt, out var refusal), refusal);
        Assert.Equal(dds, rebuilt);
    }

    /// <summary>
    ///     A mip count of 0 (no MIPMAPCOUNT flag, as on 1,842 shipped textures) is one level: a 4 x 4 DXT1 of one block
    ///     rebuilds and decodes at 4 x 4 with one level.
    /// </summary>
    [Fact]
    public void MipCountZero_IsOneLevel()
    {
        var dds = SyntheticPs3Texture.FourCc("DXT1", 4, 4, 0, SyntheticPs3Texture.Stamped(8, 4));
        var container = SyntheticPs3Texture.Container(dds);

        Assert.True(Ps3TextureContainer.TryRebuild(container, out var rebuilt, out var refusal), refusal);
        Assert.Equal(dds, rebuilt);
        var decoded = DdsTextureDecoder.Decode(rebuilt);
        Assert.NotNull(decoded);
        Assert.Equal((4, 4, 1), (decoded.Width, decoded.Height, decoded.MipCount));
    }

    /// <summary>
    ///     A 4 x 4 DXT1 declaring three levels holds 24 bytes, each level below a block padded to a whole block, as
    ///     some shipped textures do; it rebuilds and decodes with three levels.
    /// </summary>
    [Fact]
    public void FourByFourDxt1WithThreeLevels_PadsEachLevelToABlock()
    {
        var dds = SyntheticPs3Texture.FourCc("DXT1", 4, 4, 3, SyntheticPs3Texture.Stamped(24, 5));
        var container = SyntheticPs3Texture.Container(dds);

        Assert.True(Ps3TextureContainer.TryRebuild(container, out var rebuilt, out var refusal), refusal);
        Assert.Equal(dds, rebuilt);
        Assert.Equal(3, DdsTextureDecoder.Decode(rebuilt)?.MipCount);
    }

    /// <summary>The uncompressed formats the build uses: RGB24 (1 x 1, mips 0) and ARGB32 (2 x 8, mips 0).</summary>
    [Theory]
    [InlineData(24, 1, 1)]
    [InlineData(32, 2, 8)]
    public void UncompressedRgb_Rebuilds(int bits, int width, int height)
    {
        var payload = SyntheticPs3Texture.Stamped(width * height * bits / 8, 6);
        var dds = SyntheticPs3Texture.Rgb(bits, width, height, 0, payload);
        var container = SyntheticPs3Texture.Container(dds);

        Assert.True(Ps3TextureContainer.TryRebuild(container, out var rebuilt, out var refusal), refusal);
        Assert.Equal(dds, rebuilt);
        Assert.NotNull(DdsTextureDecoder.Decode(rebuilt));
    }

    /// <summary>
    ///     The size comes from the big-endian header without inflating anything. Near miss: the little-endian reading
    ///     of the same words, which is not a size.
    /// </summary>
    [Fact]
    public void Size_IsReadFromTheBigEndianHeader()
    {
        var container = SyntheticPs3Texture.Container(
            SyntheticPs3Texture.FourCc("DXT1", 64, 32, 0, new byte[1024]));

        Assert.True(Ps3TextureContainer.TryReadSize(container, out var width, out var height));
        Assert.Equal((64, 32), (width, height));
        Assert.NotEqual(64, BitConverter.ToInt32(container, 24));
        Assert.False(Ps3TextureContainer.TryReadSize("3PZO"u8, out _, out _));
        Assert.False(Ps3TextureContainer.TryReadSize(new byte[Ps3TextureContainer.HeaderBytes], out _, out _));
    }

    /// <summary>
    ///     The mark alone decides: a DDS, an Xbox 360 DDX and three letters of the mark are not containers.
    /// </summary>
    [Fact]
    public void Mark_IsTheWholeCheck()
    {
        Assert.True(Ps3TextureContainer.IsContainer("3PZO"u8));
        Assert.False(Ps3TextureContainer.IsContainer("DDS "u8));
        Assert.False(Ps3TextureContainer.IsContainer("3XDO"u8));
        Assert.False(Ps3TextureContainer.IsContainer("3PZ"u8));
        Assert.Equal("3PZO", Ps3TextureContainer.Magic);
    }

    /// <summary>
    ///     Every guard refuses with one sentence and no exception, and <see cref="Ps3TextureContainer.Rebuild" />
    ///     throws only <see cref="InvalidDataException" /> carrying the same sentence; the sentence names the guard
    ///     that fired (<paramref name="expected" /> is its distinguishing part). Which guard fires: the length guard
    ///     for "mark-only" and "header-cut"; the one stream's inflate or trailer check for "stream-cut" (cut inside
    ///     the stream, so which of the two depends on the deflate bytes: only the stream is named); the version,
    ///     header, cube, format and edge guards; the 64 MiB bound for "over-bound"; the exact-size check for
    ///     "fewer-levels-than-declared" (fewer bytes) and "count-without-flag" (a count without the MIPMAPCOUNT flag
    ///     is one level, so the stream holds more); stream 1's zlib header for "split-late" and "split-early" (the
    ///     window opens one byte off its stream; stream 1 is inflated first), not the split-range guard, which
    ///     "split-past-end" reaches; the trailer check for "trailing-byte"; the two-streams-one-level guard for its
    ///     case (it fires from the header, before any size check); the zlib header check for "not-zlib". The control
    ///     is <see cref="OneStream_RebuildsTheDdsByteForByte" /> and <see cref="TwoStreams_PutTheTopLevelFirst" />:
    ///     the same builders without the damage rebuild.
    /// </summary>
    [Theory]
    [InlineData("mark-only", "shorter than its 140-byte header")]
    [InlineData("header-cut", "shorter than its 140-byte header")]
    [InlineData("stream-cut", "The one stream of the 3PZO container")]
    [InlineData("version", "version byte is 5")]
    [InlineData("header-unswapped", "does not hold a big-endian DDS header")]
    [InlineData("cube-map", "is a cube map or a volume")]
    [InlineData("ati2", "is not DXT1, DXT3, DXT5")]
    [InlineData("zero-width", "is 0 x 8, outside 1 to 16384")]
    [InlineData("edge", "is 32768 x 4, outside 1 to 16384")]
    [InlineData("over-bound", "-byte bound")]
    [InlineData("fewer-levels-than-declared", "inflates to 32 bytes where the header implies 56")]
    [InlineData("count-without-flag", "inflates to more than 32 bytes")]
    [InlineData("split-late", "Stream 1 of the 3PZO container")]
    [InlineData("split-early", "Stream 1 of the 3PZO container")]
    [InlineData("split-past-end", "does not leave two streams")]
    [InlineData("trailing-byte", "does not end where its window ends")]
    [InlineData("two-streams-one-level", "has two streams but its header declares one level")]
    [InlineData("not-zlib", "is not a whole zlib stream")]
    public void Guard_RefusesWithASentence(string damage, string expected)
    {
        var container = Damaged(damage);

        var rebuilt = Ps3TextureContainer.TryRebuild(container, out var dds, out var refusal);

        Assert.False(rebuilt, damage);
        Assert.Null(dds);
        Assert.NotNull(refusal);
        Assert.Contains(expected, refusal, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(refusal));
        Assert.EndsWith(".", refusal, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', refusal);
        var thrown = Assert.Throws<InvalidDataException>(() => Ps3TextureContainer.Rebuild(container));
        Assert.Equal(refusal, thrown.Message);
    }

    /// <summary>
    ///     A stream whose zlib header sets the preset-dictionary bit (<c>78 20</c>, <c>78 BB</c>: valid headers that
    ///     need a dictionary) is refused with a sentence and nothing escapes. The review's claim about which
    ///     exception .NET's inflater throws there (an IOException kind for a return code it does not map) was not
    ///     run here; the fact holds whichever it is, InvalidDataException or IOException.
    /// </summary>
    [Theory]
    [InlineData(0xBB)]
    [InlineData(0x20)]
    public void PresetDictionaryStream_IsRefusedWithoutAnException(int flags)
    {
        var container = SyntheticPs3Texture.Container(
            SyntheticPs3Texture.FourCc("DXT1", 8, 8, 4, SyntheticPs3Texture.Stamped(56, 14)));
        container[SyntheticPs3Texture.HeaderBytes] = 0x78;
        container[SyntheticPs3Texture.HeaderBytes + 1] = (byte)flags;

        var rebuilt = Ps3TextureContainer.TryRebuild(container, out var dds, out var refusal);

        Assert.False(rebuilt);
        Assert.Null(dds);
        Assert.NotNull(refusal);
        Assert.StartsWith("The one stream of the 3PZO container", refusal, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A 146-byte file that declares a 4096 x 4096 DXT1 (8 MiB) is refused from its header: six bytes of stream
    ///     cannot inflate to that (deflate's ratio is at most 1,032 to 1), so nothing large is allocated. Control:
    ///     <see cref="LargestPs3Size_PassesTheDecodersLimit" />, whose 4 MiB of zeros compress about 1,026 to 1 and
    ///     rebuild.
    /// </summary>
    [Fact]
    public void TinyFileDeclaringALargeTexture_IsRefusedFromItsHeader()
    {
        var header = SyntheticPs3Texture.Container(SyntheticPs3Texture.FourCc("DXT1", 4096, 4096, 0, new byte[8]));
        var container = header[..(SyntheticPs3Texture.HeaderBytes + 6)];

        Assert.Equal(146, container.Length);
        Assert.False(Ps3TextureContainer.TryRebuild(container, out _, out var refusal));
        Assert.Contains("more than its 6 bytes of streams can inflate to", refusal, StringComparison.Ordinal);
    }

    /// <summary>The declared size over the 64 MiB bound is refused from the header, naming the bound.</summary>
    [Fact]
    public void OverTheBound_IsRefusedBeforeInflating()
    {
        Assert.False(Ps3TextureContainer.TryRebuild(Damaged("over-bound"), out _, out var refusal));
        Assert.Contains("67108864-byte bound", refusal, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The largest PS3 textures (4096 x 2048) pass the DDS decoder's limit (an edge over 4096 is refused): a 4096 x
    ///     2048 DXT1 rebuilds and decodes at its size. Control: an 8192 x 4 DXT1 rebuilds (its edge is within the
    ///     reader's 16,384) but the decoder refuses it, so the limit is real.
    /// </summary>
    [Fact]
    public void LargestPs3Size_PassesTheDecodersLimit()
    {
        var large = SyntheticPs3Texture.FourCc("DXT1", 4096, 2048, 0,
            new byte[SyntheticPs3Texture.BlockLevelBytes(4096, 2048, 8)]);
        var wide = SyntheticPs3Texture.FourCc("DXT1", 8192, 4, 0,
            new byte[SyntheticPs3Texture.BlockLevelBytes(8192, 4, 8)]);

        Assert.True(Ps3TextureContainer.TryRebuild(SyntheticPs3Texture.Container(large), out var largeDds, out _));
        Assert.True(Ps3TextureContainer.TryRebuild(SyntheticPs3Texture.Container(wide), out var wideDds, out _));
        var decoded = DdsTextureDecoder.Decode(largeDds);
        Assert.NotNull(decoded);
        Assert.Equal((4096, 2048), (decoded.Width, decoded.Height));
        Assert.Null(DdsTextureDecoder.Decode(wideDds));
    }

    /// <summary>One damaged container per guard, each made from a container that rebuilds.</summary>
    private static byte[] Damaged(string damage)
    {
        var dxt1 = SyntheticPs3Texture.FourCc("DXT1", 8, 8, 4, SyntheticPs3Texture.Stamped(56, 7));
        var one = SyntheticPs3Texture.Container(dxt1);
        var chain = SyntheticPs3Texture.FourCc("DXT1", 64, 32, 7,
            SyntheticPs3Texture.Stamped(SyntheticPs3Texture.BlockChainBytes(64, 32, 7, 8), 8));
        var two = SyntheticPs3Texture.Container(chain, SyntheticPs3Texture.BlockLevelBytes(64, 32, 8), true);
        var split = BinaryPrimitives.ReadUInt32BigEndian(two.AsSpan(SyntheticPs3Texture.SplitOffset));
        return damage switch
        {
            "mark-only" => "3PZO"u8.ToArray(),
            "header-cut" => one[..100],
            "stream-cut" => one[..^5],
            "version" => SyntheticPs3Texture.Container(dxt1, version: 5),
            "header-unswapped" => SyntheticPs3Texture.Container(dxt1, swapHeader: false),
            "cube-map" => SyntheticPs3Texture.Container(
                SyntheticPs3Texture.FourCc("DXT1", 8, 8, 4, SyntheticPs3Texture.Stamped(56, 7), caps2: 0xFE00)),
            "ati2" => SyntheticPs3Texture.Container(
                SyntheticPs3Texture.FourCc("ATI2", 8, 8, 4, SyntheticPs3Texture.Stamped(112, 7))),
            "zero-width" => SyntheticPs3Texture.Container(SyntheticPs3Texture.FourCc("DXT1", 0, 8, 0, new byte[8])),
            "edge" => SyntheticPs3Texture.Container(SyntheticPs3Texture.FourCc("DXT1", 32768, 4, 0, new byte[8])),
            "over-bound" => SyntheticPs3Texture.Container(SyntheticPs3Texture.Rgb(32, 8192, 8192, 0, new byte[16])),
            "fewer-levels-than-declared" => SyntheticPs3Texture.Container(
                SyntheticPs3Texture.FourCc("DXT1", 8, 8, 4, SyntheticPs3Texture.Stamped(32, 7))),
            "count-without-flag" => SyntheticPs3Texture.Container(
                SyntheticPs3Texture.FourCc("DXT1", 8, 8, 4, SyntheticPs3Texture.Stamped(56, 7), flagCount: false)),
            "split-late" => SyntheticPs3Texture.WithWord(two, SyntheticPs3Texture.SplitOffset, split + 1),
            "split-early" => SyntheticPs3Texture.WithWord(two, SyntheticPs3Texture.SplitOffset, split - 1),
            "split-past-end" => SyntheticPs3Texture.WithWord(two, SyntheticPs3Texture.SplitOffset, 0x00FFFFFF),
            "trailing-byte" => [.. one, 0x00],
            "two-streams-one-level" => TwoStreamsOneLevel(),
            "not-zlib" => NotZlib(one),
            _ => throw new ArgumentOutOfRangeException(nameof(damage), damage, null)
        };
    }

    /// <summary>A single-level texture whose container still carries a split, as if it had two streams.</summary>
    private static byte[] TwoStreamsOneLevel()
    {
        var dds = SyntheticPs3Texture.FourCc("DXT1", 8, 8, 0, SyntheticPs3Texture.Stamped(32, 9));
        return SyntheticPs3Texture.Container(dds, 16, twoStreams: true);
    }

    /// <summary>The one stream's zlib header and first deflate bytes overwritten with zeros.</summary>
    private static byte[] NotZlib(byte[] container)
    {
        var copy = container.ToArray();
        copy.AsSpan(SyntheticPs3Texture.HeaderBytes, 4).Clear();
        return copy;
    }
}
