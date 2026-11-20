using System.Globalization;

namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     Ordinal numbers for display (DIALOGUE-STORY-ORDER B.2): English's suffixes (1st, 2nd, 3rd, 4th; 11th, 12th and
///     13th; 21st, 22nd, 23rd), and for another culture no ordinal rule: the plain number in that culture.
/// </summary>
internal static class Ordinals
{
    /// <summary>
    ///     The English ordinal of <paramref name="number" />: "1st", "2nd", "3rd", "4th", "11th", "112th".
    /// </summary>
    internal static string En(int number)
    {
        var lastTwo = Math.Abs(number) % 100;
        var suffix = (lastTwo is >= 11 and <= 13 ? 0 : lastTwo % 10) switch
        {
            1 => "st",
            2 => "nd",
            3 => "rd",
            _ => "th"
        };
        return number.ToString(CultureInfo.InvariantCulture) + suffix;
    }

    /// <summary>Whether <paramref name="culture" /> has an ordinal rule here (English only).</summary>
    internal static bool HasRule(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return string.Equals(culture.TwoLetterISOLanguageName, "en", StringComparison.Ordinal);
    }
}
