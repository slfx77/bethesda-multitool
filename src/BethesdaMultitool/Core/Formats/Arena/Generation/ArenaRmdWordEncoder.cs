namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The word RLE encoder Arena writes its city-quarter .RMD files with (ACD.EXE v1.07 2294:0D03;
///     A.EXE v1.06 211A:0C3F, v1.04 2138:0A46). The output is a u16 word count, then packets of a
///     signed u16: positive n is n literal words, negative n is one word repeated n times. It is
///     what <see cref="BethesdaMultitool.Core.Compression.RleCodec.DecompressWords" /> reads.
///     <para>
///         Ported statement for statement, quirks included, because the files must match the game's
///         byte for byte:
///     </para>
///     <list type="bullet">
///         <item>
///             A run starts in repeat mode when the next word equals the current one (2294:0D2F);
///             that look-ahead reads one word past the end of the input on the last word, and the
///             game's input buffer is followed by its output buffer, whose first word is the word
///             count, so the word compared there is the count.
///         </item>
///         <item>
///             A literal run that meets two equal words ends INCLUDING the first of them, and the
///             repeat run starts at the second (2294:0D75..2294:0D8E).
///         </item>
///         <item>
///             The final packet uses the run's mode and the last value held in BX (2294:0D93..2294:0DB6).
///         </item>
///     </list>
/// </summary>
internal static class ArenaRmdWordEncoder
{
    /// <summary>The largest input a signed 16-bit packet can count.</summary>
    public const int MaxWords = 0x7FFF;

    private const int Literal = 1;
    private const int Repeat = 2;

    /// <summary>Encodes words to the .RMD byte stream (count word first).</summary>
    public static byte[] Encode(ReadOnlySpan<ushort> words)
    {
        if (words.Length is 0 or > MaxWords)
        {
            throw new ArgumentOutOfRangeException(nameof(words), words.Length, "The encoder takes 1 to 32,767 words.");
        }

        var count = words.Length;

        // The input as the routine sees it: the words, then the output's first word (the count).
        var input = new ushort[count + 1];
        words.CopyTo(input);
        input[count] = (ushort)count;

        var output = new List<ushort>(count + 2) { (ushort)count };
        var position = 0;
        var mode = Repeat;
        var literalStart = 0;
        ushort current = 0;
        ushort previous = 0;
        int run;

        while (true)
        {
            run = 1;                                       // 2294:0D22
            if (position >= count)                         // 2294:0D25
            {
                break;
            }

            mode = Repeat;                                 // 2294:0D29
            current = input[position++];                   // 2294:0D2E lodsw
            if (input[position] != current)                // 2294:0D2F
            {
                literalStart = position - 1;
                mode = Literal;
            }

            var finished = false;
            while (true)
            {
                if (position >= count)                     // 2294:0DC5 stc
                {
                    finished = true;
                    break;
                }

                previous = current;                        // 2294:0DC9 mov bx, ax
                current = input[position++];
                if (current == previous)                   // 2294:0D46
                {
                    if (mode == Repeat)
                    {
                        run++;
                        continue;
                    }

                    EmitLiteral(output, input, literalStart, run);
                    position--;                            // 2294:0D8E
                    break;
                }

                if (mode == Literal)
                {
                    run++;
                    continue;
                }

                EmitRepeat(output, run, previous);
                position--;                                // 2294:0D67
                break;
            }

            if (finished)
            {
                break;
            }
        }

        if (mode != Repeat)                                // 2294:0D93
        {
            EmitLiteral(output, input, literalStart, run);
        }
        else
        {
            EmitRepeat(output, run, previous);
        }

        var bytes = new byte[output.Count * 2];
        for (var i = 0; i < output.Count; i++)
        {
            bytes[i * 2] = (byte)output[i];
            bytes[i * 2 + 1] = (byte)(output[i] >> 8);
        }

        return bytes;
    }

    private static void EmitLiteral(List<ushort> output, ushort[] input, int start, int run)
    {
        output.Add((ushort)run);
        for (var i = 0; i < run; i++)
        {
            output.Add(input[start + i]);
        }
    }

    private static void EmitRepeat(List<ushort> output, int run, ushort value)
    {
        output.Add((ushort)-run);
        output.Add(value);
    }
}
