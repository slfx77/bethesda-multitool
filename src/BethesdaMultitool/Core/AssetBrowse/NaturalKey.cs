using System.Text;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     A text folded once into a key whose ordinal order is <see cref="NaturalStringComparer.OrdinalIgnoreCase" />'s
///     order up to that comparer's final tie-breaks: two keys that differ compare ordinally exactly as the comparer
///     compares their texts, and texts with equal keys are the ones the comparer orders by its tie-breaks alone (the
///     total length, then an ordinal comparison ignoring case), which the caller then asks the comparer for.
///     <para>
///         The comparer walks both texts: two ASCII digit runs compare by their length without leading zeros, then by
///         their digits, and the walk goes on; any other pair of characters compares by their upper-case invariant
///         forms; the text that runs out first comes first. The key writes each non-digit character as its upper-case
///         invariant form, and each digit run as a token: <c>'0'</c>, one character holding the run's length without
///         leading zeros plus one, then those digits. A token meets a token at the same place in two keys, so the
///         length then the digits decide, as in the comparer. A token meets a character only where the comparer meets
///         a digit and a non-digit: no non-digit's upper-case form is an ASCII digit, so <c>'0'</c> against that
///         character gives the same sign as any digit against it. A key that runs out first is a prefix of the other
///         and sorts first, as the comparer's shorter walk does.
///     </para>
/// </summary>
internal static class NaturalKey
{
    /// <summary>The first character of a digit run's token: an ASCII digit, so it meets others as a digit.</summary>
    private const char DigitRun = '0';

    /// <summary>The natural key of a text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>Its key.</returns>
    internal static string Of(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var key = new StringBuilder(text.Length + 4);
        var index = 0;
        while (index < text.Length)
        {
            if (!char.IsAsciiDigit(text[index]))
            {
                key.Append(char.ToUpperInvariant(text[index]));
                index++;
                continue;
            }

            var start = index;
            while (index < text.Length && char.IsAsciiDigit(text[index]))
            {
                index++;
            }

            var digits = text.AsSpan(start, index - start).TrimStart('0');
            key.Append(DigitRun);
            key.Append((char)(digits.Length + 1));
            key.Append(digits);
        }

        return key.ToString();
    }
}
