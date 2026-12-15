namespace BethesdaMultitool.Tests.Core.Formats.Mpeg2;

/// <summary>
///     Builds MPEG-2 video elementary streams bit by bit from ISO/IEC 13818-2: 16 x 16 intra pictures of one flat color
///     each, whose decoded planes are known by arithmetic. A block holds only its DC coefficient, coded as the
///     difference from a predictor that starts at 128, so at 8-bit DC precision the stated Y, Cb and Cr ARE the decoded
///     samples.
/// </summary>
internal static class Mpeg2MediaFixture
{
    internal const int Width = 16;
    internal const int Height = 16;

    /// <summary>Zero bytes after the last end code, as the retail files carry.</summary>
    internal const int PaddingBytes = 37;

    /// <summary>Table B-12: the code of a luma DC difference's bit count.</summary>
    private static readonly string[] LumaSizeCodes = ["100", "00", "01", "101", "110", "1110", "11110", "111110"];

    /// <summary>Table B-13: the code of a chroma DC difference's bit count.</summary>
    private static readonly string[] ChromaSizeCodes = ["00", "01", "10", "110", "1110", "11110", "111110", "1111110"];

    /// <summary>
    ///     The colors of <see cref="Standard" />, as Y, Cb and Cr: three in its first sequence, two in its second.
    /// </summary>
    internal static IReadOnlyList<(int Y, int Cb, int Cr)> Colors { get; } =
        [(81, 90, 240), (145, 54, 34), (41, 240, 110), (235, 128, 128), (16, 128, 128)];

    /// <summary>
    ///     Two complete sequences of three and two pictures at 30000/1001 frames a second and 4:3, then padding.
    /// </summary>
    internal static byte[] Standard() =>
    [
        .. Sequence(), .. Group(), .. Picture(0, Colors[0]), .. Picture(1, Colors[1]), .. Picture(2, Colors[2]),
        .. End(),
        .. Sequence(), .. Group(), .. Picture(0, Colors[3]), .. Picture(1, Colors[4]), .. End(),
        .. new byte[PaddingBytes]
    ];

    /// <summary>A sequence header and its extension.</summary>
    /// <param name="width">The 14-bit picture width.</param>
    /// <param name="aspect">The aspect code.</param>
    /// <param name="rate">The frame rate code.</param>
    /// <param name="chroma">The chroma format: 1 for 4:2:0.</param>
    /// <param name="matrices">Whether both quantizer matrices are stored.</param>
    /// <param name="rateNumeratorLessOne">The extension's frame_rate_extension_n.</param>
    /// <param name="rateDenominatorLessOne">The extension's frame_rate_extension_d.</param>
    internal static byte[] Sequence(int width = Width, int aspect = 2, int rate = 4, int chroma = 1,
        bool matrices = false, int rateNumeratorLessOne = 0, int rateDenominatorLessOne = 0)
    {
        var header = new BitText();
        header.Add(width & 0xFFF, 12).Add(Height, 12).Add(aspect, 4).Add(rate, 4).Add(1000, 18).Add(1, 1).Add(20, 10)
            .Add(0, 1);
        for (var matrix = 0; matrix < 2; matrix++)
        {
            header.Add(matrices ? 1 : 0, 1);
            for (var entry = 0; matrices && entry < 64; entry++)
            {
                header.Add(16, 8);
            }
        }

        var extension = new BitText();
        extension.Add(1, 4).Add(0x48, 8).Add(0, 1).Add(chroma, 2).Add(width >> 12, 2).Add(0, 2).Add(0, 12).Add(1, 1)
            .Add(0, 8).Add(0, 1).Add(rateNumeratorLessOne, 2).Add(rateDenominatorLessOne, 5);
        return [.. StartCode(0xB3), .. header.ToBytes(), .. StartCode(0xB5), .. extension.ToBytes()];
    }

    /// <summary>A group of pictures header at time code zero.</summary>
    internal static byte[] Group(bool closed = true)
    {
        var header = new BitText().Add(0, 12).Add(1, 1).Add(0, 12).Add(closed ? 1 : 0, 1).Add(0, 1);
        return [.. StartCode(0xB8), .. header.ToBytes()];
    }

    /// <summary>
    ///     An intra picture of one color: its header, its coding extension and its one slice of one macroblock.
    /// </summary>
    /// <param name="temporalReference">The picture's place in its group.</param>
    /// <param name="color">The decoded Y, Cb and Cr of every sample.</param>
    /// <param name="structure">The picture structure: 3 for a whole frame.</param>
    /// <param name="repeatFirstField">The repeat_first_field flag.</param>
    internal static byte[] Picture(int temporalReference, (int Y, int Cb, int Cr) color, int structure = 3,
        bool repeatFirstField = false)
    {
        var header = new BitText().Add(temporalReference, 10).Add(1, 3).Add(0xFFFF, 16).Add(0, 1);

        // f_codes unused, 8-bit DC, the structure, then: top first 0, frame prediction and frame DCT 1, concealment 0,
        // q scale 0, intra VLC 0, alternate scan 0, repeat first field, chroma 4:2:0 type 1, progressive 1, composite
        // 0.
        var coding = new BitText().Add(8, 4).Add(0xFFFF, 16).Add(0, 2).Add(structure, 2).Add(0b010000, 6)
            .Add(repeatFirstField ? 1 : 0, 1).Add(1, 1).Add(1, 1).Add(0, 1);

        // Quantizer scale 1, no extra slice data, macroblock address increment 1, macroblock type intra.
        var slice = new BitText().Add(1, 5).Add(0, 1).Add(1, 1).Add(1, 1);
        AddBlock(slice, LumaSizeCodes, color.Y - 128);
        for (var block = 1; block < 4; block++)
        {
            AddBlock(slice, LumaSizeCodes, 0);
        }

        AddBlock(slice, ChromaSizeCodes, color.Cb - 128);
        AddBlock(slice, ChromaSizeCodes, color.Cr - 128);
        return
        [
            .. StartCode(0x00), .. header.ToBytes(), .. StartCode(0xB5), .. coding.ToBytes(), .. StartCode(0x01),
            .. slice.ToBytes()
        ];
    }

    /// <summary>A sequence end code.</summary>
    internal static byte[] End() => StartCode(0xB7);

    private static byte[] StartCode(byte code) => [0, 0, 1, code];

    /// <summary>A block of one DC difference and the end-of-block code.</summary>
    private static void AddBlock(BitText bits, string[] sizeCodes, int difference)
    {
        var size = 0;
        while (Math.Abs(difference) >> size != 0)
        {
            size++;
        }

        bits.Add(sizeCodes[size]);
        if (size > 0)
        {
            bits.Add(difference > 0 ? difference : difference + (1 << size) - 1, size);
        }

        bits.Add("10");
    }

    /// <summary>Bits in writing order, padded with zeros to whole bytes.</summary>
    private sealed class BitText
    {
        private readonly List<bool> _bits = [];

        internal BitText Add(int value, int count)
        {
            for (var bit = count - 1; bit >= 0; bit--)
            {
                _bits.Add(((value >> bit) & 1) != 0);
            }

            return this;
        }

        internal void Add(string code) => _bits.AddRange(code.Select(static bit => bit == '1'));

        internal byte[] ToBytes()
        {
            var bytes = new byte[(_bits.Count + 7) / 8];
            for (var bit = 0; bit < _bits.Count; bit++)
            {
                bytes[bit / 8] |= (byte)(_bits[bit] ? 0x80 >> (bit % 8) : 0);
            }

            return bytes;
        }
    }
}
