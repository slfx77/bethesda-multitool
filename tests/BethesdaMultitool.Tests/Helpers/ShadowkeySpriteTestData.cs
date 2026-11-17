using System.Buffers.Binary;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Synthetic <c>global.spr</c> bytes written from the literal little-endian layout: a sprite blob is u16 width, u16
///     height, 256 u16 palette entries (0x0RGB), then per row from the top u16 x0, u16 x1 and x1 - x0 palette indices, or
///     0xFFFF 0xFFFF for an empty row; the pack is one u32 size per slot, then the blobs in slot order (a size of 0 is an
///     empty slot). No production writer produces any byte (the private writers of ShadowkeyPackTests are the model).
/// </summary>
internal static class ShadowkeySpriteTestData
{
    /// <summary>The entries of a sprite's palette.</summary>
    public const int PaletteEntries = 256;

    /// <summary>The word that fills a palette after its last used entry.</summary>
    public const ushort PaletteFiller = 0xCCCC;

    /// <summary>The word both span bounds carry on an empty row.</summary>
    public const ushort EmptyRowMarker = 0xFFFF;

    /// <summary>The slots of <see cref="EffectPack" />.</summary>
    public const int EffectPackSlots = 12;

    /// <summary>A palette whose entry n is 0x0100 + n for its first 16 entries (no entry is the 0x0F0F key).</summary>
    private static readonly ushort[] PlainPalette =
    [
        0x0100, 0x0101, 0x0102, 0x0103, 0x0104, 0x0105, 0x0106, 0x0107,
        0x0108, 0x0109, 0x010A, 0x010B, 0x010C, 0x010D, 0x010E, 0x010F
    ];

    /// <summary>One sprite blob (see the type remarks).</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height, which should equal the number of rows.</param>
    /// <param name="palette">The leading palette entries; the rest is <see cref="PaletteFiller" />.</param>
    /// <param name="rows">Each row's span and indices; (0xFFFF, 0xFFFF, []) for an empty row.</param>
    /// <returns>The blob.</returns>
    public static byte[] Sprite(int width, int height, ushort[] palette, (int X0, int X1, byte[] Indices)[] rows)
    {
        var bytes = new List<byte>();
        var word = new byte[2];
        void U16(int value)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(word, (ushort)value);
            bytes.AddRange(word);
        }

        U16(width);
        U16(height);
        for (var i = 0; i < PaletteEntries; i++)
        {
            U16(i < palette.Length ? palette[i] : PaletteFiller);
        }

        foreach (var (x0, x1, indices) in rows)
        {
            U16(x0);
            U16(x1);
            bytes.AddRange(indices);
        }

        return [.. bytes];
    }

    /// <summary>A sprite whose every row spans its whole width, every pixel index (column mod 16).</summary>
    /// <param name="width">The width, 1 or more.</param>
    /// <param name="height">The height.</param>
    /// <returns>The blob.</returns>
    public static byte[] Filled(int width, int height)
    {
        var rows = new (int X0, int X1, byte[] Indices)[height];
        for (var y = 0; y < height; y++)
        {
            var indices = new byte[width];
            for (var x = 0; x < width; x++)
            {
                indices[x] = (byte)(x % 16);
            }

            rows[y] = (0, width, indices);
        }

        return Sprite(width, height, PlainPalette, rows);
    }

    /// <summary>A pack: one u32 size per blob, then the blobs (an empty blob is an empty slot).</summary>
    /// <param name="blobs">The blobs in slot order.</param>
    /// <returns>The pack's bytes.</returns>
    public static byte[] Pack(params byte[][] blobs)
    {
        var bytes = new List<byte>();
        var word = new byte[4];
        foreach (var blob in blobs)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(word, (uint)blob.Length);
            bytes.AddRange(word);
        }

        foreach (var blob in blobs)
        {
            bytes.AddRange(blob);
        }

        return [.. bytes];
    }

    /// <summary>
    ///     The pack of the effect tests: 12 slots, slot 3 a 16 x 64 sprite (the size of retail's effect frames), slot 7 an
    ///     8 x 8 sprite, slot 5 empty, every other slot a 4 x 4 sprite.
    /// </summary>
    /// <returns>The pack's bytes.</returns>
    public static byte[] EffectPack()
    {
        var blobs = new byte[EffectPackSlots][];
        for (var slot = 0; slot < EffectPackSlots; slot++)
        {
            blobs[slot] = slot switch
            {
                3 => Filled(16, 64),
                5 => [],
                7 => Filled(8, 8),
                _ => Filled(4, 4)
            };
        }

        return Pack(blobs);
    }
}
