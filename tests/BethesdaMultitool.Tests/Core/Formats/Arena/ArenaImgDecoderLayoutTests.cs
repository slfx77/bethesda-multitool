using BethesdaMultitool.Core.Formats.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     <see cref="ArenaImgDecoder.ReadLayout" /> reads every form exactly as <see cref="ArenaImgDecoder.Decode" /> lays it
///     out (the dispatch order, the sizes and the image count) without decoding, and refuses what Decode refuses before it
///     decodes. Each case is checked against Decode itself, so a layout that drifts from the decoder fails here.
/// </summary>
public class ArenaImgDecoderLayoutTests
{
    // The form travels as its name: ArenaImgForm is internal, and a public theory cannot take it.
    public static TheoryData<string, byte[], string, int, int, int> Files => new()
    {
        { "WALL.IMG", new byte[4096], "RawWall", 64, 64, 1 },
        { "TWO.SET", new byte[8192], "SetTiles", 64, 64, 2 },
        { "TBS2.SET", new byte[8191], "SetTiles", 64, 64, 2 },
        { "TOWN.IMG", new byte[90], "HeaderlessTable", 9, 10, 1 },
        { "DZTTAV.IMG", new byte[32 * 34], "HeaderlessTable", 64, 64, 1 },
        { "HEAD.IMG", Headered(3, 2, 0x0000, 6, 6), "Headered", 3, 2, 1 }
    };

    [Theory]
    [MemberData(nameof(Files))]
    public void ReadLayout_AgreesWithDecode(string name, byte[] file, string form, int width, int height, int images)
    {
        var layout = ArenaImgDecoder.ReadLayout(file, name);
        var decoded = ArenaImgDecoder.Decode(file, name);

        Assert.Equal(form, layout.Form.ToString());
        Assert.Equal(width, layout.Width);
        Assert.Equal(height, layout.Height);
        Assert.Equal(images, layout.ImageCount);
        Assert.Equal(images, decoded.Images.Count);
        Assert.All(decoded.Images, image =>
        {
            Assert.Equal(width, image.Width);
            Assert.Equal(height, image.Height);
        });
        Assert.Null(layout.PaletteOffset);
    }

    [Fact]
    public void ReadLayout_FindsTheEmbeddedPaletteDecodeReads()
    {
        var file = Headered(1, 1, 0x0100, 1, 1 + 768);

        var layout = ArenaImgDecoder.ReadLayout(file, "PAL.IMG");

        Assert.Equal(12 + 1, layout.PaletteOffset);
        Assert.NotNull(ArenaImgDecoder.Decode(file, "PAL.IMG").EmbeddedPalette);
    }

    [Theory]
    [InlineData(0x0000, 2)]
    [InlineData(0x0005, 4)]
    public void ReadLayout_RefusesWhatDecodeRefuses(int flags, int dataBytes)
    {
        // Uncompressed 2x2 needs four pixel bytes (two given); 0x05 is no compression type.
        var file = Headered(2, 2, flags, 4, dataBytes);

        Assert.Throws<InvalidDataException>(() => ArenaImgDecoder.ReadLayout(file, "BAD.IMG"));
        Assert.Throws<InvalidDataException>(() => ArenaImgDecoder.Decode(file, "BAD.IMG"));
    }

    private static byte[] Headered(int width, int height, int flags, int dataLength, int dataBytes)
    {
        var file = new byte[12 + dataBytes];
        file[4] = (byte)width;
        file[6] = (byte)height;
        file[8] = (byte)(flags & 0xFF);
        file[9] = (byte)(flags >> 8);
        file[10] = (byte)dataLength;
        return file;
    }
}
