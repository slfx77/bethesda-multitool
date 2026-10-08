using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     A Battlespire <c>HTBL</c> chunk read the way GAME.EXE's 3D renderer reads it: <see cref="Rows" /> light rows of
///     <see cref="RowWords" /> little-endian x555 colours (red in bits 10-14, green 5-9, blue 0-4).
///     <para>
///         ⚑ Measured over all 2,517 retail images that carry an HTBL (GAME.EXE reverse engineering and an independent
///         verification, 2026-10-08; docs/formats/battlespire-bsi-lighting-20261008.md): every chunk is 8,192 bytes;
///         row 31 equals the image's <c>HICL</c> words shifted right one bit on 2,517 of 2,517 (row 30: 3, the all-zero
///         palettes); row <c>r</c> channel <c>c</c> is <c>floor(H_c x (r + 1) / 32)</c> with <c>H = HICL &gt;&gt; 1</c> on
///         every sample (the near miss <c>floor(c x r / 31)</c> holds on 6 whole images).
///     </para>
///     <para>
///         ⚑ Read and emulated: the renderer draws texel <c>t</c> at light <c>L</c> as the u16 at
///         <c>HTBL + 256 x (L &gt;&gt; 9) + t</c>, <c>L</c> in 1/512-row units clamped to <c>0..0x3F00</c>
///         (<see cref="RowForLight" />), from the entry's last HTBL chunk. Every retail texel is even (0 odd values in
///         130,605,835 pixels), so texel <c>t</c> reads word <c>t / 2</c> of its row (<see cref="ColorOfTexel" />).
///     </para>
///     <para>
///         ⛔ The same 8,192 bytes read as "16 tables of 256 colours" are a near miss: each such table is rows
///         <c>2T</c> and <c>2T + 1</c> side by side, and it rises in luminance as well, so monotonicity cannot tell the
///         two readings apart. Only the HICL identity and the renderer's own indexing do.
///     </para>
/// </summary>
internal sealed class BsiLightRamp
{
    /// <summary>Light rows: 32, row <c>L &gt;&gt; 9</c> for a light <c>L</c> in <c>0..0x3F00</c>.</summary>
    public const int Rows = 32;

    /// <summary>x555 words per row: 128, one per even texel.</summary>
    public const int RowWords = 128;

    /// <summary>Bytes in an HTBL chunk: 32 rows x 128 words x 2 = 8,192, the length of every retail one.</summary>
    public const int Length = Rows * RowWords * 2;

    /// <summary>The light cap GAME.EXE sets in video mode 0x10 (0x72BDB): 0x3F00, which selects row 31.</summary>
    public const int MaximumLight = 0x3F00;

    private const int LightPerRowShift = 9;

    private readonly ushort[] _words;

    private BsiLightRamp(ushort[] words)
    {
        _words = words;
    }

    /// <summary>Reads an <c>HTBL</c> payload, or returns null when it is not <see cref="Length" /> bytes.</summary>
    public static BsiLightRamp? TryRead(ReadOnlySpan<byte> table)
    {
        if (table.Length != Length)
        {
            return null;
        }

        var words = new ushort[Rows * RowWords];
        for (var i = 0; i < words.Length; i++)
        {
            words[i] = BinaryPrimitives.ReadUInt16LittleEndian(table[(i * 2)..]);
        }

        return new BsiLightRamp(words);
    }

    /// <summary>
    ///     The row GAME.EXE draws at light <paramref name="light" /> (1/512-row units): the light clamped to
    ///     <c>0..0x3F00</c>, shifted right 9. Retail level ambients 1,024 / 3,500 / 4,000 / 31,000 give rows 2 / 6 / 7 / 31.
    /// </summary>
    public static int RowForLight(int light)
    {
        return Math.Clamp(light, 0, MaximumLight) >> LightPerRowShift;
    }

    /// <summary>One row's 128 x555 words.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row" /> is outside 0..31.</exception>
    public ReadOnlySpan<ushort> Row(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Rows);
        return _words.AsSpan(row * RowWords, RowWords);
    }

    /// <summary>The x555 word at <paramref name="slot" /> of <paramref name="row" />.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside 0..31 or the slot outside 0..127.</exception>
    public ushort Word(int row, int slot)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slot, RowWords);
        return Row(row)[slot];
    }

    /// <summary>
    ///     The x555 colour GAME.EXE draws for texel <paramref name="texel" /> at <paramref name="row" />: word
    ///     <c>texel / 2</c> of the row.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside 0..31 or the texel outside 0..255.</exception>
    /// <exception cref="ArgumentException">
    ///     The texel is odd. No retail texel is (0 of 130,605,835 pixels); the engine would read the high byte of one
    ///     word and the low byte of the next, which no retail image exercises, so it is refused rather than guessed.
    /// </exception>
    public ushort ColorOfTexel(int row, int texel)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(texel);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(texel, byte.MaxValue);
        if ((texel & 1) != 0)
        {
            throw new ArgumentException(
                $"Texel {texel} is odd; every retail Battlespire texel is even, and an odd one would straddle two words.",
                nameof(texel));
        }

        return Word(row, texel >> 1);
    }
}
