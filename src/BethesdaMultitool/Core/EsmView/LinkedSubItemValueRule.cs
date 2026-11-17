using System.Globalization;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     How a linked row draws its value and its label (ours). In the record panel a list item whose name is a link
///     keeps its value when the value says something the link does not: a Morrowind inventory count, a faction rank, a
///     condition line, a DIAL's response text. A value that only repeats the link text, or that is only the link
///     target's own FormID, is not drawn: the link already opens that record. In the Dialogue tab's detail rows a
///     linked row with no value draws its label as the link.
/// </summary>
internal static class LinkedSubItemValueRule
{
    /// <summary>
    ///     True when <paramref name="value" /> is not empty or white space, is not the link text again, and is not the
    ///     linked record's own FormID in the panel's notation ("0x" and eight uppercase hex digits); each comparison
    ///     ignores case (ordinal) and surrounding white space. A value that is only a word of the link text, or that
    ///     holds the FormID beside more text, is still shown.
    /// </summary>
    internal static bool ShowsValue(string? linkText, string? value, uint linkedFormId)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (string.Equals(trimmed, linkText?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var ownId = string.Create(CultureInfo.InvariantCulture, $"0x{linkedFormId:X8}");
        return !string.Equals(trimmed, ownId, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     True when a Dialogue-tab detail row has a link (a FormID above zero) and no value (null, empty or white
    ///     space): its label is then drawn as the link, in the label's place, and the value column stays empty.
    /// </summary>
    internal static bool LabelIsLink(string? value, uint? linkFormId)
    {
        return linkFormId is > 0 && string.IsNullOrWhiteSpace(value);
    }
}
