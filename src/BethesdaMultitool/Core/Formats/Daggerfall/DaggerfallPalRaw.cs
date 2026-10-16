using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     ARENA2\PAL.RAW, the palette FALL.EXE loads at start (0x4FEC7) and sets to the VGA DAC (0x4FF2E, 0x12D851): 768 bytes
///     of 6-bit VGA components, no header. It is the palette the town automap draws through (the automap sets none, and no
///     DAC writer is reachable from it on a non-fatal path; the DAC state at entry is INFERRED), where BMT's usual Daggerfall
///     image palette is ART_PAL.COL, close but not equal (up to 3 apart a channel at the automap's colors).
/// </summary>
/// <remarks>
///     Components are promoted as every BMT palette is, <c>(v &lt;&lt; 2) | (v &gt;&gt; 4)</c>
///     (<see cref="Palette.FromVga6Bit" />); a file of another length, or holding a component above 63, is refused. ⚠ During
///     play the game rewrites entries 1 to 31 (the sky, NIGHTSKY.COL by night) and 255, so PAL.RAW holds only their initial
///     values. Retail (Steam): 768 bytes, maximum component 63.
/// </remarks>
internal static class DaggerfallPalRaw
{
    /// <summary>The file's name in ARENA2.</summary>
    public const string FileName = "PAL.RAW";

    /// <summary>The file's one length: 256 entries of three components.</summary>
    public const int Length = Palette.RgbByteCount;

    private const byte MaximumComponent = 0x3F;

    /// <summary>Reads PAL.RAW (see the type remarks).</summary>
    /// <param name="file">The file.</param>
    /// <param name="name">The file's name, for messages.</param>
    /// <returns>The palette, every entry opaque.</returns>
    /// <exception cref="InvalidDataException">The file is not 768 bytes, or a component exceeds 63.</exception>
    public static Palette Parse(ReadOnlySpan<byte> file, string name = FileName)
    {
        if (file.Length != Length)
        {
            throw new InvalidDataException($"{name} is {file.Length} bytes; a 6-bit VGA palette is {Length}.");
        }

        var index = file.IndexOfAnyInRange((byte)(MaximumComponent + 1), byte.MaxValue);
        if (index >= 0)
        {
            throw new InvalidDataException(
                $"{name} holds {file[index]} at component {index}: not a 6-bit VGA palette.");
        }

        return Palette.FromVga6Bit(file);
    }
}
