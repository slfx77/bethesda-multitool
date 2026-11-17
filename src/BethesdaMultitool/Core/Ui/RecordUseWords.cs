using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Ui;

/// <summary>What a browser tree row's count column counts: the noun of its accessible count words.</summary>
internal enum TreeCountNoun
{
    /// <summary>Records under a category or a record type (the Records tab).</summary>
    Records,

    /// <summary>Topics under a quest, a speaker or a speaker's topic kind (the Dialogue tab).</summary>
    Topics,

    /// <summary>Responses of a topic (the Dialogue tab).</summary>
    Responses,

    /// <summary>Entries of a save file's list row: its statistics, global variables or visited worldspaces.</summary>
    Entries
}

/// <summary>
///     The words of a row of the two browser trees (the Records tab's record tree and the Dialogue tab's quest and
///     topic tree): the detail beside a record's name ("VES34Vault &#183; Used 32", "mudcrab_unique &#183; Placed 1"),
///     the digits of the count column, the count's words for a screen reader ("3 responses", "17 topics", "1 record")
///     and a record type row's tooltip. Every word is a resource of the display language; the numbers follow its
///     culture. The counts are the app's own: "Placed" is the number of placed references the loaded file holds for
///     the record and "Used" the number of records that name it.
/// </summary>
internal static class RecordUseWords
{
    /// <summary>
    ///     A record row's detail: <paramref name="identity" /> (its editor ID or form ID, when the row shows one), then
    ///     "Placed n" when the record is placed, then "Used n" when other records name it, joined by the detail
    ///     separator. Null when there is nothing to say.
    /// </summary>
    /// <param name="identity">The identity text beside the name, or null.</param>
    /// <param name="placed">The record's placed references in the loaded file.</param>
    /// <param name="used">The records that name it.</param>
    /// <param name="strings">The display language.</param>
    /// <returns>The detail text, or null.</returns>
    public static string? Detail(string? identity, int placed, int used, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        var detail = string.IsNullOrWhiteSpace(identity) ? null : identity.Trim();
        if (placed > 0)
        {
            detail = Join(detail, strings.Format("Tree_Detail_Placed", placed), strings);
        }

        if (used > 0)
        {
            detail = Join(detail, strings.Format("Tree_Detail_Used", used), strings);
        }

        return detail;
    }

    /// <summary>The count column's text: the number alone, grouped by the display culture ("23,693").</summary>
    /// <param name="count">The number the row counts.</param>
    /// <param name="strings">The display language.</param>
    /// <returns>The digits.</returns>
    public static string CountText(int count, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return count.ToString("N0", strings.Culture);
    }

    /// <summary>The count in words for a screen reader: "3 responses", "17 topics", "1 record".</summary>
    /// <param name="count">The number the row counts.</param>
    /// <param name="noun">What it counts.</param>
    /// <param name="strings">The display language.</param>
    /// <returns>The count's words.</returns>
    public static string CountWords(int count, TreeCountNoun noun, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return strings.Format("Tree_CountWords", CountText(count, strings), strings.GetString(NounKey(count, noun)));
    }

    /// <summary>
    ///     A record type row's tooltip: the signature of the records it holds ("Record type: DIAL"), several joined
    ///     by commas in the order given (the builder's "Tools" holds REPA, PROB and LOCK). Null when none is known.
    /// </summary>
    /// <param name="signatures">The record signatures under the row.</param>
    /// <param name="strings">The display language.</param>
    /// <returns>The tooltip text, or null.</returns>
    public static string? TypeTooltip(IReadOnlyCollection<string> signatures, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(signatures);
        ArgumentNullException.ThrowIfNull(strings);
        var known = signatures.Where(signature => !string.IsNullOrWhiteSpace(signature))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        return known.Length == 0 ? null : strings.Format("Tree_TypeTooltip", string.Join(", ", known));
    }

    private static string Join(string? first, string second, IStringCatalog strings)
    {
        return first is null ? second : strings.Format("Tree_Detail_Join", first, second);
    }

    private static string NounKey(int count, TreeCountNoun noun)
    {
        return (noun, count == 1) switch
        {
            (TreeCountNoun.Topics, true) => "Tree_Noun_Topic",
            (TreeCountNoun.Topics, false) => "Tree_Noun_Topics",
            (TreeCountNoun.Responses, true) => "Tree_Noun_Response",
            (TreeCountNoun.Responses, false) => "Tree_Noun_Responses",
            (TreeCountNoun.Entries, true) => "Tree_Noun_Entry",
            (TreeCountNoun.Entries, false) => "Tree_Noun_Entries",
            (_, true) => "Tree_Noun_Record",
            _ => "Tree_Noun_Records"
        };
    }
}
