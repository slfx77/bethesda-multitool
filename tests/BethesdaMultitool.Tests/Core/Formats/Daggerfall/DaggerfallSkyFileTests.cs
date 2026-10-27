using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Vectors for <see cref="DaggerfallSkyFile" />. The layout is fixed with no header, so the
///     tests pin the offsets: 32 COL-shaped palettes from 0, frames from 549,120, and the
///     frame-to-palette pairing that drives the time-of-day shading.
/// </summary>
public class DaggerfallSkyFileTests
{
    private static byte[] BuildSky()
    {
        var file = new byte[DaggerfallSkyFile.FileLength];

        // Each palette block is a COL: u32 length 776, u32 magic 0xB123, 768 RGB bytes.
        for (var p = 0; p < DaggerfallSkyFile.PaletteCount; p++)
        {
            var at = p * Palette.ColFileLength;
            file[at] = 0x08;
            file[at + 1] = 0x03;
            file[at + 4] = 0x23;
            file[at + 5] = 0xB1;

            // Entry 1's red channel carries the palette index, so pairing is observable.
            file[at + 8 + 3] = (byte)(100 + p);
        }

        // Frame i's first pixel carries its frame index.
        for (var f = 0; f < DaggerfallSkyFile.FrameCount; f++)
        {
            file[DaggerfallSkyFile.ImageDataOffset + f * DaggerfallSkyFile.FrameWidth * DaggerfallSkyFile.FrameHeight] =
                (byte)f;
        }

        return file;
    }

    [Fact]
    public void FileLength_MatchesTheRetailSize()
    {
        Assert.Equal(7_758_080, DaggerfallSkyFile.FileLength);
        Assert.Equal(549_120, DaggerfallSkyFile.ImageDataOffset);
    }

    [Fact]
    public void Parse_ReadsThirtyTwoPalettesFromTheStart()
    {
        var sky = DaggerfallSkyFile.Parse(BuildSky(), "SKY00.DAT");

        Assert.Equal(32, sky.Palettes.Count);
        Assert.Equal(100, sky.Palettes[0].GetEntry(1).R);
        Assert.Equal(131, sky.Palettes[31].GetEntry(1).R);
    }

    [Fact]
    public void Parse_ReadsSixtyFourFramesAtTheImageOffset()
    {
        var sky = DaggerfallSkyFile.Parse(BuildSky(), "SKY00.DAT");

        Assert.Equal(64, sky.Frames.Count);
        Assert.All(sky.Frames, f =>
        {
            Assert.Equal(512, f.Width);
            Assert.Equal(220, f.Height);
        });
        Assert.Equal(0, sky.Frames[0].Indices[0]);
        Assert.Equal(63, sky.Frames[63].Indices[0]);
    }

