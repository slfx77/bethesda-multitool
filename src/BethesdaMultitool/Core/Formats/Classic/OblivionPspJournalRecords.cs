using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The journal entry records (<c>OPJE</c>) of one Oblivion PSP pack, one per entry of its member
///     <c>journaldata.xml</c>, and the item records' <c>Description</c> (docs/formats/reference/oblivion-psp.md, "Oblivion
///     PSP: items, rules and icons", the journal bullet and the rule table). The member is plain ASCII text: it holds no
///     binary number, so the PSP's little-endian order (unlike the big-endian J2ME titles) does not apply to it.
/// </summary>
/// <remarks>
///     <para>
///         <b>Identity.</b> An OPJE is keyed by its stored ITEMNAME, with <c>#k</c> after the k-th entry of a name the
///         member holds again (from k = 2, ordinal), hashed by <see cref="ClassicNameHash.Of" /> to 24 bits in domain
///         <see cref="OblivionPspRecordSource.JournalDomain" />. EditorID <c>Journal_</c> and the name (<c>__k</c> after a
///         repeat), by the item records' EditorID rule.
///     </para>
///     <para>
///         <b>What a record says.</b> Item rule 3 (the description handler of the 2007-4-27 program, read by one reader)
///         is cited only for a pack whose directory names 2007-4-27 (an item's <c>Description</c> also needs its item
///         table's 212-byte layout); every other build says "not read for this build". The join of an entry to an item
///         (its name fold against the item's stored name hash), its text (the read string database under the fold of
///         ITEMDESC) and its ICONTEX against the icon records' stored names are BMT's; no sentence says that the game shows
///         an item's description, as the reading infers, and does not read, that the handler is given an item.
///     </para>
/// </remarks>
internal static class OblivionPspJournalRecords
{
    private const string Member = OblivionPspJournalLayout.MemberName;

    /// <summary>Each entry's identity: its ITEMNAME, or the name, <c>#</c> and k for the k-th entry of a name (ordinal).</summary>
    /// <param name="entries">The entries, stored order.</param>
    /// <returns>The identities, stored order.</returns>
    public static string[] Identities(IReadOnlyList<OblivionPspJournalEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var occurrences = Occurrences(entries);
        var identities = new string[entries.Count];
        for (var position = 0; position < identities.Length; position++)
        {
            var name = entries[position].ItemName;
            identities[position] = occurrences[position] == 1
                ? name
                : name + "#" + occurrences[position].ToString(CultureInfo.InvariantCulture);
        }

        return identities;
    }

    /// <summary>Each entry's EditorID before the clash check: the prefix and the name, <c>__k</c> for the k-th entry of a name.</summary>
    /// <param name="entries">The entries, stored order.</param>
    /// <param name="prefix">The EditorID prefix.</param>
    /// <returns>The EditorIDs, stored order.</returns>
    public static string[] BaseEditorIds(IReadOnlyList<OblivionPspJournalEntry> entries, string prefix)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(prefix);
        var occurrences = Occurrences(entries);
        var editorIds = new string[entries.Count];
        for (var position = 0; position < editorIds.Length; position++)
        {
            var editorId = prefix + ClassicRecordNaming.ToEditorId(entries[position].ItemName);
            editorIds[position] = occurrences[position] == 1
                ? editorId
                : editorId + "__" + occurrences[position].ToString(CultureInfo.InvariantCulture);
        }

