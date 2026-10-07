using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     The bounded VID decode a poster uses: <see cref="DaggerfallVidFile.DecodeFrame" /> replays the same block
///     walk as <see cref="DaggerfallVidFile.EnumerateFrames" /> and stops at the requested frame.
/// </summary>
public sealed class DaggerfallVidDecodeFrameTests
{
    /// <summary>
    ///     Full, incremental and row-offset frames, interleaved audio, and a palette block between frames 2 and 3,
    ///     so the canvas persistence, both run rules and a mid-stream palette change are all on the path.
    /// </summary>
    private static byte[] Movie()
    {
        // A second palette whose index i is the 6-bit grey 63 - i/4, the reverse of the header's.
        var palette = new byte[1 + DaggerfallVidFile.PaletteLength];
        palette[0] = 2;
        for (var index = 0; index < 256; index++)
        {
            var grey = (byte)(63 - index / 4);
            palette[1 + index * 3] = grey;
            palette[2 + index * 3] = grey;
            palette[3 + index * 3] = grey;
        }

        return DaggerfallVidFileTests.Movie(5, 4, 2,
            DaggerfallVidFileTests.AudioStart(10, 20),
            DaggerfallVidFileTests.FullFrame(5, 0x84, 0x08, 0x84, 0x10),
            DaggerfallVidFileTests.IncrementalFrame(6, 0x82, 0x02, 0x20, 0x24, 0x00),
            DaggerfallVidFileTests.AudioMore(30),
            DaggerfallVidFileTests.RowFrame(7, 1, 0x01, 0x40, 0x00),
            palette,
            DaggerfallVidFileTests.IncrementalFrame(8, 0x01, 0x80, 0x00),
            DaggerfallVidFileTests.FullFrame(9, 0x88, 0x30),
            DaggerfallVidFileTests.EndOfFile);
    }

    /// <summary>Every frame decoded alone equals the same frame of the full enumeration: pixels, palette, block and delay.</summary>
    [Fact]
    public void EachFrameEqualsTheFullEnumerationBitForBit()
    {
        var vid = DaggerfallVidFile.Parse(Movie(), "ANIM9999.VID");
        var all = vid.EnumerateFrames().ToList();

        Assert.Equal(5, vid.FrameCount);
        Assert.Equal(5, all.Count);
        for (var index = 0; index < all.Count; index++)
        {
            var alone = vid.DecodeFrame(index);
            Assert.Equal(all[index].Index, alone.Index);
            Assert.Equal(all[index].BlockType, alone.BlockType);
            Assert.Equal(all[index].Delay, alone.Delay);
            Assert.Equal(all[index].Bitmap.Indices, alone.Bitmap.Indices);
            Assert.Equal(all[index].Palette.Rgba.ToArray(), alone.Palette.Rgba.ToArray());
        }

        // The palette block between frames 2 and 3 really applies: frame 3 is drawn through the reversed greys.
        Assert.NotEqual(all[2].Palette.Rgba.ToArray(), all[3].Palette.Rgba.ToArray());
    }

    /// <summary>
    ///     The decode stops at the requested frame. The movie's bytes are retained, so corrupting the block that
    ///     follows frame 1 after parsing breaks the full enumeration while frame 1 still decodes, unchanged.
    /// </summary>
    [Fact]
    public void DecodeStopsAtTheRequestedFrame()
    {
        var bytes = Movie();
        var vid = DaggerfallVidFile.Parse(bytes, "ANIM9999.VID");
        var before = vid.DecodeFrame(1).Bitmap.Indices;

        // The audio block after frame 1 begins with its type byte 125; 99 is no block type the stream knows.
        var position = FindAudioMore(bytes);
        bytes[position] = 99;

        Assert.Throws<InvalidDataException>(() => vid.EnumerateFrames().ToList());
        Assert.Equal(before, vid.DecodeFrame(1).Bitmap.Indices);
        Assert.Throws<InvalidDataException>(() => vid.DecodeFrame(2));
    }

    /// <summary>Frames outside <c>[0, FrameCount)</c> are caller errors.</summary>
    [Fact]
    public void FramesOutsideTheMovieAreRejected()
    {
        var vid = DaggerfallVidFile.Parse(Movie(), "ANIM9999.VID");

        Assert.Throws<ArgumentOutOfRangeException>(() => vid.DecodeFrame(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => vid.DecodeFrame(vid.FrameCount));
    }

    /// <summary>Locates the one incremental audio block (type 125, two samples-length bytes, then sample 30).</summary>
    private static int FindAudioMore(byte[] bytes)
    {
        for (var index = DaggerfallVidFile.HeaderLength + 1 + DaggerfallVidFile.PaletteLength; index + 3 < bytes.Length; index++)
        {
            if (bytes[index] == 125 && bytes[index + 1] == 1 && bytes[index + 2] == 0 && bytes[index + 3] == 30)
            {
                return index;
            }
        }

        throw new InvalidOperationException("The fixture's incremental audio block is missing.");
    }
}
