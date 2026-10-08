using System.Globalization;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The seed and .MIF name of a dungeon location (1194:3B0C, which builds a dungeon's location
///     record). Locals 32 and 33 of each province are the main-quest dungeons; their names are the
///     sixteen numeric .MIF files the game ships.
/// </summary>
internal static class ArenaDungeonSeed
{
    /// <summary>The first dungeon local (the staff-piece dungeon; 33 holds the map to it).</summary>
    public const int FirstDungeonLocal = 32;

    /// <summary>Digits the name keeps (1194:3B77 <c>mov byte [di + 8], 0</c>).</summary>
    public const int NameDigits = 8;

    /// <summary>
    ///     1194:3B5B..1194:3B66: <c>eax = (y &lt;&lt; 16) | x</c> from the record's +0x26/+0x28 words, the
    ///     province added to the LOW BYTE only (<c>add al, [di + 0x24]</c>, the carry dropped), rotated
    ///     left by 5, inverted. The record keeps it at +0x34.
    /// </summary>
    public static uint Seed(int x, int y, int province)
    {
        var value = ((uint)(ushort)y << 16) | (ushort)x;
        value = (value & 0xFFFFFF00u) | ((value + (uint)province) & 0xFFu);
        return ~BitOperations.RotateLeft(value, 5);
    }

    /// <summary>
    ///     The dungeon's .MIF (1194:3B6D..1194:3B7E): the seed in decimal (0000:75B0), cut to its first
    ///     eight digits (all of them when it has fewer), then the extension the executable stores
    ///     after the template formats (<see cref="ArenaGenerationTables.DungeonNameExtension" />).
    /// </summary>
    public static string MifName(uint seed, string extension)
    {
        ArgumentNullException.ThrowIfNull(extension);
        var digits = seed.ToString(CultureInfo.InvariantCulture);
        return (digits.Length > NameDigits ? digits[..NameDigits] : digits) + extension;
    }
}