    [Fact]
    public void GetFrame_AddressesWestThenEast()
    {
        var sky = DaggerfallSkyFile.Parse(BuildSky(), "SKY00.DAT");

        Assert.Equal(5, sky.GetFrame(0, 5).Indices[0]);
        Assert.Equal(32 + 5, sky.GetFrame(1, 5).Indices[0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => sky.GetFrame(2, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => sky.GetFrame(0, 32));
    }

    [Fact]
    public void PaletteFor_PairsBothHalvesWithTheSameTimeOfDayPalette()
    {
        var sky = DaggerfallSkyFile.Parse(BuildSky(), "SKY00.DAT");

        // Frame 7 (west) and frame 39 (east) are the same step and share palette 7.
        Assert.Equal(107, sky.PaletteFor(7).GetEntry(1).R);
        Assert.Equal(107, sky.PaletteFor(39).GetEntry(1).R);
        Assert.Throws<ArgumentOutOfRangeException>(() => sky.PaletteFor(64));
    }

    [Fact]
    public void Parse_WrongLength_Throws()
    {
        Assert.Throws<InvalidDataException>(() => DaggerfallSkyFile.Parse(new byte[1000], "SKY00.DAT"));
    }

    [Theory]
    [InlineData("SKY00.DAT", true)]
    [InlineData("sky31.dat", true)]
    [InlineData("SKYPAL.DAT", false)] // a palette pair beside the sets, not a set
    [InlineData("SKY.DAT", false)]
    [InlineData("SKY000.DAT", false)]
    public void IsSkyFileName_RequiresExactlyTwoDigits(string name, bool expected)
    {
        Assert.Equal(expected, DaggerfallSkyFile.IsSkyFileName(name));
    }

    /// <summary>
    ///     The four regions FALL.EXE's loader seeks for a time step (0xB + 0x308 f, 0x6100 + 0x4000 f, 0x86100 + 0x1B800 f,
    ///     0x3F6100 + 0x1B800 f): the layout's offsets as constants (24,832 = 0x6100, 549,120 = 0x86100, 4,153,600 =
    ///     0x3F6100), and the sum of their lengths, 32 x 776 + 32 x 16,384 + 64 x 112,640, the retail length.
    /// </summary>
    [Fact]
    public void Layout_IsTheLoadersSeeks()
    {
        Assert.Equal(0x6100, DaggerfallSkyFile.HazeTableOffset);
        Assert.Equal(16_384, DaggerfallSkyFile.HazeTableLength);
        Assert.Equal(0x86100, DaggerfallSkyFile.ImageDataOffset);
        Assert.Equal(0x3F6100, DaggerfallSkyFile.SecondImageOffset);
        Assert.Equal(0x1B800, DaggerfallSkyFile.FrameLength);
        Assert.Equal(DaggerfallSkyFile.ImageDataOffset,
            DaggerfallSkyFile.HazeTableOffset + DaggerfallSkyFile.PaletteCount * DaggerfallSkyFile.HazeTableLength);
        Assert.Equal(DaggerfallSkyFile.SecondImageOffset,
            DaggerfallSkyFile.ImageDataOffset + DaggerfallSkyFile.FramesPerHalf * DaggerfallSkyFile.FrameLength);
    }

    /// <summary>
    ///     ⚑ Step 5 reads the palette record at 3,880, the haze table at 106,752, image A at 1,112,320 and image B at
    ///     4,716,800, on a file whose every byte encodes its own offset (offset mod 251; each palette record's header
    ///     overwritten so the COL reader accepts it). ⛔ Near misses: a region read one table off (step 4 or 6) returns
    ///     another region's encoded offsets (776, 16,384 and 112,640 are none of them a multiple of 251), and so does image
    ///     B read at image A's offset. Image B equals <see cref="DaggerfallSkyFile.Parse" />'s frame step + 32 and image A
    ///     its frame step: one decode of the bytes.
    /// </summary>
    [Fact]
    public void ReadFrame_ReadsFallExesFourRegions()
    {
        var file = OffsetEncodedSky();
        using var stream = new MemoryStream(file, false);

        var frame = DaggerfallSkyFile.ReadFrame(stream, 5, "SKY07.DAT");

        Assert.Equal(("SKY07.DAT", 5), (frame.Name, frame.Step));
        Assert.Equal((byte)((3_880 + 8 + 3) % 251), frame.Palette.GetEntry(1).R);
        Assert.Equal((byte)((3_880 + 8 + 3 * 255 + 2) % 251), frame.Palette.GetEntry(255).B);
        AssertEncodes(106_752, frame.HazeTable.Span);
        AssertEncodes(1_112_320, frame.ImageA.Span);
        AssertEncodes(4_716_800, frame.ImageB.Span);
        Assert.Equal((byte)(1_112_320 % 251), frame.ImageA.Span[0]);
        Assert.NotEqual((byte)((1_112_320 - DaggerfallSkyFile.FrameLength) % 251), frame.ImageA.Span[0]);
        Assert.NotEqual((byte)((106_752 - DaggerfallSkyFile.HazeTableLength) % 251), frame.HazeTable.Span[0]);
        Assert.NotEqual((byte)((3_880 + 776 + 8 + 3) % 251), frame.Palette.GetEntry(1).R);
        Assert.NotEqual(frame.ImageA.Span[0], frame.ImageB.Span[0]);
        Assert.Equal((byte)(106_752 % 251), frame.SteepIndex);
        Assert.Equal((byte)((1_112_320 + 213 * 512 + 2) % 251), frame.FillIndex);

        var parsed = DaggerfallSkyFile.Parse(file, "SKY07.DAT");
        Assert.Equal(parsed.Frames[5].Indices, frame.ImageA.ToArray());
        Assert.Equal(parsed.Frames[37].Indices, frame.ImageB.ToArray());
        Assert.Equal(parsed.GetFrame(1, 5).Indices, frame.ImageB.ToArray());
    }

    /// <summary>
    ///     The reader refuses what FALL.EXE's file does not hold: a set one byte short or long, a step outside 0 to 31, a
    ///     stream that cannot seek; a palette record whose header is not a COL's is refused by the COL reader.
    /// </summary>
    [Fact]
    public void ReadFrame_RefusesWhatIsNotASet()
    {
        var file = OffsetEncodedSky();
        using var shorter = new MemoryStream(file[..^1], false);
        using var longer = new MemoryStream([.. file, 0], false);
        using var whole = new MemoryStream(file, false);
        using var unseekable = new UnseekableStream(file);

        var tooShort = Assert.Throws<InvalidDataException>(() => DaggerfallSkyFile.ReadFrame(shorter, 0, "SKY00.DAT"));
        Assert.Contains("7758079", tooShort.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => DaggerfallSkyFile.ReadFrame(longer, 0, "SKY00.DAT"));
        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallSkyFile.ReadFrame(whole, 32, "SKY00.DAT"));
        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallSkyFile.ReadFrame(whole, -1, "SKY00.DAT"));
        Assert.Throws<ArgumentException>(() => DaggerfallSkyFile.ReadFrame(unseekable, 0, "SKY00.DAT"));
        file[776 * 3 + 4] = 0;
        Assert.Throws<InvalidDataException>(() => DaggerfallSkyFile.ReadFrame(whole, 3, "SKY00.DAT"));
        Assert.Equal(2, DaggerfallSkyFile.ReadFrame(whole, 2, "SKY00.DAT").Step);
    }

