using System.Collections.Frozen;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     The record panel's rules for a record's rows, as a person reads them (QUEST-DIALOGUE-UI P3, design section
///     4.3). They run in the GUI's adapters only (RecordDetailPropertyAdapter.Convert and the Records tab's
///     EsmBrowserTreeBuilder.BuildProperties); CLI <c>show</c>, <c>list</c> and the reports never read these rows, so
///     their output is unchanged. Every rule is ours (the panel's presentation); the words a rule shows are the
///     record's own rows' words, moved, never new names:
///     <list type="bullet">
///         <item>
///             Developer facts go to the one Advanced area: the rows labeled as in <see cref="AdvancedLabels" />, a
///             Flags row whose value is only hex, and the code half of a "names (0x0066)" Flags value (the names
///             stay where they were). A labeled fact the record states twice with the same value (a Morrowind
///             response's ids, in its Identity rows and again in its field list) is shown once.
///         </item>
///         <item>
///             A coded value shows its meaning: a row "X" holding a whole number, beside a row "X Name" (or the pair
///             in <see cref="CodedPairs" />) in the same section, takes the name row's value; the name row goes and
///             Advanced keeps X's code. A name the record's model does not know ("Unknown (5)") is no meaning: X keeps
///             its number and the name row goes.
///         </item>
///         <item>
///             A value its producer marked as coded (<see cref="EsmPropertyEntry.CodeMeaning" />: a schema enum or
///             flags, Morrowind's flags) shows its meaning; Advanced keeps the code. Nothing is read from the text.
///         </item>
///         <item>
///             A link is labeled by its target's name: a link row's stored "Name (Editor ID: X) [0x...]", "X [0x...]"
///             or "X (0x...)" (the form ID being the row's own target) shows "Name" or "X", and the stored text becomes
///             its tooltip.
///         </item>
///         <item>
///             One count per list: a count row named like a list of the same record (Morrowind's "Responses 266") is
///             folded into that list's total and goes; a list whose name carries its count ("Used By (2)", "Factions
///             (3 items)") loses it from the name and keeps it as its total; "Used By" is written "Used by"; the
///             reflection path's Statistics "Use" row goes where a "Used By" list says the same, and its "Count" row
///             where a "World Placements (N instances)" list states the same N.
///         </item>
///         <item>
///             Morrowind's "Not listed" row under a topic's responses becomes the row that opens the topic in the
///             Dialogue tab, with the topic's total (<see cref="Tes3DialogueRecordViews.NotListedLabel" />).
///         </item>
///     </list>
///     Applying the rules twice gives what applying them once gives.
/// </summary>
internal static class PanelRowRules
{
    /// <summary>The catalog key of the kind line under a record's title: "{0} &#183; {1}" (kind, editor ID).</summary>
    internal const string KindLineKey = "Records_KindLine";

    /// <summary>
    ///     The labels of developer facts, compared ignoring case: the identity rows the panel's header and Advanced
    ///     already say (form IDs, signatures), the Morrowind response chain's ids, and where the record sits in its
    ///     file. "Is Big Endian" (the reflection path) and "Byte order" (a placement's detail) are the tree's labels of
    ///     the design's "Endianness".
    /// </summary>
    internal static readonly FrozenSet<string> AdvancedLabels = new[]
    {
        "Form ID",
        "FormID",
        "Record Type",
        "Response ID",
        "Previous Response ID",
        "Next Response ID",
        "File-local FormID",
        "File offset",
        "Offset",
        "Endianness",
        "Is Big Endian",
        "Byte order"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     A code row and the row that names it where the name row is not "X Name": a projectile's "Projectile Type"
    ///     and "Type Name" (ProjectileRecord.TypeName: 1 Missile, 2 Lobber, 4 Beam, 8 Flame).
    /// </summary>
    internal static readonly (string Code, string Name)[] CodedPairs =
    [
        ("Projectile Type", "Type Name")
    ];

    private const string FlagsWord = "Flags";
    private const string NameSuffix = " Name";
    private const string UsedByStored = "Used By";
    private const string UsedByShown = "Used by";
    private const string UseLabel = "Use";
    private const string StatisticsCategory = "Statistics";
    private const string FormIdLabel = "Form ID";
    private const string UnknownPrefix = "Unknown";
    private const string EditorIdOpening = " (Editor ID: ";
    private const string IdentityCategory = "Identity";
    private const string CountLabel = "Count";
    private const string PlacementsList = "World Placements";

    /// <summary>The record's rows through the panel's rules, in their order (see the class summary).</summary>
    /// <param name="rows">A record's rows as an adapter built them.</param>
    /// <returns>New rows; the input and its entries are not changed.</returns>
    internal static List<EsmPropertyEntry> Apply(IReadOnlyList<EsmPropertyEntry> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var codedNames = CodedNameRows(rows);
        var folded = FoldedCounts(rows);
        var hasUsedBy = rows.Any(row => IsList(row) && string.Equals(BareListName(row.Name), UsedByStored,
            StringComparison.OrdinalIgnoreCase));
        var topicFormId = OwnFormId(rows);
        var placements = StatedPlacements(rows);

        var result = new List<EsmPropertyEntry>(rows.Count + 2);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (codedNames.ContainsValue(i) || folded.ScalarRows.Contains(i) ||
                (hasUsedBy && IsUseRow(row)) || IsPlacementCountRow(row, placements))
            {
                continue;
            }

            if (IsList(row))
            {
                result.Add(ListRow(row, folded.Totals));
                continue;
            }

            if (OpenInDialogueRow(row, rows, folded.Totals, topicFormId) is { } open)
            {
                result.Add(open);
                continue;
            }

            if (!row.IsAdvanced && !string.IsNullOrWhiteSpace(row.CodeMeaning) &&
                !string.IsNullOrWhiteSpace(row.CodeText))
            {
                // A value its producer marked as coded: the meaning here, the code in Advanced (no text is parsed).
                result.Add(new EsmPropertyEntry(row) { Value = row.CodeMeaning, CodeMeaning = null, CodeText = null });
                result.Add(new EsmPropertyEntry(row)
                {
                    Value = row.CodeText,
                    CodeMeaning = null,
                    CodeText = null,
                    IsAdvanced = true
                });
                continue;
            }

            if (codedNames.TryGetValue(i, out var nameRow))
            {
                AddCodedRow(result, row, rows[nameRow].Value);
                continue;
            }

            if (AdvancedLabels.Contains(row.Name.Trim()))
            {
                if (!result.Any(shown => shown.IsAdvanced && SameFact(shown, row)))
                {
                    result.Add(row.IsAdvanced ? row : new EsmPropertyEntry(row) { IsAdvanced = true });
                }

                continue;
            }

            if (IsFlagsRow(row) && AddFlagsRow(result, row))
            {
                continue;
            }

            result.Add(LinkRow(row));
        }

        return result;
    }

    /// <summary>
    ///     Two rows that state one fact: the same label (case and outer spaces ignored) and the same value.
    /// </summary>
    private static bool SameFact(EsmPropertyEntry shown, EsmPropertyEntry row)
    {
        return string.Equals(shown.Name.Trim(), row.Name.Trim(), StringComparison.OrdinalIgnoreCase) &&
               string.Equals(shown.Value, row.Value, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The kind line under a record's title: "{kind} &#183; {editor ID}", the editor ID left out when it is the
    ///     title (ignoring case and outer spaces) or empty, the kind left out when unknown; null when nothing is left.
    /// </summary>
    /// <param name="kind">The record's kind in a modder's words (RecordKindNames), or null.</param>
    /// <param name="editorId">The record's editor ID, or null.</param>
    /// <param name="title">The record's title as the panel shows it.</param>
    /// <param name="strings">The display language.</param>
    /// <returns>The line, or null.</returns>
    internal static string? KindLine(string? kind, string? editorId, string? title, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        var shownKind = string.IsNullOrWhiteSpace(kind) ? null : kind.Trim();
        var shownId = string.IsNullOrWhiteSpace(editorId) ||
                      string.Equals(editorId.Trim(), title?.Trim(), StringComparison.OrdinalIgnoreCase)
            ? null
            : editorId.Trim();
        if (shownKind is null)
        {
            return shownId;
        }

        return shownId is null ? shownKind : strings.Format(KindLineKey, shownKind, shownId);
    }

    /// <summary>
    ///     The rows the record's header already shows go to the Advanced area: an Identity row (not a list, not a
    ///     link) whose value is the title or the editor ID (ignoring case and outer spaces), so Frag Mine's "Editor ID
    ///     MineFragProjectile" and "Full Name Frag Mine" and Morrowind's "Topic latest rumors" are not repeated under
    ///     the header. The kind line shows the editor ID whenever it is not the title (KindLine), so both are shown.
    ///     A row whose value the header does not show stays (an unnamed record's "Full Name" placeholder).
    /// </summary>
    /// <param name="rows">The record's rows after <see cref="Apply" />.</param>
    /// <param name="title">The title the header shows.</param>
    /// <param name="editorId">The record's editor ID, or null.</param>
    /// <returns>New rows; the input and its entries are not changed.</returns>
    internal static List<EsmPropertyEntry> MoveHeaderFacts(IReadOnlyList<EsmPropertyEntry> rows, string? title,
        string? editorId)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var shown = new[] { title, editorId }
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .Select(text => text!.Trim())
            .ToList();
        return rows.Select(row => !row.IsAdvanced && !row.IsExpandable && row.LinkedFormId is null &&
                                  string.Equals(row.Category, IdentityCategory, StringComparison.Ordinal) &&
                                  shown.Contains(row.Value.Trim(), StringComparer.OrdinalIgnoreCase)
                ? new EsmPropertyEntry(row) { IsAdvanced = true }
                : row)
            .ToList();
    }

    /// <summary>
    ///     The text a row without a drawn link shows: a link row the panel cannot follow (the navigation index not
    ///     built yet, a master's record) keeps its stored text with the editor ID and form ID; the label by name
    ///     belongs only to a drawn link.
    /// </summary>
    internal static string UnlinkedText(EsmPropertyEntry row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.LinkTooltip ?? row.Value;
    }

    /// <summary>A list row's name without the count it carries ("Used By (2)" is "Used By"); else the name.</summary>
    internal static string BareListName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return TrySplitCount(name, out var bare, out _) ? bare : name;
    }

    private static bool IsList(EsmPropertyEntry row) => row.IsExpandable && row.SubItems is not null;

    private static bool IsUseRow(EsmPropertyEntry row) =>
        !row.IsExpandable && string.Equals(row.Name, UseLabel, StringComparison.Ordinal) &&
        string.Equals(row.Category, StatisticsCategory, StringComparison.Ordinal);

    private static bool IsFlagsRow(EsmPropertyEntry row) =>
        !row.IsExpandable && row.Name.Contains(FlagsWord, StringComparison.OrdinalIgnoreCase);

    /// <summary>A list row with its count moved out of its name into its total; "Used By" written "Used by".</summary>
    private static EsmPropertyEntry ListRow(EsmPropertyEntry row, Dictionary<string, int> totals)
    {
        var name = row.Name;
        int? total = row.TotalCount;
        if (TrySplitCount(name, out var bare, out var stated))
        {
            name = bare;
            total = stated;
        }

        if (string.Equals(name, UsedByStored, StringComparison.Ordinal))
        {
            name = UsedByShown;
        }

        if (totals.TryGetValue(row.Name.Trim(), out var folded))
        {
            total = folded;
        }

        return string.Equals(name, row.Name, StringComparison.Ordinal) && total == row.TotalCount
            ? row
            : new EsmPropertyEntry(row) { Name = name, TotalCount = total };
    }

    /// <summary>
    ///     The coded row "X" with the name row's meaning, then its code for Advanced; a name the model does not know
    ///     ("Unknown ...") leaves X as stored.
    /// </summary>
    private static void AddCodedRow(List<EsmPropertyEntry> result, EsmPropertyEntry row, string meaning)
    {
        if (string.IsNullOrWhiteSpace(meaning) ||
            meaning.TrimStart().StartsWith(UnknownPrefix, StringComparison.OrdinalIgnoreCase))
        {
            result.Add(row);
            return;
        }

        result.Add(new EsmPropertyEntry(row) { Value = meaning.Trim() });
        result.Add(new EsmPropertyEntry(row) { IsAdvanced = true });
    }

    /// <summary>
    ///     A Flags row: only hex goes to Advanced; "names (0x0066)" keeps the names here and adds the code to
    ///     Advanced under the same label. False when the value is neither (the row is left to the other rules).
    /// </summary>
    private static bool AddFlagsRow(List<EsmPropertyEntry> result, EsmPropertyEntry row)
    {
        var value = row.Value.Trim();
        if (IsHex(value))
        {
            result.Add(row.IsAdvanced ? row : new EsmPropertyEntry(row) { IsAdvanced = true });
            return true;
        }

        var open = value.LastIndexOf(" (0x", StringComparison.Ordinal);
        if (open <= 0 || !value.EndsWith(')'))
        {
            return false;
        }

        var code = value[(open + 2)..^1];
        var names = value[..open].Trim();
        if (!IsHex(code) || names.Length == 0)
        {
            return false;
        }

        result.Add(new EsmPropertyEntry(row) { Value = names });
        result.Add(new EsmPropertyEntry(row) { Value = code, IsAdvanced = true, LinkedFormId = null });
        return true;
    }

    /// <summary>A link row labeled by its target's name, the stored text its tooltip; any other row as it is.</summary>
    private static EsmPropertyEntry LinkRow(EsmPropertyEntry row)
    {
        if (row.LinkedFormId is not { } formId || formId == 0 || row.LinkTooltip is not null)
        {
            return row;
        }

        var name = LinkName(row.Value, formId);
        return name is null ? row : new EsmPropertyEntry(row) { Value = name, LinkTooltip = row.Value };
    }

    /// <summary>
    ///     The target's name in a link's stored text: the text before " (Editor ID: ...)" and before the row's own form
    ///     ID in " [0x...]" or " (0x...)". Null when the text is only the form ID or holds nothing to strip.
    /// </summary>
    private static string? LinkName(string value, uint formId)
    {
        var text = value.Trim();
        var hex = "0x" + formId.ToString("X8", CultureInfo.InvariantCulture);
        var head = text;
        if (text.EndsWith(" [" + hex + "]", StringComparison.OrdinalIgnoreCase) ||
            text.EndsWith(" (" + hex + ")", StringComparison.OrdinalIgnoreCase))
        {
            head = text[..^(hex.Length + 3)];
        }

        var editorIdAt = head.IndexOf(EditorIdOpening, StringComparison.Ordinal);
        if (editorIdAt > 0 && head.EndsWith(')'))
        {
            head = head[..editorIdAt];
        }

        head = head.Trim();
        return head.Length == 0 || string.Equals(head, text, StringComparison.Ordinal) ? null : head;
    }

    /// <summary>
    ///     Morrowind's "Not listed" row as the row that opens the topic in the Dialogue tab: its total is the topic's
    ///     stated response count, else the listed responses plus the number the row states. Null for any other row, or
    ///     when the record's form ID or the count is not there to read.
    /// </summary>
    private static EsmPropertyEntry? OpenInDialogueRow(EsmPropertyEntry row, IReadOnlyList<EsmPropertyEntry> rows,
        Dictionary<string, int> totals, uint? topicFormId)
    {
        if (row.OpensInDialogue || topicFormId is not { } formId ||
            !string.Equals(row.Name, Tes3DialogueRecordViews.NotListedLabel, StringComparison.Ordinal))
        {
            return null;
        }

        var list = rows.FirstOrDefault(candidate => IsList(candidate) &&
                                                    string.Equals(candidate.Category, row.Category,
                                                        StringComparison.Ordinal));
        if (list is null)
        {
            return null;
        }

        int? total = totals.TryGetValue(list.Name.Trim(), out var stated) ? stated : list.TotalCount;
        if (total is null && LeadingNumber(row.Value) is { } unlisted)
        {
            total = list.SubItems!.Count + unlisted;
        }

        return total is null
            ? null
            : new EsmPropertyEntry(row) { OpensInDialogue = true, LinkedFormId = formId, TotalCount = total };
    }

    /// <summary>
    ///     The coded rows and their name rows: index of "X" to index of its name row, both outside lists and in the
    ///     same section, X holding a whole number and not a link.
    /// </summary>
    private static Dictionary<int, int> CodedNameRows(IReadOnlyList<EsmPropertyEntry> rows)
    {
        var pairs = new Dictionary<int, int>();
        for (var i = 0; i < rows.Count; i++)
        {
            var code = rows[i];
            if (code.IsExpandable || code.LinkedFormId is not null || code.IsAdvanced ||
                !long.TryParse(code.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            {
                continue;
            }

            var nameLabel = NameLabelOf(code.Name);
            for (var j = 0; j < rows.Count; j++)
            {
                var candidate = rows[j];
                if (j != i && !candidate.IsExpandable &&
                    string.Equals(candidate.Category, code.Category, StringComparison.Ordinal) &&
                    nameLabel.Contains(candidate.Name.Trim(), StringComparer.Ordinal) && !pairs.ContainsValue(j))
                {
                    pairs[i] = j;
                    break;
                }
            }
        }

        return pairs;
    }

    /// <summary>The labels that name a code row "X": "X Name", and for a pair in CodedPairs its name row.</summary>
    private static string[] NameLabelOf(string codeLabel)
    {
        var label = codeLabel.Trim();
        foreach (var (code, name) in CodedPairs)
        {
            if (string.Equals(code, label, StringComparison.Ordinal))
            {
                return [label + NameSuffix, name];
            }
        }

        return [label + NameSuffix];
    }

    /// <summary>
    ///     The count rows folded into a list of the same record: a row outside lists, not a link, whose label is a
    ///     list's name (ignoring case and outer spaces) and whose value is a whole number of at least zero. Returns the
    ///     rows to leave out and each list's stated total by its name.
    /// </summary>
    private static (HashSet<int> ScalarRows, Dictionary<string, int> Totals) FoldedCounts(
        IReadOnlyList<EsmPropertyEntry> rows)
    {
        var listNames = new HashSet<string>(rows.Where(IsList).Select(row => row.Name.Trim()),
            StringComparer.OrdinalIgnoreCase);
        var scalarRows = new HashSet<int>();
        var totals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var label = row.Name.Trim();
            if (row.IsExpandable || row.LinkedFormId is not null || !listNames.Contains(label) ||
                !int.TryParse(row.Value.Trim(), NumberStyles.AllowThousands, CultureInfo.InvariantCulture,
                    out var count))
            {
                continue;
            }

            scalarRows.Add(i);
            totals[label] = count;
        }

        return (scalarRows, totals);
    }

    /// <summary>The counts the placements lists state in their names ("World Placements (3 instances)").</summary>
    private static List<int> StatedPlacements(IReadOnlyList<EsmPropertyEntry> rows) =>
        rows.Where(row => IsList(row) && TrySplitCount(row.Name, out var bare, out _) &&
                          string.Equals(bare, PlacementsList, StringComparison.Ordinal))
            .Select(row => TrySplitCount(row.Name, out _, out var count) ? count : -1)
            .ToList();

    /// <summary>
    ///     The reflection path's Statistics "Count N" beside a placements list that states the same N: the same fact
    ///     twice (as "Use" beside "Used By").
    /// </summary>
    private static bool IsPlacementCountRow(EsmPropertyEntry row, List<int> placements)
    {
        if (row.IsExpandable || placements.Count == 0 ||
            !string.Equals(row.Name, CountLabel, StringComparison.Ordinal) ||
            !string.Equals(row.Category, StatisticsCategory, StringComparison.Ordinal))
        {
            return false;
        }

        var text = row.Value.Trim();
        return (int.TryParse(text, NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out var count) ||
                int.TryParse(text, NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out count)) &&
               placements.Contains(count);
    }

    /// <summary>The record's own form ID: its first "Form ID" row's hex value, else null.</summary>
    private static uint? OwnFormId(IReadOnlyList<EsmPropertyEntry> rows)
    {
        foreach (var row in rows)
        {
            if (!row.IsExpandable && string.Equals(row.Name.Trim(), FormIdLabel, StringComparison.OrdinalIgnoreCase))
            {
                var value = row.Value.Trim();
                return IsHex(value) && uint.TryParse(value[2..], NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture, out var formId)
                    ? formId
                    : null;
            }
        }

        return null;
    }

    /// <summary>"Name (12)" or "Name (12 items)": the name and 12. False for any other shape.</summary>
    private static bool TrySplitCount(string name, out string bare, out int count)
    {
        bare = name;
        count = 0;
        var text = name.Trim();
        var open = text.LastIndexOf(" (", StringComparison.Ordinal);
        if (open <= 0 || !text.EndsWith(')'))
        {
            return false;
        }

        var inner = text[(open + 2)..^1];
        var space = inner.IndexOf(' ', StringComparison.Ordinal);
        var digits = space < 0 ? inner : inner[..space];
        if (!int.TryParse(digits, NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out count))
        {
            return false;
        }

        bare = text[..open].Trim();
        return bare.Length > 0;
    }

    /// <summary>The whole number a text starts with ("66 more; ..." is 66), else null.</summary>
    private static int? LeadingNumber(string text)
    {
        var trimmed = text.Trim();
        var end = 0;
        while (end < trimmed.Length && char.IsAsciiDigit(trimmed[end]))
        {
            end++;
        }

        return end > 0 && int.TryParse(trimmed[..end], NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    /// <summary>"0x" followed by one or more hex digits.</summary>
    private static bool IsHex(string text)
    {
        if (text.Length <= 2 || !text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        foreach (var digit in text.AsSpan(2))
        {
            if (!char.IsAsciiHexDigit(digit))
            {
                return false;
            }
        }

        return true;
    }
}
