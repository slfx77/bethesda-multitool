using BethesdaMultitool.Core.Media.Sprite;
using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.Media.Sprite;

/// <summary>
///     The synthetic Daggerfall TEXTURE sets and ART_PAL.COL the index-0 tests share, written by
///     <see cref="XnGineTestTextureBuilder" /> (which shares no code with BMT's reader). The palette's entry 0 is
///     (7, 8, 9), entry 1 the near-black (1, 1, 1), and entry i otherwise (i, 10, 10): every index has its own RGB, so
///     a see-through texel that kept its palette entry's RGB is told apart from one zeroed.
/// </summary>
internal static class SpriteIndexZeroFixtures
{
    /// <summary>The palette's file name, which the TEXTURE route asks for.</summary>
    internal const string PaletteName = "ART_PAL.COL";

    /// <summary>The 2 x 2 record's indices, row-major: 0, 1 (the near-black), 2, 0.</summary>
    private static readonly byte[] FourTexels = [0, 1, 2, 0];

    /// <summary>A two-frame 2 x 1 record: frame 0 holds 0 then 3, frame 1 holds 3 then 0.</summary>
    private static readonly byte[] FirstFrame = [0, 3];

    private static readonly byte[] SecondFrame = [3, 0];

    /// <summary>A one-texel record of index 0.</summary>
    private static readonly byte[] ZeroTexel = [0];

    /// <summary>The 776-byte ART_PAL.COL described above.</summary>
    /// <returns>The file's bytes.</returns>
    internal static byte[] ArtPal() => XnGineTestTextureBuilder.ColFile(XnGineTestTextureBuilder.Rgb768(Entry));

    /// <summary>A set of one single-frame 2 x 2 record holding <see cref="FourTexels" />.</summary>
    /// <returns>The file's bytes.</returns>
    internal static byte[] FourTexelSet() =>
        XnGineTestTextureBuilder.TextureFile("Synthetic",
            new XnGineTestTextureBuilder.TextureRecord(2, 2, [FourTexels])).Bytes;

    /// <summary>A set of one record of two frames, each holding one index 0 (in turn at x 0 and x 1).</summary>
    /// <returns>The file's bytes.</returns>
    internal static byte[] TwoFrameSet() =>
        XnGineTestTextureBuilder.TextureFile("Synthetic",
            new XnGineTestTextureBuilder.TextureRecord(2, 1, [FirstFrame, SecondFrame])).Bytes;

    /// <summary>A set of 25 one-texel records of index 0 (records 0 to 24), like the sign set 53's first 25.</summary>
    /// <returns>The file's bytes.</returns>
    internal static byte[] SignSet()
    {
        var records = new XnGineTestTextureBuilder.TextureRecord[25];
        for (var i = 0; i < records.Length; i++)
        {
            records[i] = new XnGineTestTextureBuilder.TextureRecord(1, 1, [ZeroTexel]);
        }

        return XnGineTestTextureBuilder.TextureFile("Signs", records).Bytes;
    }

    /// <summary>
    ///     A set of 25 records of index 0 whose record 0 has TWO one-texel frames: frame f is record f - 1 from frame 1
    ///     on, so frame 22 is record 21 and frame 21 is record 20.
    /// </summary>
    /// <returns>The file's bytes.</returns>
    internal static byte[] SignSetWithTwoFrameRecord()
    {
        var records = new XnGineTestTextureBuilder.TextureRecord[25];
        records[0] = new XnGineTestTextureBuilder.TextureRecord(1, 1, [ZeroTexel, ZeroTexel]);
        for (var i = 1; i < records.Length; i++)
        {
            records[i] = new XnGineTestTextureBuilder.TextureRecord(1, 1, [ZeroTexel]);
        }

        return XnGineTestTextureBuilder.TextureFile("Signs", records).Bytes;
    }

    /// <summary>A set decoded through the browser's route, its palette found by name.</summary>
    /// <param name="bytes">The set's bytes.</param>
    /// <param name="name">The set's file name.</param>
    /// <param name="sourceGame">The game the source was recognised as.</param>
    /// <returns>The decode.</returns>
    internal static SpriteRenderPipeline.DecodedFrames Decode(byte[] bytes, string name,
        ClassicSpriteGame sourceGame = ClassicSpriteGame.Daggerfall) =>
        SpriteRenderPipeline.DecodeBytes(bytes, name,
            file => file.Equals(PaletteName, StringComparison.OrdinalIgnoreCase) ? ArtPal() : null,
            sourceGame: sourceGame);

    private static (byte R, byte G, byte B) Entry(int index)
    {
        if (index == 0)
        {
            return (7, 8, 9);
        }

        if (index == 1)
        {
            return (1, 1, 1);
        }

        return ((byte)index, 10, 10);
    }
}
