using BethesdaMultitool.Core.Compression;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     The word RLE encoder (2294:0D03): exact byte vectors traced by hand through the routine, a
///     round trip through the decoder every .RMD reader uses, and the routine's look-ahead quirk.
/// </summary>
public sealed class ArenaRmdWordEncoderTests
{
    private static byte[] Words(params ushort[] words)
    {
        var bytes = new byte[words.Length * 2];
        for (var i = 0; i < words.Length; i++)
        {
            bytes[i * 2] = (byte)words[i];
            bytes[i * 2 + 1] = (byte)(words[i] >> 8);
        }

        return bytes;
    }

    [Fact]
    public void Encode_RunThenLiteralThenTheSplitPair()
    {
        // 5 5 5 7 8 9 9 (7 words): a run of three 5s (-3, 5); a literal that meets 9 9 ends WITH
        // the first 9 (3: 7 8 9); the second 9 starts a run whose look-ahead reads the count word 7,
        // not 9, so it closes as a one-word literal (1: 9).
        Assert.Equal(
            Words(7, 0xFFFD, 5, 3, 7, 8, 9, 1, 9),
            ArenaRmdWordEncoder.Encode([5, 5, 5, 7, 8, 9, 9]));
    }

    [Fact]
    public void Encode_LiteralsAndRunsInterleave()
    {
        // 1 2 2 2 3 3 4 5: literal (1 2), run (2 2), run (3 3), literal (4 5).
        Assert.Equal(
            Words(8, 2, 1, 2, 0xFFFE, 2, 0xFFFE, 3, 2, 4, 5),
            ArenaRmdWordEncoder.Encode([1, 2, 2, 2, 3, 3, 4, 5]));
    }

    [Fact]
    public void Encode_LastWordEqualToTheCount_ReusesTheStaleRunValue()
    {
        // 1 1 3: the run (-2, 1) ends at 3; the restart's look-ahead reads the count word, 3, so the
        // final word is taken as a run and closed with the value still in BX, 1. The game's output
        // decodes to 1 1 1; a corrected encoder would end with (1, 3).
        Assert.Equal(Words(3, 0xFFFE, 1, 0xFFFF, 1), ArenaRmdWordEncoder.Encode([1, 1, 3]));
    }

    [Fact]
    public void Encode_RoundTripsThroughTheRmdDecoder()
    {
        var words = new ushort[3 * 64 * 64];
        for (var i = 0; i < words.Length; i++)
        {
            if (i % 7 < 3)
            {
                words[i] = 0x3030;
            }
            else if (i % 5 == 0)
            {
                words[i] = 0;
            }
            else
            {
                words[i] = (ushort)(i * 31 % 4096);
            }
        }

        var encoded = ArenaRmdWordEncoder.Encode(words);
        var decoded = RleCodec.DecompressWords(encoded.AsSpan(2), words.Length);

        Assert.Equal(words.Length, encoded[0] | (encoded[1] << 8));
        Assert.Equal(Words(words), decoded);
    }

    [Fact]
    public void Encode_EmptyInput_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ArenaRmdWordEncoder.Encode([]));
    }
}