    /// <summary>A sky set whose byte at offset o is o mod 251, each palette record's 8-byte header a COL's.</summary>
    private static byte[] OffsetEncodedSky()
    {
        var file = new byte[DaggerfallSkyFile.FileLength];
        for (var offset = 0; offset < file.Length; offset++)
        {
            file[offset] = (byte)(offset % 251);
        }

        for (var p = 0; p < DaggerfallSkyFile.PaletteCount; p++)
        {
            var at = p * Palette.ColFileLength;
            file[at] = 0x08;
            file[at + 1] = 0x03;
            file[at + 2] = 0;
            file[at + 3] = 0;
            file[at + 4] = 0x23;
            file[at + 5] = 0xB1;
            file[at + 6] = 0;
            file[at + 7] = 0;
        }

        return file;
    }

    /// <summary>Every byte of a region equals its offset in the file mod 251.</summary>
    private static void AssertEncodes(int offset, ReadOnlySpan<byte> region)
    {
        for (var k = 0; k < region.Length; k++)
        {
            if (region[k] != (byte)((offset + k) % 251))
            {
                Assert.Fail($"byte {k} of the region at {offset} encodes another offset");
            }
        }
    }

    /// <summary>A readable stream that cannot seek.</summary>
    private sealed class UnseekableStream(byte[] bytes) : MemoryStream(bytes, false)
    {
        public override bool CanSeek => false;
    }
}