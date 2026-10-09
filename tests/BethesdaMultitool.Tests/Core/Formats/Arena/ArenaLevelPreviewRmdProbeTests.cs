using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     Synthetic vectors for the 3D level pane's <c>.RMD</c> content probe
///     (<see cref="ArenaLevelPreview.IsCompressedRmd" />): what it claims, what it refuses, and the two
///     decisions it carries from the retail census. The streams are written by
///     <see cref="ArenaRmdWordEncoder" />, the game's own encoder ported statement for statement, never by the
///     decoder the probe walks with.
///     <para>
///         The probe tolerates bytes after the last packet, because 7 of the 66 retail compressed chunks carry
///         2 to 458 of them; and it does NOT claim the raw form (a zero word and exactly 24,576 bytes), because
///         that is every zero-led file of that size. <c>ArenaRmdFile.Parse</c> accepts both, so the pair of
///         tests below pins the gap between "the reader reads it" and "the probe claims it" on purpose.
///     </para>
/// </summary>
public sealed class ArenaLevelPreviewRmdProbeTests
{
    /// <summary>Three layers of a plausible chunk: a floor id with a run of walls and some literal variety.</summary>
    private static ushort[] Words()
    {
        var words = new ushort[ArenaLevelPreview.RmdWordCount];
        for (var i = 0; i < ArenaRmdFile.VoxelsPerLayer; i++)
        {
            words[i] = 0x0100;
            words[ArenaRmdFile.VoxelsPerLayer + i] = (ushort)(i % 7 == 0 ? 0x1111 : 0);
            words[2 * ArenaRmdFile.VoxelsPerLayer + i] = (ushort)(i % 97 == 0 ? 0x0080 : 0);
        }

        return words;
    }

    private static byte[] Encoded()
    {
        return ArenaRmdWordEncoder.Encode(Words());
    }

    [Fact]
    public void Constants_MatchTheChunkGeometry()
    {
        Assert.Equal(12288, ArenaLevelPreview.RmdWordCount);
        Assert.Equal(ArenaRmdFile.UncompressedFileLength / 2, ArenaLevelPreview.RmdWordCount);
    }

    [Fact]
    public void AnEncodedChunkIsClaimed_AndTheReaderAgrees()
    {
        var bytes = Encoded();

        Assert.Equal(ArenaLevelPreview.RmdWordCount, BinaryPrimitives.ReadUInt16LittleEndian(bytes));
        Assert.True(ArenaLevelPreview.IsCompressedRmd(bytes));

        var chunk = ArenaRmdFile.Parse(bytes, "SYNTH.RMD");
        Assert.True(chunk.WasCompressed);
        ushort[] layers = [.. chunk.Floor, .. chunk.Map1, .. chunk.Map2];
        Assert.Equal(Words(), layers);
    }

    [Fact]
    public void TrailingBytesAfterTheLastPacketAreTolerated_AsSevenRetailChunksNeed()
    {
        byte[] bytes = [.. Encoded(), 0xAB, 0xCD, 0xEF];

        Assert.True(ArenaLevelPreview.IsCompressedRmd(bytes));
    }

    [Fact]
    public void AnyOtherCountWordIsRefused_OnTheWordAlone()
    {
        var bytes = Encoded();
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, ArenaLevelPreview.RmdWordCount - 1);

        Assert.False(ArenaLevelPreview.IsCompressedRmd(bytes));
    }

    [Fact]
    public void AStreamThatDoesNotLandOnTheCountIsRefused()
    {
        // A zero packet header makes no progress; a truncated stream never reaches the count; a stream whose
        // last packet overruns it is refused too.
        var zero = Encoded();
        zero[2] = 0;
        zero[3] = 0;
        Assert.False(ArenaLevelPreview.IsCompressedRmd(zero));

        var truncated = Encoded()[..^16];
        Assert.False(ArenaLevelPreview.IsCompressedRmd(truncated));

        byte[] overrun = [0x00, 0x30, 0x01, 0x80, 0x11, 0x00];
        Assert.False(ArenaLevelPreview.IsCompressedRmd(overrun));

        Assert.False(ArenaLevelPreview.IsCompressedRmd([0x00, 0x30]));
        Assert.False(ArenaLevelPreview.IsCompressedRmd([]));
    }

    [Fact]
    public void TheRawFormIsNotClaimed_ThoughTheReaderReadsIt()
    {
        var raw = new byte[ArenaRmdFile.UncompressedFileLength];
        raw[2] = 0x11;

        Assert.False(ArenaRmdFile.Parse(raw, "WILD001.RMD").WasCompressed);
        Assert.False(ArenaLevelPreview.IsCompressedRmd(raw));
    }

    [Fact]
    public void AMapHeaderIsNotAChunk()
    {
        Assert.False(ArenaLevelPreview.IsCompressedRmd("MHDR\0\0\0\0"u8));
        Assert.True(ArenaLevelPreview.IsMif("MHDR\0\0\0\0"u8));
    }
}
