using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Sprite;

namespace BethesdaMultitool.Tests.Core.Media.Sprite;

/// <summary>
///     The synthetic Fallout FRM the playback tests share: two distinct direction runs of three frames each (d0 at
///     offset 0, d1 after it, d2 to d5 sharing d0's artwork), frames (w, h, xOff, yOff) = (2, 2, 0, 0), (4, 2, 1, 0)
///     and (2, 4, 0, -1) in each run, every pixel index 7, and a frames-per-second word the caller chooses.
/// </summary>
internal static class SpriteAnimationFixtures
{
    /// <summary>The name every test gives the fixture.</summary>
    internal const string FrmName = "SOMEART.FRM";

    private static readonly (int Width, int Height, int X, int Y)[] RunFrames =
    [
        (2, 2, 0, 0),
        (4, 2, 1, 0),
        (2, 4, 0, -1)
    ];

    /// <summary>The FRM, with <paramref name="framesPerSecond" /> at +4 (u16, big-endian).</summary>
    /// <param name="framesPerSecond">The stored rate word.</param>
    /// <returns>The file's bytes.</returns>
    internal static byte[] Frm(int framesPerSecond)
    {
        var run = new List<byte>();
        foreach (var (width, height, x, y) in RunFrames)
        {
            var frame = new byte[FalloutFrmFile.FrameHeaderLength + width * height];
            BinaryPrimitives.WriteUInt16BigEndian(frame, (ushort)width);
            BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(2), (ushort)height);
            BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(4), (uint)(width * height));
            BinaryPrimitives.WriteInt16BigEndian(frame.AsSpan(8), (short)x);
            BinaryPrimitives.WriteInt16BigEndian(frame.AsSpan(10), (short)y);
            Array.Fill(frame, (byte)7, FalloutFrmFile.FrameHeaderLength, width * height);
            run.AddRange(frame);
        }

        var header = new byte[FalloutFrmFile.HeaderLength];
        BinaryPrimitives.WriteUInt32BigEndian(header, FalloutFrmFile.RetailVersion);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4), (ushort)framesPerSecond);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(8), (ushort)RunFrames.Length);
        // d0 = 0 and d2..d5 = 0 share the first run; d1 points past it.
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(FalloutFrmFile.DirectionOffsetsPosition + 4),
            (uint)run.Count);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(FalloutFrmFile.FrameAreaSizePosition),
            (uint)(2 * run.Count));
        byte[] runBytes = [.. run];
        return [.. header, .. runBytes, .. runBytes];
    }

    /// <summary>
    ///     A two-record Daggerfall TEXTURE.nnn: each record one pixel, two uncompressed frames, and its frame period at
    ///     descriptor +0x16 (+22): <paramref name="firstPeriod" /> and <paramref name="secondPeriod" />. Layout: header
    ///     26 bytes, record headers at 26 and 46, descriptors at 66 and 116 (28 bytes, data offset 28), each record's
    ///     data a two-entry frame table (8, 15) and two frames of (cx 1, cy 1, skip 0, literal 1, pixel).
    /// </summary>
    /// <param name="firstPeriod">Record 0's stored period.</param>
    /// <param name="secondPeriod">Record 1's stored period.</param>
    /// <returns>The file's bytes.</returns>
    internal static byte[] Texture(int firstPeriod, int secondPeriod)
    {
        const int descriptorLength = 28;
        const int dataLength = 22;
        var file = new byte[26 + 2 * 20 + 2 * (descriptorLength + dataLength)];
        BinaryPrimitives.WriteInt16LittleEndian(file, 2);
        int[] periods = [firstPeriod, secondPeriod];
        for (var record = 0; record < 2; record++)
        {
            var descriptor = 66 + record * (descriptorLength + dataLength);
            BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(26 + record * 20 + 2), descriptor);
            var d = file.AsSpan(descriptor);
            BinaryPrimitives.WriteInt16LittleEndian(d[4..], 1);
            BinaryPrimitives.WriteInt16LittleEndian(d[6..], 1);
            BinaryPrimitives.WriteInt32LittleEndian(d[10..], descriptorLength + dataLength);
            BinaryPrimitives.WriteInt32LittleEndian(d[14..], descriptorLength);
            BinaryPrimitives.WriteUInt16LittleEndian(d[20..], 2);
            BinaryPrimitives.WriteUInt16LittleEndian(d[22..], (ushort)periods[record]);
            var data = d[descriptorLength..];
            BinaryPrimitives.WriteInt32LittleEndian(data, 8);
            BinaryPrimitives.WriteInt32LittleEndian(data[4..], 15);
            for (var frame = 0; frame < 2; frame++)
            {
                var at = data[(8 + frame * 7)..];
                BinaryPrimitives.WriteInt16LittleEndian(at, 1);
                BinaryPrimitives.WriteInt16LittleEndian(at[2..], 1);
                at[5] = 1;
                at[6] = (byte)(5 + frame);
            }
        }

        return file;
    }

    /// <summary>The name the TEXTURE fixture is given (not one of the three retail sets the reader refuses).</summary>
    internal const string TextureName = "TEXTURE.150";

    /// <summary>
    ///     A Battlespire BSI holding two images, each 1 x 1 with two raw frames, with BHDR +0x10 (the frame period)
    ///     <paramref name="firstPeriod" /> and <paramref name="secondPeriod" />.
    /// </summary>
    /// <param name="firstPeriod">Image 0's stored period.</param>
    /// <param name="secondPeriod">Image 1's stored period.</param>
    /// <returns>The file's bytes.</returns>
    internal static byte[] Bsi(int firstPeriod, int secondPeriod)
    {
        var colorMap = new byte[Palette.RgbByteCount];
        byte[] file =
        [
            .. Chunk("BHDR", BsiHeader(firstPeriod)),
            .. Chunk("CMAP", colorMap),
            .. Chunk("DATA", [3, 4]),
            .. Chunk("BHDR", BsiHeader(secondPeriod)),
            .. Chunk("CMAP", colorMap),
            .. Chunk("DATA", [5, 6]),
            .. Chunk("END ", [])
        ];
        return file;
    }

    /// <summary>
    ///     A Redguard TEXBSI holding two animated images (IFHD, BHDR, CMAP, DATA, END), each 1 x 1 with two frames,
    ///     whose BHDR +16 words differ (71 and 114, the retail flat periods): the word no note ties to RG.EXE's period.
    /// </summary>
    /// <returns>The file's bytes.</returns>
    internal static byte[] TexBsi() => [.. TexBsiImage("A", 71), .. TexBsiImage("B", 114), .. new byte[9]];

    /// <summary>The name the TEXBSI fixture is given.</summary>
    internal const string TexBsiName = "TEXBSI.150";

    private static byte[] TexBsiImage(string name, int wordAt16)
    {
        var header = new byte[26];
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(6), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(14), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(16), (ushort)wordAt16);
        byte[] data = [8, 0, 0, 0, 9, 0, 0, 0, 1, 2];
        byte[] body =
        [
            .. Chunk("IFHD", new byte[44]),
            .. Chunk("BHDR", header),
            .. Chunk("CMAP", new byte[Palette.RgbByteCount]),
            .. Chunk("DATA", data),
            .. Chunk("END ", [])
        ];
        var head = new byte[9 + 4];
        Encoding.ASCII.GetBytes(name).CopyTo(head, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(head.AsSpan(9), (uint)body.Length);
        return [.. head, .. body];
    }

    private static byte[] BsiHeader(int period)
    {
        var header = new byte[26];
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(4), 1);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(6), 1);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(14), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(16), (ushort)period);
        return header;
    }

    /// <summary>A chunk: a 4-character tag, a BIG-endian u32 length, the payload (BSI and TEXBSI alike).</summary>
    private static byte[] Chunk(string tag, byte[] payload)
    {
        var header = new byte[8];
        Encoding.ASCII.GetBytes(tag).CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)payload.Length);
        return [.. header, .. payload];
    }

    /// <summary>A 768-byte COLOR.PAL (all black), enough for the decode to resolve its palette.</summary>
    /// <returns>The palette's bytes.</returns>
    internal static byte[] ColorPal() => new byte[Palette.RgbByteCount];

    /// <summary>The fixture decoded through the browser's route, its palette found by name.</summary>
    /// <param name="framesPerSecond">The stored rate word.</param>
    /// <returns>The decode.</returns>
    internal static SpriteRenderPipeline.DecodedFrames Decode(int framesPerSecond) =>
        SpriteRenderPipeline.DecodeBytes(Frm(framesPerSecond), FrmName,
            name => name.Equals(FalloutPalette.FileName, StringComparison.OrdinalIgnoreCase) ? ColorPal() : null);
}