        return editorIds;
    }

    /// <summary>
    ///     An item record's <c>Description</c> and its Basis lines, or null when no journal entry's name fold equals the
    ///     item's stored name hash.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="reading">The item record's reading (build label and item layout).</param>
    /// <param name="links">The pack's journal and joins.</param>
    /// <param name="rules">The item record's citations.</param>
    /// <returns>The up-front value and the Basis lines, or null.</returns>
    public static (string UpFront, List<string> Basis)? DescriptionOf(OblivionPspItem item,
        OblivionPspItemReading reading, OblivionPspJournalLinks links, OblivionPspItemCitations rules)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(links);
        ArgumentNullException.ThrowIfNull(rules);
        var indexes = links.EntriesNaming(item.Name.StoredHash);
        if (indexes.Count == 0)
        {
            return null;
        }

        var read = reading.Reads(OblivionPspItemRule.Description);
        var basis = new List<string>(indexes.Count + 1);
        // Bound: the entries of one name fold, at most the journal's entries.
        foreach (var position in indexes)
        {
            basis.Add(DescriptionBasis(position, item, read, reading, links, rules));
        }

        if (indexes.Count == 1)
        {
            return (SingleDescription(links.Journal!.Entries[indexes[0]], read, reading, links), basis);
        }

        basis.Add(read
            ? "Which of these entries the description handler takes: " + OblivionPspItemRules.NotReadForBuild + " (" +
              rules.Cite(OblivionPspItemRule.Description) + ")."
            : "Which of these entries the program takes: " + reading.NotRead + ".");
        return (string.Create(CultureInfo.InvariantCulture,
            $"{indexes.Count} journal entries name it: entries {JoinNumbers(indexes)}."), basis);
    }

    /// <summary>
    ///     The OPAK lines of the journal member: on a read member its entry count, size and how many entries name an item;
    ///     on a refused one the refusal; on each of two or more members the sentence that none is read.
    /// </summary>
    /// <param name="links">The pack's journal and joins.</param>
    /// <returns>Each line with the member it goes on.</returns>
    public static (int Member, string Line)[] OpakLines(OblivionPspJournalLinks links)
    {
        ArgumentNullException.ThrowIfNull(links);
        var load = links.Load;
        if (load.Members.Count == 0)
        {
            return [];
        }

        if (load.Members.Count > 1)
        {
            return [.. load.Members.Select(member => (member.Index, load.Refusal ?? string.Empty))];
        }

        if (load.Journal is not { } journal)
        {
            return [(load.Members[0].Index, "Refused: " + load.Refusal)];
        }

        var naming = journal.Entries.Count(entry => links.ItemsWithNameHash(entry.NameFold).Count > 0);
        var line = "Read: " + Count(journal.Entries.Count, "entry", "entries") + " in " +
                   string.Create(CultureInfo.InvariantCulture, $"{journal.Bytes:N0}") + " bytes; the " +
                   OblivionPspRecordSource.JournalRecordType + " records; " +
                   Count(naming, "names an item", "name an item") + ".";
        return [(load.Members[0].Index, line)];
    }

    /// <summary>One OPJE record (see the type remarks), and the names of its fields over the budget.</summary>
    /// <param name="position">The entry's place in stored order.</param>
    /// <param name="index">The record index, 24 bits.</param>
    /// <param name="editorIdNote">Why the EditorID is the fallback, or null.</param>
    /// <param name="links">The pack's journal and joins.</param>
    /// <param name="budget">The most characters a multi-line field holds.</param>
    /// <param name="overBudget">The names of the fields that hold the budget sentence.</param>
    /// <returns>The record.</returns>
    public static GenericEsmRecord BuildEntry(int position, uint index, string? editorIdNote,
        OblivionPspJournalLinks links, int budget, out List<string> overBudget)
    {
        ArgumentNullException.ThrowIfNull(links);
        var journal = links.Journal ?? throw new InvalidOperationException("No journal was read.");
        var entry = journal.Entries[position];
        var reading = OblivionPspItemReading.For(links.Label, null);
        var read = reading.Reads(OblivionPspItemRule.Description);
        var rules = new OblivionPspItemCitations(reading.Program);
        var front = new OblivionPspItemFieldList(budget);
        var basis = new List<string>(2);

        var text = TextOf(entry, read, reading, links, rules, out var shownText);
        front.Text("Text", text.UpFront);
        basis.Add(text.Basis);
        var itemLine = ItemOf(entry, read, reading, links, rules);
        front.Text("Item", itemLine.UpFront);
        basis.Add(itemLine.Basis);

        var details = new OblivionPspItemFieldList(budget);
        details.Text("Name", string.Create(CultureInfo.InvariantCulture,
            $"{OblivionPspStringDatabase.Escape(entry.ItemName)}, fold 0x{entry.NameFold:X8}."));
        details.Text("DescriptionKey", DescriptionKeyLine(entry, links));
        details.Text("IconName", IconNameLine(entry, links));
        details.Text("Type", StoredValueLine(entry.Type, read, reading, rules));
        details.Text("Style", StoredValueLine(entry.Style, read, reading, rules));
        var count = journal.Entries.Count;
        details.Text("Index", string.Create(CultureInfo.InvariantCulture,
            $"{position} of {Count(count, "entry", "entries")} in {Member}, line {entry.Line}."));
        details.Text("Resource", string.Create(CultureInfo.InvariantCulture,
            $"{Member}, pack member {links.MemberIndex}, {journal.Bytes:N0} bytes, {Count(count, "entry", "entries")}."));
        var sameName = links.EntriesNamed(entry.ItemName);
        if (sameName.Count > 1)
        {
            var verb = sameName.Count == 2 ? " both hold" : " all hold";
            string[] notes = ["Entries " + JoinNumbers(sameName) + verb + " the ITEMNAME " + Quoted(entry.ItemName) + "."];
            details.Lines("ContentNotes", notes);
        }

        details.Text("EditorIdNote", editorIdNote);

        var fields = OblivionPspItemRecords.Assemble(front,
            cited => OblivionPspItemRecords.HowToRead(reading, cited, null), rules, basis, details, budget,
            out overBudget);
        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(OblivionPspRecordSource.JournalDomain, index),
            RecordType = OblivionPspRecordSource.JournalRecordType,
            EditorId = links.EntryEditorIds[position],
            FullName = shownText is { Length: > 0 } shown
                ? ClassicRecordNaming.Summarize(shown)
                : "[" + OblivionPspStringDatabase.Escape(entry.ItemName) + "]",
            Fields = fields
        };
    }

    // ----- OPIT Description -----

    /// <summary>The up-front Description of an item one entry names.</summary>
    private static string SingleDescription(OblivionPspJournalEntry entry, bool read, OblivionPspItemReading reading,
        OblivionPspJournalLinks links)
    {
        var strings = links.Strings;
        if (strings is null)
        {
            return "No string database was read.";
        }

        if (strings.Rule != OblivionPspKeyRule.AddFold31)
        {
            return "No text was looked up: the read string database keys its texts another way.";
        }

        if (entry.ItemDescription.Length == 0)
        {
            return "Its journal entry's description name is empty.";
        }

        var found = strings.Find(entry.DescriptionFold);
        if (found is null)
        {
            return "No text has the description key of its journal entry.";
        }

        if (found.Text.Length == 0)
        {
            return "The text under its journal entry's description key is empty.";
        }

        var text = OblivionPspStringDatabase.Escape(found.Text);
        return read ? text : text + " (by BMT's join; " + reading.NotRead + ")";
    }

    /// <summary>One Basis line of an item's Description: the entry, its name fold and its description key.</summary>
    private static string DescriptionBasis(int position, OblivionPspItem item, bool read, OblivionPspItemReading reading,
        OblivionPspJournalLinks links, OblivionPspItemCitations rules)
    {
        var entry = links.Journal!.Entries[position];
        var head = string.Create(CultureInfo.InvariantCulture,
            $"Description: entry {position} of {Member} ({links.EntryEditorIds[position]})");
        var strings = links.Strings;
        if (strings is null || strings.Rule != OblivionPspKeyRule.AddFold31)
        {
            var named = entry.ItemDescription.Length == 0
                ? "an empty ITEMDESC"
                : "the ITEMDESC " + Quoted(entry.ItemDescription);
            return head + " names this item and " + named + "; no text was looked up.";
        }

        var names = head + " has the ITEMNAME " + Quoted(entry.ItemName) + string.Create(CultureInfo.InvariantCulture,
            $", whose fold is this item's stored name hash 0x{item.Name.StoredHash:X8}, and ");
        if (entry.ItemDescription.Length == 0)
        {
            return read
                ? names + "an empty ITEMDESC; what the description handler does with an empty one: " +
                  OblivionPspItemRules.NotReadForBuild + " (" + rules.Cite(OblivionPspItemRule.Description) + ")."
                : names + "an empty ITEMDESC; " + reading.NotRead + ".";
        }

        var description = "the ITEMDESC " + Quoted(entry.ItemDescription) +
                          string.Create(CultureInfo.InvariantCulture, $", whose fold 0x{entry.DescriptionFold:X8}");
        if (strings.Find(entry.DescriptionFold) is not null)
        {
            return read
                ? names + description + " is a key of " + strings.Name +
                  "; when the description handler takes this entry, it shows the text under it (" +
                  rules.Cite(OblivionPspItemRule.Description) + ")."
                : names + description + " is a key of " + strings.Name + "; " + reading.NotRead + ".";
        }

        return read
            ? names + description + " no text of " + strings.Name +
              " has; when the description handler takes this entry, it shows NO STRING (" +
              rules.Cite(OblivionPspItemRule.Description) + ")."
            : names + description + " no text of " + strings.Name + " has; " + reading.NotRead + ".";
    }

    // ----- OPJE fields -----

    /// <summary>The up-front Text, its Basis line, and the text found (null when none).</summary>
    private static (string UpFront, string Basis) TextOf(OblivionPspJournalEntry entry, bool read,
        OblivionPspItemReading reading, OblivionPspJournalLinks links, OblivionPspItemCitations rules,
        out string? shownText)
    {
        shownText = null;
        var strings = links.Strings;
        var empty = entry.ItemDescription.Length == 0;
        var quoted = empty ? string.Empty : Quoted(entry.ItemDescription);
        if (strings is null || strings.Rule != OblivionPspKeyRule.AddFold31)
        {
            var upFront = strings is null
                ? "No string database was read."
                : "No text was looked up: the read string database keys its texts another way.";
            return (upFront, empty
                ? "Text: the ITEMDESC is empty; no text was looked up."
                : "Text: the ITEMDESC " + quoted + "; no text was looked up.");
        }

        if (empty)
        {
            return ("Its description name is empty.", read
                ? "Text: the ITEMDESC is empty; what the description handler does with an empty one: " +
                  OblivionPspItemRules.NotReadForBuild + " (" + rules.Cite(OblivionPspItemRule.Description) + ")."
                : "Text: the ITEMDESC is empty; " + reading.NotRead + ".");
        }

        var key = string.Create(CultureInfo.InvariantCulture, $"0x{entry.DescriptionFold:X8}");
        var found = strings.Find(entry.DescriptionFold);
        if (found is null)
        {
            return ("No text has its description key.", read
                ? "Text: the ITEMDESC " + quoted + " folds to the key " + key + "; no text of " + strings.Name +
                  " has it, so when the description handler takes this entry, it shows NO STRING (" +
                  rules.Cite(OblivionPspItemRule.Description) + ")."
                : "Text: the ITEMDESC " + quoted + " folds to the key " + key + ", which no text of " + strings.Name +
                  " has; " + reading.NotRead + ".");
        }

        var basis = read
            ? "Text: the ITEMDESC " + quoted + " folds to the key " + key +
              "; when the description handler takes this entry, it shows the text of " + strings.Name + " under it (" +
              rules.Cite(OblivionPspItemRule.Description) + ")."
            : "Text: the ITEMDESC " + quoted + " folds to the key " + key + ", a key of " + strings.Name + "; " +
              reading.NotRead + ".";
        if (found.Text.Length == 0)
        {
            return ("The text under its description key is empty.", basis);
        }

        shownText = found.Text;
        var text = OblivionPspStringDatabase.Escape(found.Text);
        return (read ? text : text + " (by BMT's key rule; " + reading.NotRead + ")", basis);
    }

    /// <summary>The up-front Item and its Basis line: the items whose stored name hash is the entry's name fold.</summary>
    private static (string UpFront, string Basis) ItemOf(OblivionPspJournalEntry entry, bool read,
        OblivionPspItemReading reading, OblivionPspJournalLinks links, OblivionPspItemCitations rules)
    {
        if (links.Items is not { } items)
        {
            return ("This pack has no item table.", "Item: this pack has no item table.");
        }

        var fold = string.Create(CultureInfo.InvariantCulture, $"0x{entry.NameFold:X8}");
        var matches = links.ItemsWithNameHash(entry.NameFold);
        if (matches.Count == 0)
        {
            return ("No item of this pack has this name.",
                "Item: no item of this pack's item table has the stored name hash " + fold + ", the fold of the ITEMNAME.");
        }

        var upFront = JoinWords(matches
            .Select(match => OblivionPspStringDatabase.Escape(items[match].Name.Name) + " (record " +
                             links.ItemEditorIds[match] + ")")
            .ToList());
        var which = matches.Count == 1 ? "item " + JoinNumbers(matches) : "items " + JoinNumbers(matches);
        var stored = "Item: the ITEMNAME " + Quoted(entry.ItemName) + " folds to " + fold + ", the stored name hash of " +
                     which;
        return (upFront, read
            ? stored + " (" + rules.Cite(OblivionPspItemRule.Description) + ")."
            : stored + "; " + reading.NotRead + ".");
    }

    private static string DescriptionKeyLine(OblivionPspJournalEntry entry, OblivionPspJournalLinks links)
    {
        if (entry.ItemDescription.Length == 0)
        {
            return "(empty)";
        }

        var line = Quoted(entry.ItemDescription) +
                   string.Create(CultureInfo.InvariantCulture, $", key 0x{entry.DescriptionFold:X8}");
        if (links.Strings is { Rule: OblivionPspKeyRule.AddFold31 } strings &&
            strings.Find(entry.DescriptionFold) is not null &&
            links.StringEditorIds.TryGetValue(entry.DescriptionFold, out var stringEditorId))
        {
            line += " (string record " + stringEditorId + ")";
        }

        return line;
    }

    /// <summary>The ICONTEX value and the icon records of the same stored name: BMT's join, whose use is not read.</summary>
    private static string IconNameLine(OblivionPspJournalEntry entry, OblivionPspJournalLinks links)
    {
        const string Use = "; BMT's join by the stored name; what the program does with it: " +
                           OblivionPspItemRules.NotReadForBuild + ".";
        if (entry.IconTexture.Length == 0)
        {
            return "(empty): the entry names no picture.";
        }

        var icon = Quoted(entry.IconTexture);
        if (links.Icons is null)
        {
            return icon + ": this pack has no icon table.";
        }

        var holders = links.IconsNamed(entry.IconTexture);
        if (holders.Count == 0)
        {
            return icon + ": no icon record of this pack holds this name; what the program does with it: " +
                   OblivionPspItemRules.NotReadForBuild + ".";
        }

        var editorIds = JoinWords(holders.Select(holder => links.IconEditorIds[holder]).ToList());
        return holders.Count == 1
            ? icon + ": icon record " + JoinNumbers(holders) + ", " + editorIds + Use
            : icon + ": icon records " + JoinNumbers(holders) + ", " + editorIds + Use;
    }

    /// <summary>A TYPE or STYLE value as stored, and that its use is not read.</summary>
    private static string StoredValueLine(string value, bool read, OblivionPspItemReading reading,
        OblivionPspItemCitations rules)
    {
        var stored = value.Length == 0 ? "(empty)" : Quoted(value);
        return read
            ? stored + "; not one of the three fields the program's entry holds (" +
              rules.Cite(OblivionPspItemRule.Description) + ")."
            : stored + "; its use: " + reading.NotRead + ".";
    }

    // ----- Shared -----

    /// <summary>For each entry, which occurrence of its ITEMNAME it is (1 for the first, ordinal compare).</summary>
    private static int[] Occurrences(IReadOnlyList<OblivionPspJournalEntry> entries)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var occurrences = new int[entries.Count];
        for (var position = 0; position < occurrences.Length; position++)
        {
            var name = entries[position].ItemName;
            var count = counts.GetValueOrDefault(name) + 1;
            counts[name] = count;
            occurrences[position] = count;
        }

        return occurrences;
    }

    private static string Quoted(string text)
    {
        return "\"" + OblivionPspStringDatabase.Escape(text) + "\"";
    }

    private static string Count(int count, string one, string many)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{count:N0} {(count == 1 ? one : many)}");
    }

    private static string JoinNumbers(IReadOnlyList<int> numbers)
    {
        return JoinWords(numbers.Select(static number => number.ToString(CultureInfo.InvariantCulture)).ToList());
    }

    private static string JoinWords(List<string> words)
    {
        return words.Count switch
        {
            1 => words[0],
            2 => words[0] + " and " + words[1],
            _ => string.Join(", ", words.Take(words.Count - 1)) + " and " + words[^1]
        };
    }
}
