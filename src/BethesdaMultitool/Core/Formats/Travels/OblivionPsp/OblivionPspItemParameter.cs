using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The <c>NAME, n</c> text of an Oblivion PSP objective of type 4 (the string at Objective +0x04): an item name and a
///     count.
/// </summary>
/// <remarks>
///     Read (the program reading of the 2006-11-21, 2007-1-31 and 2007-4-27 boot files, rule 16, Read by both): a type 4
///     objective compares its message's payload with the item index of the name and needs the player to hold at least the
///     count, which is read after the first space that follows the comma. The split here is the text's: the name is
///     everything before the first comma; the count is the run of decimal digits that starts right after the first space
///     following that comma. Measured: every type 4 objective of the retail packs holds such a text (<c>QST_SIGRING, 7</c>,
///     <c>ARROW, 5</c>). Whether the game accepts a sign, a second space or text after the digits is not read here.
/// </remarks>
/// <param name="Name">The text before the first comma.</param>
/// <param name="Count">The decimal count.</param>
internal readonly record struct OblivionPspItemParameter(string Name, int Count)
{
    /// <summary>Splits a <c>NAME, n</c> text.</summary>
    /// <param name="text">The stored text.</param>
    /// <param name="value">The name and count, or default.</param>
    /// <returns>
    ///     False when the text has no comma, no space after the comma, no decimal digit right after that space, or a count
    ///     past <see cref="int.MaxValue" />.
    /// </returns>
    public static bool TryParse(string text, out OblivionPspItemParameter value)
    {
        ArgumentNullException.ThrowIfNull(text);
        value = default;
        var comma = text.IndexOf(',', StringComparison.Ordinal);
        if (comma < 0)
        {
            return false;
        }

        var space = text.IndexOf(' ', comma + 1);
        if (space < 0)
        {
            return false;
        }

        var digitsStart = space + 1;
        var digitsEnd = digitsStart;
        while (digitsEnd < text.Length && text[digitsEnd] is >= '0' and <= '9')
        {
            digitsEnd++;
        }

        if (digitsEnd == digitsStart
            || !int.TryParse(text.AsSpan(digitsStart, digitsEnd - digitsStart), NumberStyles.None,
                CultureInfo.InvariantCulture, out var count))
        {
            return false;
        }

        value = new OblivionPspItemParameter(text[..comma], count);
        return true;
    }
}
