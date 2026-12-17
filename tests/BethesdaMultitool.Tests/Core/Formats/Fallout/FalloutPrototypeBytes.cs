using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Fallout;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout;

/// <summary>Fallout prototypes built from numbers: the 24-byte header, then each family's fields, big-endian.</summary>
internal static class FalloutPrototypeBytes
{
    /// <summary>An item: its kind's numbers start one byte off the four-byte grid, behind the sound code.</summary>
    /// <param name="line">Its line in the list, from 1.</param>
    /// <param name="kind">Its kind, 0 to 6.</param>
    /// <param name="extended">The extended flags.</param>
    /// <param name="common">Size, weight, cost and inventory art.</param>
    /// <param name="sound">The sound code.</param>
    /// <param name="details">The kind's numbers.</param>
    /// <param name="last">A weapon's own sound code.</param>
    /// <returns>The prototype.</returns>
    public static FalloutProFile Item(
        int line, int kind, uint extended, int[] common, byte sound, int[] details, byte? last = null)
    {
        ArgumentNullException.ThrowIfNull(common);
        ArgumentNullException.ThrowIfNull(details);
        List<byte> bytes =
        [
            .. Numbers(line, line * 100, 0, 0, 0, 0, unchecked((int)extended), -1, kind, 1), .. Numbers(common), sound,
            .. Numbers(details)
        ];
        if (last is { } code)
        {
            bytes.Add(code);
        }

        return FalloutProFile.Parse(bytes.ToArray(), "ITEM.PRO");
    }

    /// <summary>A critter.</summary>
    /// <param name="line">Its line in the list, from 1.</param>
    /// <param name="numbers">Its 95 numbers from the head art on, or 96 with a damage type.</param>
    /// <returns>The prototype.</returns>
    public static FalloutProFile Critter(int line, params int[] numbers)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        byte[] bytes = [.. Numbers(0x01000000 | line, line * 100, 0x01000000, 0, 0, 0, 0, -1), .. Numbers(numbers)];
        return FalloutProFile.Parse(bytes, "CRITTER.PRO");
    }

    /// <summary>Numbers as a prototype stores them.</summary>
    /// <param name="values">The numbers.</param>
    /// <returns>Their bytes.</returns>
    public static byte[] Numbers(params int[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var bytes = new byte[values.Length * sizeof(int)];
        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(i * sizeof(int)), values[i]);
        }

        return bytes;
    }
}
