using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The item (<c>OPIT</c>), rule (<c>OPRU</c>) and icon (<c>OPIC</c>) records of one Oblivion PSP pack, made from the
///     item, rule and icon tables the block resource scan found (<see cref="OblivionPspBlockResourceScan" />; every number
///     little-endian on disk, as the PSP is, unlike the big-endian J2ME titles), and the fields they add to the pack entry
///     records (<c>OPAK</c>): <see cref="ItemTableField" />, <see cref="RuleTableField" />, <see cref="IconTableField" />.
///     Then one journal entry record (<c>OPJE</c>) per entry of the member <c>journaldata.xml</c>, which the record source
///     reads once (<see cref="OblivionPspJournalSource" />; plain ASCII text, no binary number), and the member's
///     <see cref="JournalField" /> (<see cref="OblivionPspJournalRecords" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Identity.</b> An OPIT is keyed by its stored item name, an OPRU by its stored rule name, an OPIC by its stored
///         icon name, with <c>#k</c> after the k-th record of a name the icon table holds again (from k = 2); each hashed
///         by <see cref="ClassicNameHash.Of" /> to 24 bits in domain <see cref="OblivionPspRecordSource.ItemDomain" />,
///         <see cref="OblivionPspRecordSource.RuleDomain" /> or <see cref="OblivionPspRecordSource.IconDomain" />. Two
///         identities of one table and one index throw (<see cref="EnsureUnique" />), never renumbered. The array index
///         is a field, never part of an identity, so <c>diff</c> pairs an item that moved with itself.
///     </para>
///     <para>
///         <b>EditorIDs.</b> <see cref="ItemEditorIdPrefix" />, <see cref="RuleEditorIdPrefix" /> or
///         <see cref="IconEditorIdPrefix" /> and the name as an EditorID (<c>__k</c> after a repeated icon name). One that
///         another record of the load holds, ignoring case (the entry, string, template and spawner records, then the
///         earlier item, rule, icon and journal entry records), becomes the prefix and the index as six upper-case hex
///         digits, and
///         <c>EditorIdNote</c> names the record that holds it; when that is held too, the load throws.
///     </para>
///     <para>
///         <b>What a record says.</b> Up front the thing itself in one short value; then <c>Rules</c>, each rule a
///         sentence cites quoted in full with its marks per build (<see cref="OblivionPspItemRules" />), and
///         <c>Basis</c>, the stored field behind each up-front line; then the details. A rule is used only when the pack's
///         directory names a build whose program was read for it AND the item table has the layout that program's
///         offsets belong to (212-byte records for 2007-1-31 and 2007-4-27, 176-byte for 2006-11-21); otherwise the record
///         states the stored value and that its use was not read (docs/formats/reference/oblivion-psp.md, "Oblivion PSP:
///         items, rules and icons", the Records bullet and the rule table). Field names never change with the build.
///         A rule or icon record has no layout of its own: it needs only the build label, so an OPIC of a read label
///         applies the icon lookup even when the pack's item table has the other layout (no retail pack has one).
///     </para>
///     <para>
///         <b>FULL name.</b> OPIT: the shown-name text when the read string database holds the item's key, else the
///         item's name in brackets. OPRU and OPIC: the stored name.
///     </para>
///     <para>
///         <b>Tables.</b> The first table of each type that reads makes the records; a later one that reads is named in
///         the OPAK field of its member and makes none. Every loop is bounded by a table's count (a u16) or by the scan's
///         payload list; every join is built once, by dictionary. The journal member is read once, before the records
///         are built, and every loop over it is bounded by its entries (at most 4,096).
///     </para>
///     <para>
///         <b>Budget.</b> Every multi-line field holds at most <see cref="FieldBudget" /> characters; one that would pass
///         it holds a sentence with its length, its entry count and the budget instead, and the OPAK field of the table's
///         member names the record.
///     </para>
/// </remarks>
internal static class OblivionPspItemRecords
{
    /// <summary>The most characters a multi-line field holds.</summary>
    public const int FieldBudget = 65_536;

    /// <summary>The EditorID prefix of an item record.</summary>
    public const string ItemEditorIdPrefix = "Item_";

    /// <summary>The EditorID prefix of a rule record.</summary>
    public const string RuleEditorIdPrefix = "Rule_";

    /// <summary>The EditorID prefix of an icon record.</summary>
    public const string IconEditorIdPrefix = "Icon_";

    /// <summary>The OPAK field of a member that holds an item table.</summary>
    public const string ItemTableField = "ItemTable";

    /// <summary>The OPAK field of a member that holds a rule table.</summary>
    public const string RuleTableField = "RuleTable";

    /// <summary>The OPAK field of a member that holds an icon table.</summary>
    public const string IconTableField = "IconTable";

    /// <summary>The OPAK field of the journal member <c>journaldata.xml</c>.</summary>
    public const string JournalField = "Journal";

    /// <summary>The EditorID prefix of a journal entry record.</summary>
    public const string JournalEditorIdPrefix = "Journal_";

    /// <summary>The most EditorIDs a list in a field names before it counts the rest.</summary>
    public const int ItemListLimit = 8;

    private const string FieldWords = "Field names are BMT's labels for stored fields.";
    private const string RulePrefix = "RM_";
    private const string RankedPrefix = "RM_UR_";
    private const string NullRule = "RM_UR_NULL";
    private const string HeavyArmourRule = "RM_UR_HEAVY_ARMOUR_TAKE_DMG";
    private const string LightArmourRule = "RM_UR_LIGHT_ARMOUR_TAKE_DMG";
    private const string January11Label = "2007-1-11";
    private const string February1Label = "2007-2-1";
    private const int ShortestRunText = 3;
    private const byte UnwrittenByte = 0xCD;

    private static readonly string[] OpakFields = [ItemTableField, RuleTableField, IconTableField, JournalField];

    /// <summary>
    ///     OPIT in array order, then OPRU, then OPIC, and the OPAK fields (see the type remarks).
    /// </summary>
    /// <param name="scan">The pack's one block resource scan.</param>
    /// <param name="strings">The read string database, or null when the pack has none that reads.</param>
    /// <param name="stringEditorIds">The OPST EditorID of each key of that database.</param>
    /// <param name="buildLabel">The build the pack's directory names, or null for a pack outside the known six.</param>
    /// <param name="takenEditorIds">Every EditorID of the source's other records, ignoring case, with its record's words.</param>
    /// <param name="memberFields">Receives the OPAK fields.</param>
    /// <returns>The records.</returns>
    /// <exception cref="InvalidOperationException">Two identities of one table share an index; a fallback EditorID is held.</exception>
    public static IReadOnlyList<GenericEsmRecord> Build(OblivionPspBlockResourceSet scan,
        OblivionPspStringDatabase? strings, IReadOnlyDictionary<uint, string> stringEditorIds, string? buildLabel,
        IReadOnlyDictionary<string, string> takenEditorIds, OblivionPspMemberFields memberFields)
    {
        return Build(scan, strings, stringEditorIds, buildLabel, takenEditorIds, memberFields,
            OblivionPspJournalLoad.None, FieldBudget);
    }

    /// <summary>
    ///     <see cref="Build(OblivionPspBlockResourceSet, OblivionPspStringDatabase, IReadOnlyDictionary{uint, string}, string, IReadOnlyDictionary{string, string}, OblivionPspMemberFields)" />
    ///     with the field budget given (tests).
    /// </summary>
    /// <param name="scan">The pack's one block resource scan.</param>
    /// <param name="strings">The read string database, or null.</param>
    /// <param name="stringEditorIds">The OPST EditorID of each key of that database.</param>
    /// <param name="buildLabel">The build the pack's directory names, or null.</param>
    /// <param name="takenEditorIds">Every EditorID of the source's other records, with its record's words.</param>
    /// <param name="memberFields">Receives the OPAK fields.</param>
    /// <param name="fieldBudget">The most characters a multi-line field holds.</param>
    /// <returns>The records.</returns>
    internal static IReadOnlyList<GenericEsmRecord> Build(OblivionPspBlockResourceSet scan,
        OblivionPspStringDatabase? strings, IReadOnlyDictionary<uint, string> stringEditorIds, string? buildLabel,
        IReadOnlyDictionary<string, string> takenEditorIds, OblivionPspMemberFields memberFields, int fieldBudget)
    {
        return Build(scan, strings, stringEditorIds, buildLabel, takenEditorIds, memberFields,
            OblivionPspJournalLoad.None, fieldBudget);
    }

    /// <summary>
    ///     OPIT in array order, then OPRU, then OPIC, then one OPJE per entry of the pack's journal member, and the OPAK
    ///     fields (see the type remarks).
    /// </summary>
    /// <param name="scan">The pack's one block resource scan.</param>
    /// <param name="strings">The read string database, or null when the pack has none that reads.</param>
    /// <param name="stringEditorIds">The OPST EditorID of each key of that database.</param>
    /// <param name="buildLabel">The build the pack's directory names, or null for a pack outside the known six.</param>
    /// <param name="takenEditorIds">Every EditorID of the source's other records, ignoring case, with its record's words.</param>
    /// <param name="memberFields">Receives the OPAK fields.</param>
    /// <param name="journalLoad">The pack's journal member, found and read once by the record source.</param>
    /// <returns>The records.</returns>
    /// <exception cref="InvalidOperationException">Two identities of one table share an index; a fallback EditorID is held.</exception>
    public static IReadOnlyList<GenericEsmRecord> Build(OblivionPspBlockResourceSet scan,
        OblivionPspStringDatabase? strings, IReadOnlyDictionary<uint, string> stringEditorIds, string? buildLabel,
        IReadOnlyDictionary<string, string> takenEditorIds, OblivionPspMemberFields memberFields,
        OblivionPspJournalLoad journalLoad)
    {
        return Build(scan, strings, stringEditorIds, buildLabel, takenEditorIds, memberFields, journalLoad,
            FieldBudget);
    }

    /// <summary>
    ///     <see cref="Build(OblivionPspBlockResourceSet, OblivionPspStringDatabase, IReadOnlyDictionary{uint, string}, string, IReadOnlyDictionary{string, string}, OblivionPspMemberFields, OblivionPspJournalLoad)" />
    ///     with the field budget given (tests).
    /// </summary>
    /// <param name="scan">The pack's one block resource scan.</param>
    /// <param name="strings">The read string database, or null.</param>
    /// <param name="stringEditorIds">The OPST EditorID of each key of that database.</param>
    /// <param name="buildLabel">The build the pack's directory names, or null.</param>
    /// <param name="takenEditorIds">Every EditorID of the source's other records, with its record's words.</param>
    /// <param name="memberFields">Receives the OPAK fields.</param>
    /// <param name="journalLoad">The pack's journal member.</param>
    /// <param name="fieldBudget">The most characters a multi-line field holds.</param>
    /// <returns>The records.</returns>
    internal static IReadOnlyList<GenericEsmRecord> Build(OblivionPspBlockResourceSet scan,
        OblivionPspStringDatabase? strings, IReadOnlyDictionary<uint, string> stringEditorIds, string? buildLabel,
        IReadOnlyDictionary<string, string> takenEditorIds, OblivionPspMemberFields memberFields,
        OblivionPspJournalLoad journalLoad, int fieldBudget)
    {
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(journalLoad);
        ArgumentNullException.ThrowIfNull(stringEditorIds);
        ArgumentNullException.ThrowIfNull(takenEditorIds);
        ArgumentNullException.ThrowIfNull(memberFields);
        ArgumentOutOfRangeException.ThrowIfLessThan(fieldBudget, 1);

        var opak = new OpakLines();
        var items = ReadItems(scan, opak);
        var rules = ReadRules(scan, opak);
        var icons = ReadIcons(scan, opak);

        var itemList = items?.Table.Items ?? [];
        var ruleList = rules?.Table.Rules ?? [];
        var iconList = icons?.Table.Icons ?? [];

        var itemIndices = Indices(itemList.Select(static item => item.Name.Name).ToArray());
        EnsureUnique("items", itemIndices);
        var ruleIndices = Indices(ruleList.Select(static rule => rule.Name.Name).ToArray());
        EnsureUnique("rules", ruleIndices);
        var iconIndices = Indices(IconIdentities(iconList));
        EnsureUnique("icons", iconIndices);
        var entryList = journalLoad.Journal?.Entries ?? [];
        var entryIndices = Indices(OblivionPspJournalRecords.Identities(entryList));
        EnsureUnique("journal entries", entryIndices);

        var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (editorId, owner) in takenEditorIds)
        {
            owners.TryAdd(editorId, owner);
        }

        var itemIds = AssignEditorIds("item", ItemEditorIdPrefix, OblivionPspRecordSource.ItemRecordType,
            itemList.Select(static item => ItemEditorIdPrefix + ClassicRecordNaming.ToEditorId(item.Name.Name))
                .ToArray(), itemIndices, owners, out var itemNotes);
        var ruleIds = AssignEditorIds("rule", RuleEditorIdPrefix, OblivionPspRecordSource.RuleRecordType,
            ruleList.Select(static rule => RuleEditorIdPrefix + ClassicRecordNaming.ToEditorId(rule.Name.Name))
                .ToArray(), ruleIndices, owners, out var ruleNotes);
        var iconIds = AssignEditorIds("icon", IconEditorIdPrefix, OblivionPspRecordSource.IconRecordType,
            IconBaseEditorIds(iconList), iconIndices, owners, out var iconNotes);
        var entryIds = AssignEditorIds("journal entry", JournalEditorIdPrefix, OblivionPspRecordSource.JournalRecordType,
            OblivionPspJournalRecords.BaseEditorIds(entryList, JournalEditorIdPrefix), entryIndices, owners,
            out var entryNotes);
        var journalLinks = new OblivionPspJournalLinks(journalLoad, strings, stringEditorIds, buildLabel,
            items?.Table.Items, itemIds, icons?.Table.Icons, iconIds, entryIds);

        var context = new Context
        {
            Items = items,
            Rules = rules,
            Icons = icons,
            Strings = strings,
            StringEditorIds = stringEditorIds,
            Label = buildLabel,
            Budget = fieldBudget,
            ItemEditorIds = itemIds,
            RuleEditorIds = ruleIds,
            IconEditorIds = iconIds,
            Journal = journalLinks
        };
        context.BuildJoins();

        var records = new List<GenericEsmRecord>(itemList.Count + ruleList.Count + iconList.Count + entryList.Count);
        // Bound: each table's count, a u16.
        for (var position = 0; position < itemList.Count; position++)
        {
            records.Add(BuildItem(position, itemIndices[position].Index, itemNotes[position], context, opak));
        }

        for (var position = 0; position < ruleList.Count; position++)
        {
            records.Add(BuildRule(position, ruleIndices[position].Index, ruleNotes[position], context, opak));
        }

        for (var position = 0; position < iconList.Count; position++)
        {
            records.Add(BuildIcon(position, iconIndices[position].Index, iconNotes[position], context, opak));
        }

        foreach (var (member, line) in OblivionPspJournalRecords.OpakLines(journalLinks))
        {
            opak.Add(JournalField, member, line);
        }

        // Bound: the journal's entries, at most OblivionPspJournalLayout.MaximumEntries.
        for (var position = 0; position < entryList.Count; position++)
        {
            records.Add(OblivionPspJournalRecords.BuildEntry(position, entryIndices[position].Index, entryNotes[position],
                journalLinks, fieldBudget, out var entryOver));
            if (entryOver.Count > 0)
            {
                opak.Add(JournalField, journalLinks.MemberIndex, string.Create(CultureInfo.InvariantCulture,
                    $"The record {entryIds[position]} holds fields over their budget of {fieldBudget:N0} characters: {string.Join(", ", entryOver)}."));
            }
        }

        opak.AddTo(memberFields, fieldBudget);
        return records.AsReadOnly();
    }

    /// <summary>
    ///     Throws when two identities share a record index, naming both: the name hash must then be widened, never the
    ///     records renumbered.
    /// </summary>
    /// <param name="what">What the identities are, for the message (<c>items</c>, <c>rules</c>, <c>icons</c>).</param>
    /// <param name="indices">Each identity with its index.</param>
    /// <exception cref="InvalidOperationException">Two identities share an index.</exception>
    internal static void EnsureUnique(string what, IReadOnlyList<(string Identity, uint Index)> indices)
    {
        ArgumentNullException.ThrowIfNull(what);
        ArgumentNullException.ThrowIfNull(indices);
        var seen = new Dictionary<uint, string>(indices.Count);
        foreach (var (identity, index) in indices)
        {
            if (seen.TryGetValue(index, out var earlier))
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"Oblivion PSP {what} '{earlier}' and '{identity}' hash to the same record index 0x{index:X6}; the name hash must be widened rather than renumbered."));
            }

            seen[index] = identity;
        }
    }

    /// <summary>
    ///     Each icon record's identity: its stored name for the first record of that name in array order, the name, <c>#</c>
    ///     and k for the k-th (from k = 2), names compared ordinally.
    /// </summary>
    /// <param name="icons">The icon records, array order.</param>
    /// <returns>The identities, array order.</returns>
    internal static string[] IconIdentities(IReadOnlyList<OblivionPspIcon> icons)
    {
        ArgumentNullException.ThrowIfNull(icons);
        var occurrences = Occurrences(icons);
        var identities = new string[icons.Count];
        for (var position = 0; position < identities.Length; position++)
        {
            var name = icons[position].Name.Name;
            identities[position] = occurrences[position] == 1
                ? name
                : name + "#" + occurrences[position].ToString(CultureInfo.InvariantCulture);
        }

        return identities;
    }

    /// <summary>
    ///     The game's shown-name key (item rule 1): from 0, each byte as a signed number is added to the value times 33,
    ///     wrapping at 32 bits; then the low 31 bits.
    /// </summary>
    /// <param name="bytes">The asset string's bytes as stored.</param>
    /// <returns>The key.</returns>
    internal static uint SignedFold31(ReadOnlySpan<byte> bytes)
    {
        uint value = 0;
        foreach (var b in bytes)
        {
            value = unchecked((value * 33) + (uint)(sbyte)b);
        }

        return value & 0x7FFFFFFF;
    }

    // ----- Tables -----

    private static Loaded<OblivionPspItemResource>? ReadItems(OblivionPspBlockResourceSet scan, OpakLines opak)
    {
        Loaded<OblivionPspItemResource>? first = null;
        var type = OblivionPspBlockResourceScan.ItemsType;
        // Bound: the scan's payloads of this type.
        foreach (var payload in scan.Of(type))
        {
            var table = OblivionPspItemReader.TryRead(payload.Payload, out var error);
            if (table is null)
            {
                opak.Add(ItemTableField, payload.MemberIndex, Refused(payload, type, error));
                continue;
            }

            if (first is not null)
            {
                opak.Add(ItemTableField, payload.MemberIndex, Later(payload, type, table.Items.Count, "items", first.Source));
                continue;
            }

            var size = OblivionPspItemLayout.RecordSize(table.Family);
            first = new Loaded<OblivionPspItemResource>(table, payload,
                RecordFindings.Of(table.Findings, OblivionPspItemLayout.ArrayStart, table.Items.Count, size));
            opak.Add(ItemTableField, payload.MemberIndex, string.Create(CultureInfo.InvariantCulture,
                $"Resource {payload.ResourceOrdinal} ({type}): {table.Items.Count} items read, {size}-byte records; the {OblivionPspRecordSource.ItemRecordType} records."));
            AddOutside(opak, ItemTableField, payload, first.Findings, table.Container.Notes);
        }

        return first;
    }

    private static Loaded<OblivionPspRuleResource>? ReadRules(OblivionPspBlockResourceSet scan, OpakLines opak)
    {
        Loaded<OblivionPspRuleResource>? first = null;
        var type = OblivionPspBlockResourceScan.RulesType;
        // Bound: the scan's payloads of this type.
        foreach (var payload in scan.Of(type))
        {
            var table = OblivionPspRuleReader.TryRead(payload.Payload, out var error);
            if (table is null)
            {
                opak.Add(RuleTableField, payload.MemberIndex, Refused(payload, type, error));
                continue;
            }

            if (first is not null)
            {
                opak.Add(RuleTableField, payload.MemberIndex, Later(payload, type, table.Rules.Count, "rules", first.Source));
                continue;
            }

            first = new Loaded<OblivionPspRuleResource>(table, payload,
                RecordFindings.Of(table.Findings, OblivionPspNamedTextLayout.ArrayStart, table.Rules.Count,
                    OblivionPspNamedTextLayout.RecordSize));
            opak.Add(RuleTableField, payload.MemberIndex, string.Create(CultureInfo.InvariantCulture,
                $"Resource {payload.ResourceOrdinal} ({type}): {table.Rules.Count} rules read; the {OblivionPspRecordSource.RuleRecordType} records."));
            AddOutside(opak, RuleTableField, payload, first.Findings, table.Container.Notes);
        }

        return first;
    }

    private static Loaded<OblivionPspIconResource>? ReadIcons(OblivionPspBlockResourceSet scan, OpakLines opak)
    {
        Loaded<OblivionPspIconResource>? first = null;
        var type = OblivionPspBlockResourceScan.IconsType;
        // Bound: the scan's payloads of this type.
        foreach (var payload in scan.Of(type))
        {
            var table = OblivionPspIconReader.TryRead(payload.Payload, out var error);
            if (table is null)
            {
                opak.Add(IconTableField, payload.MemberIndex, Refused(payload, type, error));
                continue;
            }

            if (first is not null)
            {
                opak.Add(IconTableField, payload.MemberIndex, Later(payload, type, table.Icons.Count, "icons", first.Source));
                continue;
            }

            first = new Loaded<OblivionPspIconResource>(table, payload,
                RecordFindings.Of(table.Findings, OblivionPspNamedTextLayout.ArrayStart, table.Icons.Count,
                    OblivionPspNamedTextLayout.RecordSize));
            opak.Add(IconTableField, payload.MemberIndex, string.Create(CultureInfo.InvariantCulture,
                $"Resource {payload.ResourceOrdinal} ({type}): {table.Icons.Count} icons read; the {OblivionPspRecordSource.IconRecordType} records."));
            AddOutside(opak, IconTableField, payload, first.Findings, table.Container.Notes);
        }

        return first;
    }

    private static string Refused(OblivionPspBlockPayload payload, string type, string? error)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"Resource {payload.ResourceOrdinal} ({type}): refused: {error}");
    }

    private static string Later(OblivionPspBlockPayload payload, string type, int count, string what,
        OblivionPspBlockPayload first)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"Resource {payload.ResourceOrdinal} ({type}): {count} {what} read; no records, as resource {first.ResourceOrdinal} of {first.MemberName} made them.");
    }

    /// <summary>The reader's findings that lie in no record, then the container's notes, each as one OPAK line.</summary>
    private static void AddOutside(OpakLines opak, string field, OblivionPspBlockPayload payload,
        RecordFindings findings, IReadOnlyList<string> notes)
    {
        foreach (var text in findings.Outside)
        {
            opak.Add(field, payload.MemberIndex,
                string.Create(CultureInfo.InvariantCulture, $"Resource {payload.ResourceOrdinal}: {text}"));
        }

        foreach (var note in notes)
        {
            opak.Add(field, payload.MemberIndex,
                string.Create(CultureInfo.InvariantCulture, $"Resource {payload.ResourceOrdinal}: {note}"));
        }
    }

    // ----- Identities and EditorIDs -----

    private static (string Identity, uint Index)[] Indices(string[] identities)
    {
        var indices = new (string Identity, uint Index)[identities.Length];
        for (var position = 0; position < indices.Length; position++)
        {
            indices[position] = (identities[position], ClassicNameHash.Of(identities[position], 24));
        }

        return indices;
    }

    /// <summary>For each icon record, which occurrence of its stored name it is (1 for the first, ordinal compare).</summary>
    private static int[] Occurrences(IReadOnlyList<OblivionPspIcon> icons)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var occurrences = new int[icons.Count];
        for (var position = 0; position < occurrences.Length; position++)
        {
            var name = icons[position].Name.Name;
            var count = counts.GetValueOrDefault(name) + 1;
            counts[name] = count;
            occurrences[position] = count;
        }

        return occurrences;
    }

    private static string[] IconBaseEditorIds(IReadOnlyList<OblivionPspIcon> icons)
    {
        var occurrences = Occurrences(icons);
        var editorIds = new string[icons.Count];
        for (var position = 0; position < editorIds.Length; position++)
        {
            var editorId = IconEditorIdPrefix + ClassicRecordNaming.ToEditorId(icons[position].Name.Name);
            editorIds[position] = occurrences[position] == 1
                ? editorId
                : editorId + "__" + occurrences[position].ToString(CultureInfo.InvariantCulture);
        }

        return editorIds;
    }

    /// <summary>
    ///     The EditorID of each record of one type: its base, or the prefix and the index as six hex digits when another
    ///     record of the load holds the base, ignoring case (the reason in <paramref name="notes" />). Every EditorID given is
    ///     added to <paramref name="owners" />.
    /// </summary>
    /// <exception cref="InvalidOperationException">The fallback is held too.</exception>
    private static string[] AssignEditorIds(string what, string prefix, string recordType, string[] bases,
        (string Identity, uint Index)[] indices, Dictionary<string, string> owners, out string?[] notes)
    {
        var editorIds = new string[bases.Length];
        notes = new string?[bases.Length];
        for (var position = 0; position < bases.Length; position++)
        {
            var editorId = bases[position];
            if (owners.TryGetValue(editorId, out var owner))
            {
                var fallback = prefix + indices[position].Index.ToString("X6", CultureInfo.InvariantCulture);
                if (owners.TryGetValue(fallback, out var fallbackOwner))
                {
                    throw new InvalidOperationException(
                        "Oblivion PSP " + what + " '" + indices[position].Identity + "' cannot take the EditorID " +
                        editorId + " (" + owner + ") nor " + fallback + " (" + fallbackOwner + ").");
                }

                notes[position] = editorId + " is taken, ignoring case, by " + owner +
                                  "; the record's index is used instead. Another build may give this record its own name.";
                editorId = fallback;
            }

            owners.Add(editorId, "the " + recordType + " record " + editorId);
            editorIds[position] = editorId;
        }

        return editorIds;
    }

    // ----- OPIT -----

    private static GenericEsmRecord BuildItem(int position, uint index, string? editorIdNote, Context context,
        OpakLines opak)
    {
        var loaded = context.Items!;
        var table = loaded.Table;
        var item = table.Items[position];
        var reading = OblivionPspItemReading.For(context.Label, table.Family);
        var rules = new OblivionPspItemCitations(reading.Program);
        var front = new OblivionPspItemFieldList(context.Budget);
        var basis = new List<string>();

        var shown = ShownNameOf(item, reading, context, rules);
        front.Text("ShownName", shown.UpFront);
        basis.Add(shown.Basis);
        var itemClass = Escaped(item.Class.Name);
        var category = Escaped(item.Category.Name);
        front.Text("Kind", "Class " + itemClass + ", category " + category + ".");
        basis.Add(KindBasis(itemClass, category, reading, rules));
        front.Text("Numbers", string.Create(CultureInfo.InvariantCulture,
            $"Weight {item.Weight}, price {item.Price}, damage {item.Damage}, armor rating {item.ArmourRating}, level needed {item.LevelNeeded}."));
        basis.Add(NumbersBasis(table.Family, reading, rules));
        if (context.Journal is { } journalLinks &&
            OblivionPspJournalRecords.DescriptionOf(item, reading, journalLinks, rules) is { } description)
        {
            front.Text("Description", description.UpFront);
            basis.AddRange(description.Basis);
        }

        var details = new OblivionPspItemFieldList(context.Budget);
        details.Lines("InGame", OblivionPspItemKind.InGameLines(item, reading, rules));
        details.Text("Icon", IconLine(item, reading, context, rules));
        details.Lines("RuleTexts", RuleTextLines(item, reading, context, rules));
        details.Text("Name", ItemNameLine(item, reading, rules));
        details.Text("Index", ItemIndexLine(position, table.Items.Count, reading, rules));
        details.Text("Asset", AssetLine(item, position, shown.Key, context));
        if (item.Element is { } element)
        {
            var value = element.Name.Length == 0 ? "empty" : Quoted(element.Name);
            details.Text("Element", value + CensusEnding(reading, rules));
        }

        details.Text("Tail", string.Create(CultureInfo.InvariantCulture,
            $"+0x{OblivionPspItemLayout.TailOffset(table.Family):X2} holds {item.Tail}") + CensusEnding(reading, rules));
        if (item.Fill.Span.IndexOfAnyExcept(UnwrittenByte) >= 0)
        {
            details.Text("Fill", string.Create(CultureInfo.InvariantCulture,
                $"{OblivionPspBlockResource.HexBytes(item.Fill.Span)} at +0x{OblivionPspItemLayout.FillOffset(table.Family):X}; every measured record holds CD CD."));
        }

        details.Text("Resource", ResourceLine(loaded.Source, table.Container,
            OblivionPspItemLayout.RecordSize(table.Family)));
        details.Lines("ValueFindings", loaded.Findings.ValuesOf(position));
        details.Lines("ContentNotes", loaded.Findings.NotesOf(position));
        details.Text("EditorIdNote", editorIdNote);

        var sameAsJanuary = table.Family == OblivionPspItemFamily.R212 && IsJanuaryTwin(context.Label)
            ? "Its item table holds the same 277 items, with the same stored values, as the 2007-1-31 build's, whose program was read; that the two programs agree is not read."
            : null;
        var editorId = context.ItemEditorIds[position];
        var fields = Assemble(front, cited => HowToRead(reading, cited, sameAsJanuary), rules, basis, details,
            context.Budget, out var over);
        NoteOverBudget(opak, ItemTableField, loaded.Source, editorId, over, context.Budget);
        var fullName = shown.Text is { } text ? ClassicRecordNaming.Summarize(text) : string.Empty;
        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(OblivionPspRecordSource.ItemDomain, index),
            RecordType = OblivionPspRecordSource.ItemRecordType,
            EditorId = editorId,
            FullName = fullName.Length > 0 ? fullName : "[" + Escaped(item.Name.Name) + "]",
            Fields = fields
        };
    }

    /// <summary>The up-front ShownName, its Basis line, the text found and the key folded (item rules 1 and 2).</summary>
    private static ShownName ShownNameOf(OblivionPspItem item, OblivionPspItemReading reading, Context context,
        OblivionPspItemCitations rules)
    {
        var database = context.Strings;
        var asset = item.Asset;
        if (database is null || database.Rule != OblivionPspKeyRule.AddFold31)
        {
            var upFront = database is null
                ? "No string database was read."
                : "No text was looked up: the read string database keys its texts another way.";
            var basis = asset is null
                ? "ShownName: the asset pointer at +0x6C is null; no text was looked up."
                : "ShownName: the asset string " + Quoted(asset) + " (+0x6C); no text was looked up.";
            return new ShownName(upFront, basis, null, null);
        }

        if (asset is null || asset.Length == 0)
        {
            return MissingAsset(asset is not null, reading, rules);
        }

        var key = SignedFold31(Encoding.Latin1.GetBytes(asset));
        var entry = database.Find(key);
        var quoted = Quoted(asset);
        var keyText = KeyText(key);
        if (reading.Read)
        {
            if (entry is not null)
            {
                var shownRule = rules.Cite(OblivionPspItemRule.ShownName);
                return new ShownName(OblivionPspStringDatabase.Escape(entry.Text),
                    "ShownName: the asset string " + quoted + " (+0x6C) folds to the key " + keyText +
                    ", and the game shows the text of " + database.Name + " under that key (" + shownRule + ").",
                    entry.Text, key);
            }

            var foldRule = rules.Cite(OblivionPspItemRule.ShownName);
            var placeholderRule = rules.Cite(OblivionPspItemRule.Placeholders);
            return new ShownName("The game shows NO STRING: no text has this item's key.",
                "ShownName: the asset string " + quoted + " (+0x6C) folds to the key " + keyText + "; no text of " +
                database.Name + " has it, so the game shows its placeholder (" + foldRule + ", " + placeholderRule + ").",
                null, key);
        }

        if (entry is not null)
        {
            return new ShownName(
                OblivionPspStringDatabase.Escape(entry.Text) + " (by BMT's key rule; " + reading.NotRead + ")",
                "ShownName: the asset string " + quoted + " (+0x6C) folded by BMT's key rule gives " + keyText +
                ", a key of " + database.Name + "; " + reading.NotRead + ".",
                entry.Text, key);
        }

        return new ShownName("No text has this item's key.",
            "ShownName: the asset string " + quoted + " (+0x6C) folded by BMT's key rule gives " + keyText +
            ", which no text of " + database.Name + " has; " + reading.NotRead + ".",
            null, key);
    }

    private static ShownName MissingAsset(bool empty, OblivionPspItemReading reading, OblivionPspItemCitations rules)
    {
        var pointer = empty ? "the asset string at +0x6C is empty" : "the asset pointer at +0x6C is null";
        if (reading.ReadsNullAssetTest)
        {
            var placeholder = empty
                ? "The game shows ZERO STRING: the asset string is empty."
                : "The game shows NULL STRING: the item names no asset string.";
            return new ShownName(placeholder,
                "ShownName: " + pointer + " (" + rules.Cite(OblivionPspItemRule.Placeholders) + ").", null, null);
        }

        var plain = empty ? "The asset string is empty." : "Names no asset string.";
        if (reading.Read)
        {
            // Only the 2006-11-21 program is read without the NULL STRING and ZERO STRING tests.
            return new ShownName(plain,
                "ShownName: " + pointer + "; the " + reading.Label +
                " program has no test for this, and what it shows then is not read (" +
                rules.Cite(OblivionPspItemRule.Placeholders) + ").", null, null);
        }

        return new ShownName(plain, "ShownName: " + pointer + "; " + reading.NotRead + ".", null, null);
    }

    private static string KindBasis(string itemClass, string category, OblivionPspItemReading reading,
        OblivionPspItemCitations rules)
    {
        var stored = "Kind: class " + itemClass + " (+0x24) and category " + category + " (+0x48)";
        if (reading.Reads(OblivionPspItemRule.HashOnly))
        {
            return stored + ", each compared by the game by its stored hash only (" +
                   rules.Cite(OblivionPspItemRule.HashOnly) + ").";
        }

        return reading.Read
            ? stored + "; how the game compares them: " + OblivionPspItemRules.NotReadForBuild + "."
            : stored + "; " + reading.NotRead + ".";
    }

    private static string NumbersBasis(OblivionPspItemFamily family, OblivionPspItemReading reading,
        OblivionPspItemCitations rules)
    {
        var offsets = family == OblivionPspItemFamily.R212 ? "+0xB8 to +0xC0" : "+0x94 to +0x9C";
        if (reading.ReadsNumberMeanings)
        {
            return "Numbers: five unsigned 16-bit numbers at " + offsets +
                   ", the weight, price, damage, armor rating and level needed (" +
                   rules.Cite(OblivionPspItemRule.Numbers) + ").";
        }

        if (reading.Reads(OblivionPspItemRule.Numbers))
        {
            return "Numbers: five 16-bit numbers at " + offsets + "; the fifth is the level needed, read as unsigned (" +
                   rules.Cite(OblivionPspItemRule.Numbers) + "); the meanings of the first four: " +
                   OblivionPspItemRules.NotReadForBuild + ".";
        }

        return "Numbers: five 16-bit numbers at " + offsets + "; their meanings: " + reading.NotRead + ".";
    }

    /// <summary>The item's icon by the stored hash of its icon name (item rule 11; the 2006-11-21 icon rule).</summary>
    private static string IconLine(OblivionPspItem item, OblivionPspItemReading reading, Context context,
        OblivionPspItemCitations rules)
    {
        var icon = NameText(item.Icon.Name);
        if (context.Icons is not { } icons)
        {
            return reading.Reads(OblivionPspItemRule.Icons20061121)
                ? icon + ": this build has no icon table; its program looks icon names up in a table of its own (" +
                  rules.Cite(OblivionPspItemRule.Icons20061121) + ")."
                : icon + ": this pack has no icon table.";
        }

        var read = reading.Reads(OblivionPspItemRule.Icons);
        var hash = item.Icon.StoredHash;
        if (hash == 0)
        {
            if (reading.ReadsZeroHash)
            {
                return icon +
                       ": the icon name's hash is 0, which finds nothing, so when the inventory lists the item the game reads its picture name from address 0; what follows is not read (" +
                       rules.Cite(OblivionPspItemRule.Icons) + ").";
            }

            return read
                ? icon + ": the icon name's hash is 0; whether a hash of 0 finds a record: " +
                  OblivionPspItemRules.NotReadForBuild + "."
                : icon + ": the icon name's hash is 0; " + reading.NotRead + ".";
        }

        if (context.IconFirstByHash.TryGetValue(hash, out var record))
        {
            var target = icons.Table.Icons[record];
            var picture = target.Picture is null ? "no picture name" : "picture " + Quoted(target.Picture);
            var named = string.Create(CultureInfo.InvariantCulture,
                $"{icon}: icon record {record}, {context.IconEditorIds[record]}, {picture}");
            return read
                ? named + " (" + rules.Cite(OblivionPspItemRule.Icons) + ")."
                : named + ", the first from index 1 with its hash; which record the game takes: " + reading.NotRead + ".";
        }

        if (context.IconIndexesByHash.ContainsKey(hash))
        {
            return read
                ? icon + ": only icon record 0 holds this name, and index 0 is never taken (" +
                  rules.Cite(OblivionPspItemRule.Icons) + ")."
                : icon + ": only icon record 0 holds this name; which record the game takes: " + reading.NotRead + ".";
        }

        return read
            ? icon +
              ": no icon record has this name's hash, so when the inventory lists the item the game reads its picture name from address 0; what follows is not read (" +
              rules.Cite(OblivionPspItemRule.Icons) + ")."
            : icon + ": no icon record has this name's hash.";
    }

    private static string[] RuleTextLines(OblivionPspItem item, OblivionPspItemReading reading, Context context,
        OblivionPspItemCitations rules)
    {
        return
        [
            RuleTextLine(1, item.RuleOnEnter, reading, context, rules),
            RuleTextLine(2, item.RuleOnLeave, reading, context, rules),
            RuleTextLine(3, item.RuleOnUse, reading, context, rules)
        ];
    }

    /// <summary>One rule text: its stored value, what the runner does with it and when it runs (item rule 7).</summary>
    private static string RuleTextLine(int number, string? text, OblivionPspItemReading reading, Context context,
        OblivionPspItemCitations rules)
    {
        var head = "Rule text " + number.ToString(CultureInfo.InvariantCulture) + ": ";
        string stored;
        if (text is null)
        {
            stored = "none";
        }
        else if (text.Length == 0)
        {
            stored = "empty";
        }
        else
        {
            stored = Quoted(text);
        }

        if (!reading.Read)
        {
            return head + stored + "; when it runs: " + reading.NotRead + ".";
        }

        var missingOrShort = text is null || text.Length < ShortestRunText;
        var namesRule = text is not null && !missingOrShort && text.StartsWith(RulePrefix, StringComparison.Ordinal);
        if (!reading.ReadsRunnerTests)
        {
            // The 2006-11-21 runner was not read: what it does with a missing, short or RM_ text is not said.
            return missingOrShort || namesRule
                ? head + stored + "; what the game does with it: " + OblivionPspItemRules.NotReadForBuild + "."
                : head + stored + When(number, reading, rules);
        }

        if (missingOrShort)
        {
            var value = text is { Length: > 0 } ? stored + ", too short" : stored;
            return head + value + ", so nothing runs (" + rules.Cite(OblivionPspItemRule.RuleTexts) + ").";
        }

        if (namesRule)
        {
            var name = OblivionPspStringDatabase.Escape(text!);
            var named = context.RuleEditorIdByName.TryGetValue(text!, out var ruleEditorId)
                ? "names the rule " + name + ", record " + ruleEditorId
                : "names the rule " + name + ", which no rule of this build's table holds";
            return head + named + When(number, reading, rules);
        }

        return head + stored + When(number, reading, rules);
    }

    private static string When(int number, OblivionPspItemReading reading, OblivionPspItemCitations rules)
    {
        if (number == 1)
        {
            return "; it runs when the item is put into a slot (" + rules.Cite(OblivionPspItemRule.RuleTexts) + ").";
        }

        if (number == 2)
        {
            return "; it runs when the item leaves a slot, before the next item's rule text 1 (" +
                   rules.Cite(OblivionPspItemRule.RuleTexts) + ").";
        }

        return reading.ReadsAllRuleTextUses
            ? "; it runs on use, on a strike, on a bow hit and on a cast, as InGame says (" +
              rules.Cite(OblivionPspItemRule.RuleTexts) + ")."
            : "; it runs as InGame says; any other use: " + OblivionPspItemRules.NotReadForBuild + ".";
    }

    private static string ItemNameLine(OblivionPspItem item, OblivionPspItemReading reading,
        OblivionPspItemCitations rules)
    {
        var stored = string.Create(CultureInfo.InvariantCulture,
            $"{Escaped(item.Name.Name)}, stored hash 0x{item.Name.StoredHash:X8}.");
        return reading.Reads(OblivionPspItemRule.Lookup)
            ? stored + " The game finds an item by this hash, the first from index 1 (" +
              rules.Cite(OblivionPspItemRule.Lookup) + ")."
            : stored + " How the game finds an item: " + reading.NotRead + ".";
    }

    private static string ItemIndexLine(int position, int count, OblivionPspItemReading reading,
        OblivionPspItemCitations rules)
    {
        var stored = string.Create(CultureInfo.InvariantCulture, $"{position} of {count} in this build's item table.");
        return reading.Reads(OblivionPspItemRule.Lookup)
            ? stored + " The game addresses the item by it (" + rules.Cite(OblivionPspItemRule.Lookup) +
              "); another build may number it differently."
            : stored + " Another build may number it differently.";
    }

    private static string AssetLine(OblivionPspItem item, int position, uint? key, Context context)
    {
        if (item.Asset is not { } asset)
        {
            return "none";
        }

        var builder = new StringBuilder(Quoted(asset));
        if (key is { } folded)
        {
            builder.Append(", key ").Append(KeyText(folded));
            if (context.Strings?.Find(folded) is not null && context.StringEditorIds.TryGetValue(folded, out var text))
            {
                builder.Append(" (string record ").Append(text).Append(')');
            }
        }

        if (context.AssetUsers.TryGetValue(asset, out var users) && users.Count > 1)
        {
            var others = users.Where(user => user != position).Select(user => context.ItemEditorIds[user]).ToList();
            builder.Append("; also the asset string of ").Append(ListOf(others));
        }

        return builder.ToString();
    }

    private static string CensusEnding(OblivionPspItemReading reading, OblivionPspItemCitations rules)
    {
        return reading.Reads(OblivionPspItemRule.Census)
            ? "; no reader of it was found in the item code searched (" + rules.Cite(OblivionPspItemRule.Census) + ")."
            : "; its use: " + reading.NotRead + ".";
    }

    private static bool IsJanuaryTwin(string? label)
    {
        return string.Equals(label, January11Label, StringComparison.Ordinal) ||
               string.Equals(label, February1Label, StringComparison.Ordinal);
    }

    // ----- OPRU -----

    private static GenericEsmRecord BuildRule(int position, uint index, string? editorIdNote, Context context,
        OpakLines opak)
    {
        var loaded = context.Rules!;
        var table = loaded.Table;
        var rule = table.Rules[position];
        var reading = OblivionPspItemReading.For(context.Label, null);
        var rules = new OblivionPspItemCitations(reading.Program);
        var front = new OblivionPspItemFieldList(context.Budget);
        front.Text("Text", StoredText(rule.Text, "(none)"));
        var basis = new List<string>
        {
            rule.Text is null
                ? "Text: the text pointer at +0x24 is null."
                : string.Create(CultureInfo.InvariantCulture, $"Text: the string at +0x24 of rule record {position}.")
        };

        var details = new OblivionPspItemFieldList(context.Budget);
        details.Text("ChosenWhen", ChosenWhen(rule.Name.Name, reading, rules));
        details.Text("Name", string.Create(CultureInfo.InvariantCulture,
            $"{Escaped(rule.Name.Name)}, stored hash 0x{rule.Name.StoredHash:X8}."));
        details.Text("Index", string.Create(CultureInfo.InvariantCulture,
            $"{position} of {table.Rules.Count} in this build's rule table."));
        details.Text("Resource", ResourceLine(loaded.Source, table.Container, OblivionPspNamedTextLayout.RecordSize));
        details.Lines("ValueFindings", loaded.Findings.ValuesOf(position));
        details.Text("EditorIdNote", editorIdNote);

        var sameAsJanuary = IsJanuaryTwin(context.Label)
            ? "Its rule table holds the same 179 rules, with the same stored values, as the 2007-1-31 build's, whose program was read; that the two programs agree is not read."
            : null;
        var editorId = context.RuleEditorIds[position];
        var fields = Assemble(front, cited => HowToRead(reading, cited, sameAsJanuary), rules, basis, details,
            context.Budget, out var over);
        NoteOverBudget(opak, RuleTableField, loaded.Source, editorId, over, context.Budget);
        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(OblivionPspRecordSource.RuleDomain, index),
            RecordType = OblivionPspRecordSource.RuleRecordType,
            EditorId = editorId,
            FullName = rule.Name.Name,
            Fields = fields
        };
    }

    /// <summary>When the game takes a rule of this name (item rule 8; the 2006-11-21 rank rule; item rule 4), or null.</summary>
    private static string? ChosenWhen(string name, OblivionPspItemReading reading, OblivionPspItemCitations rules)
    {
        if (OblivionPspRuleName.TryParse(name, out var ranked))
        {
            var action = OblivionPspStringDatabase.Escape(ranked.Action);
            if (reading.Read)
            {
                var actions = OblivionPspItemRules.RankedActionsRead(reading.Program);
                var actionRead = actions is null || actions.Contains(ranked.Action);
                if (actionRead && reading.Reads(OblivionPspItemRule.Ranks))
                {
                    return "Taken when the action " + action + " runs with a skill of " + ranked.SkillRangeText + " (" +
                           rules.Cite(OblivionPspItemRule.Ranks) + ").";
                }

                if (actionRead && reading.Reads(OblivionPspItemRule.Ranks20061121))
                {
                    return "Taken when the action " + action + " runs with a skill of " + November21Range(ranked.Rank) +
                           ", by arithmetic on the division by 25 (" + rules.Cite(OblivionPspItemRule.Ranks20061121) +
                           ").";
                }
            }

            var spelling = name.Substring(RankedPrefix.Length, name.Length - RankedPrefix.Length - ranked.Action.Length - 1);
            return "Ranked " + spelling + " for the action " + action + " by its name; when it is taken: " +
                   reading.NotRead + ".";
        }

        if (string.Equals(name, NullRule, StringComparison.Ordinal) && reading.Reads(OblivionPspItemRule.Ranks))
        {
            return reading.Program == OblivionPspItemProgram.April27
                ? "Taken when the skill of a strike, a bow hit or a block, truncated, is outside 1 to 20 (" +
                  rules.Cite(OblivionPspItemRule.Ranks) + ")."
                : "Taken when a ranked action's skill, truncated, is outside 1 to 20 (" +
                  rules.Cite(OblivionPspItemRule.Ranks) + ").";
        }

        if (reading.ReadsNumberMeanings && string.Equals(name, HeavyArmourRule, StringComparison.Ordinal))
        {
            return "Run when the wearer of an armor of weight 126 or more takes damage (" +
                   rules.Cite(OblivionPspItemRule.Numbers) + ").";
        }

        if (reading.ReadsNumberMeanings && string.Equals(name, LightArmourRule, StringComparison.Ordinal))
        {
            return "Run when the wearer of an armor of weight under 126 takes damage (" +
                   rules.Cite(OblivionPspItemRule.Numbers) + ").";
        }

        return null;
    }

    /// <summary>The skill values of a rank by the 2006-11-21 division by 25 (arithmetic on the reading).</summary>
    private static string November21Range(OblivionPspRuleRank rank)
    {
        return rank switch
        {
            OblivionPspRuleRank.Novice => "0 to 24",
            OblivionPspRuleRank.Apprentice => "25 to 49",
            OblivionPspRuleRank.Journeyman => "50 to 74",
            OblivionPspRuleRank.Expert => "75 to 99",
            OblivionPspRuleRank.Master => "100 to 124",
            _ => throw new ArgumentOutOfRangeException(nameof(rank), rank, "Unknown rule rank.")
        };
    }

    // ----- OPIC -----

    private static GenericEsmRecord BuildIcon(int position, uint index, string? editorIdNote, Context context,
        OpakLines opak)
    {
        var loaded = context.Icons!;
        var table = loaded.Table;
        var icon = table.Icons[position];
        var reading = OblivionPspItemReading.For(context.Label, null);
        var rules = new OblivionPspItemCitations(reading.Program);
        var read = reading.Reads(OblivionPspItemRule.Icons);
        var hash = icon.Name.StoredHash;
        var front = new OblivionPspItemFieldList(context.Budget);
        front.Text("Picture", StoredText(icon.Picture, "No picture name."));
        var basis = new List<string>
        {
            icon.Picture is null
                ? string.Create(CultureInfo.InvariantCulture,
                    $"Picture: the picture pointer at +0x24 of icon record {position} is null.")
                : string.Create(CultureInfo.InvariantCulture, $"Picture: the string at +0x24 of icon record {position}.")
        };

        List<int> counted = [];
        if (context.Items is null)
        {
            front.Text("UsedBy", "No item table in this pack.");
        }
        else
        {
            front.Text("UsedBy", UsedBy(position, hash, read, context, counted));
            basis.Add(read
                ? "UsedBy: counted by BMT over the items' stored icon hash (+0x70), each item taking the first record from index 1 with that hash (" +
                  rules.Cite(OblivionPspItemRule.Icons) + ")."
                : "UsedBy: counted by BMT over the items' stored icon hash (+0x70); " + reading.NotRead + ".");
        }

        var details = new OblivionPspItemFieldList(context.Budget);
        details.Lines("Items", ListLines(counted.Select(item => context.ItemEditorIds[item]).ToList()));
        details.Lines("Lookup", LookupLines(position, hash, read, reading, context, rules));
        if (read)
        {
            details.Text("PictureRule",
                "The game cuts the picture name at its last '.' and compares it with case kept against the names of the loaded textures; the first equal one is drawn (" +
                rules.Cite(OblivionPspItemRule.Icons) + ").");
        }

        details.Text("Name", string.Create(CultureInfo.InvariantCulture,
            $"{Escaped(icon.Name.Name)}, stored hash 0x{hash:X8}."));
        details.Text("Index", string.Create(CultureInfo.InvariantCulture,
            $"{position} of {table.Icons.Count} in this build's icon table."));
        details.Text("Resource", ResourceLine(loaded.Source, table.Container, OblivionPspNamedTextLayout.RecordSize));
        details.Lines("ContentNotes", loaded.Findings.NotesOf(position));
        details.Lines("ValueFindings", loaded.Findings.ValuesOf(position));
        details.Text("EditorIdNote", editorIdNote);

        var sameAsJanuary = IsJanuaryTwin(context.Label)
            ? "Its icon table holds the same 94 icons, with the same stored values, as the 2007-1-31 build's, whose program was read; that the two programs agree is not read."
            : null;
        var editorId = context.IconEditorIds[position];
        var fields = Assemble(front, cited => HowToRead(reading, cited, sameAsJanuary), rules, basis, details,
            context.Budget, out var over);
        NoteOverBudget(opak, IconTableField, loaded.Source, editorId, over, context.Budget);
        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(OblivionPspRecordSource.IconDomain, index),
            RecordType = OblivionPspRecordSource.IconRecordType,
            EditorId = editorId,
            FullName = icon.Name.Name,
            Fields = fields
        };
    }

    /// <summary>
    ///     How many items take this icon record by item rule 11 (read builds) or name its hash (other builds); the items
    ///     counted go into <paramref name="counted" />.
    /// </summary>
    private static string UsedBy(int position, uint hash, bool read, Context context, List<int> counted)
    {
        var culture = CultureInfo.InvariantCulture;
        if (!read)
        {
            if (context.ItemsNamingIconHash.TryGetValue(hash, out var naming))
            {
                counted.AddRange(naming);
            }

            return counted.Count switch
            {
                0 => "No item names it.",
                1 => "1 item names it.",
                _ => string.Create(culture, $"{counted.Count} items name it.")
            };
        }

        if (position == 0)
        {
            return "No item takes it: index 0 is never taken.";
        }

        if (context.IconFirstByHash.TryGetValue(hash, out var first) && first != position)
        {
            return string.Create(culture,
                $"No item takes it: the game takes record {first} ({context.IconEditorIds[first]}) for this name.");
        }

        counted.AddRange(context.ItemsTakingIcon[position]);
        return counted.Count switch
        {
            0 => "No item names it.",
            1 => "1 item takes it.",
            _ => string.Create(culture, $"{counted.Count} items take it.")
        };
    }

    private static string[] LookupLines(int position, uint hash, bool read, OblivionPspItemReading reading,
        Context context, OblivionPspItemCitations rules)
    {
        var lines = new List<string>(2);
        var holders = context.IconIndexesByHash[hash];
        if (holders.Count > 1)
        {
            var icons = context.Icons!.Table.Icons;
            var ownName = icons[position].Name.Name;
            var sameName = holders.TrueForAll(holder =>
                string.Equals(icons[holder].Name.Name, ownName, StringComparison.Ordinal));
            var verb = holders.Count == 2 ? " both hold " : " all hold ";
            var what = sameName ? "this name" : "this name's hash";
            var stored = "Records " + JoinNumbers(holders) + verb + what;
            if (read && context.IconFirstByHash.TryGetValue(hash, out var first))
            {
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"{stored}; the game takes record {first}") +
                          " (" + rules.Cite(OblivionPspItemRule.Icons) + ").");
            }
            else
            {
                lines.Add(stored + "; which record the game takes: " + reading.NotRead + ".");
            }
        }

        if (position == 0)
        {
            lines.Add(read
                ? "Index 0 is never taken by a lookup (" + rules.Cite(OblivionPspItemRule.Icons) + ")."
                : "This is record 0; which record the game takes: " + reading.NotRead + ".");
        }

        return [.. lines];
    }

    // ----- Shared -----

    /// <summary>
    ///     The record's fields: the up-front block, HowToRead last of it (written once the record's rules are known),
    ///     then Rules and Basis, then the details.
    /// </summary>
    internal static Dictionary<string, object?> Assemble(OblivionPspItemFieldList front, Func<bool, string> howToRead,
        OblivionPspItemCitations rules, List<string> basis, OblivionPspItemFieldList details, int budget,
        out List<string> overBudget)
    {
        front.Text("HowToRead", howToRead(rules.Any));
        var head = new OblivionPspItemFieldList(budget);
        head.Lines("Rules", rules.Lines());
        head.Lines("Basis", basis);
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
        overBudget = [];
        foreach (var part in new[] { front, head, details })
        {
            foreach (var (field, value) in part.Items)
            {
                fields[field] = value;
            }

            overBudget.AddRange(part.OverBudget);
        }

        return fields;
    }

    /// <summary>
    ///     HowToRead: for a read build, the reading sentence when the record cites a rule, else the stored-values sentence;
    ///     for any other build, that its program was not read (or was read for another item layout), with the measured
    ///     sentence of the 2007-1-11 and 2007-2-1 tables when given.
    /// </summary>
    internal static string HowToRead(OblivionPspItemReading reading, bool cited, string? sameAsJanuary)
    {
        if (reading.Read)
        {
            return cited
                ? FieldWords + " What this record says the game does was read in the " + reading.Label +
                  " program; each rule's mark in Rules says whether one reader or two read it. Basis names the stored fields behind the lines above."
                : FieldWords + " This record states stored values only.";
        }

        var text = reading.Program == OblivionPspItemProgram.None
            ? FieldWords + " This build's program was not read: the record states stored values only."
            : FieldWords + " This build's program was read for another item layout: the record states stored values only.";
        return sameAsJanuary is null ? text : text + " " + sameAsJanuary;
    }

    private static void NoteOverBudget(OpakLines opak, string field, OblivionPspBlockPayload source, string editorId,
        List<string> overBudget, int budget)
    {
        if (overBudget.Count == 0)
        {
            return;
        }

        opak.Add(field, source.MemberIndex, string.Create(CultureInfo.InvariantCulture,
            $"The record {editorId} holds fields over their budget of {budget:N0} characters: {string.Join(", ", overBudget)}."));
    }

    private static string ResourceLine(OblivionPspBlockPayload source, OblivionPspBlockResource container,
        int recordSize)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{source.MemberName} resource {source.ResourceOrdinal} ({source.Wrapper.TypeName}): type word 0x{container.TypeWord:X4}, {source.Payload.Length:N0} bytes, a block of {container.BlockLength:N0} bytes, {container.Fixups.Count:N0} pairs, {recordSize}-byte records.");
    }

    /// <summary>A stored text as an up-front value: escaped, <c>(empty)</c>, or <paramref name="none" /> for a null pointer.</summary>
    private static string StoredText(string? text, string none)
    {
        if (text is null)
        {
            return none;
        }

        return text.Length == 0 ? "(empty)" : OblivionPspStringDatabase.Escape(text);
    }

    /// <summary>A name as a sentence shows it: escaped, or <c>(empty)</c>.</summary>
    private static string NameText(string name)
    {
        return name.Length == 0 ? "(empty)" : OblivionPspStringDatabase.Escape(name);
    }

    private static string Escaped(string text)
    {
        return OblivionPspStringDatabase.Escape(text);
    }

    private static string Quoted(string text)
    {
        return "\"" + OblivionPspStringDatabase.Escape(text) + "\"";
    }

    private static string KeyText(uint key)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{key:X8}");
    }

    /// <summary>EditorIDs joined, at most <see cref="ItemListLimit" />, then how many more.</summary>
    private static string ListOf(List<string> editorIds)
    {
        if (editorIds.Count <= ItemListLimit)
        {
            return JoinWords(editorIds);
        }

        var shown = editorIds.Take(ItemListLimit).ToList();
        shown.Add(string.Create(CultureInfo.InvariantCulture, $"{editorIds.Count - ItemListLimit} more"));
        return JoinWords(shown);
    }

    /// <summary>One line per EditorID, at most <see cref="ItemListLimit" />, then <c>and n more</c>.</summary>
    private static string[] ListLines(List<string> editorIds)
    {
        if (editorIds.Count <= ItemListLimit)
        {
            return [.. editorIds];
        }

        var lines = editorIds.Take(ItemListLimit).ToList();
        lines.Add(string.Create(CultureInfo.InvariantCulture, $"and {editorIds.Count - ItemListLimit} more"));
        return [.. lines];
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

    private static string JoinNumbers(List<int> numbers)
    {
        return JoinWords(numbers.Select(static number => number.ToString(CultureInfo.InvariantCulture)).ToList());
    }

    /// <summary>The up-front ShownName, its Basis line, the text found (null when none) and the key folded (null when none).</summary>
    private sealed record ShownName(string UpFront, string Basis, string? Text, uint? Key);

    /// <summary>A read table, the payload it came from and its findings by record.</summary>
    private sealed record Loaded<T>(T Table, OblivionPspBlockPayload Source, RecordFindings Findings);

    /// <summary>A table's findings: by record (the record whose block range holds the finding's offset), or outside every record.</summary>
    private sealed class RecordFindings
    {
        private readonly Dictionary<int, List<string>> _values = new();
        private readonly Dictionary<int, List<string>> _notes = new();

        public List<string> Outside { get; } = [];

        public static RecordFindings Of(IReadOnlyList<OblivionPspFinding> findings, int arrayStart, int count,
            int recordSize)
        {
            var result = new RecordFindings();
            foreach (var finding in findings)
            {
                var relative = (long)finding.BlockOffset - arrayStart;
                if (relative < 0 || relative >= (long)count * recordSize)
                {
                    result.Outside.Add(finding.Text);
                    continue;
                }

                var record = (int)(relative / recordSize);
                var target = finding.Class == OblivionPspFindingClass.ContentNote ? result._notes : result._values;
                if (!target.TryGetValue(record, out var list))
                {
                    list = [];
                    target[record] = list;
                }

                list.Add(finding.Text);
            }

            return result;
        }

        public string[] ValuesOf(int record)
        {
            return _values.TryGetValue(record, out var list) ? [.. list] : [];
        }

        public string[] NotesOf(int record)
        {
            return _notes.TryGetValue(record, out var list) ? [.. list] : [];
        }
    }

    /// <summary>The lines of the OPAK fields, by field and member, in the order added.</summary>
    private sealed class OpakLines
    {
        private readonly List<(string Field, int Member, string Line)> _lines = [];

        public void Add(string field, int member, string line)
        {
            _lines.Add((field, member, line));
        }

        /// <summary>One field per member and type, its lines in the order added, bounded by the budget.</summary>
        public void AddTo(OblivionPspMemberFields memberFields, int budget)
        {
            foreach (var field in OpakFields)
            {
                var members = new List<int>();
                var byMember = new Dictionary<int, List<string>>();
                foreach (var (lineField, member, line) in _lines)
                {
                    if (!string.Equals(lineField, field, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (!byMember.TryGetValue(member, out var list))
                    {
                        list = [];
                        byMember[member] = list;
                        members.Add(member);
                    }

                    list.Add(line);
                }

                foreach (var member in members)
                {
                    memberFields.Add(member, field, OblivionPspItemFieldList.Bounded(field, byMember[member], budget, out _));
                }
            }
        }
    }

    /// <summary>What every record of one pack needs: the tables, the strings, the EditorIDs and the joins.</summary>
    private sealed class Context
    {
        public required Loaded<OblivionPspItemResource>? Items { get; init; }

        public required Loaded<OblivionPspRuleResource>? Rules { get; init; }

        public required Loaded<OblivionPspIconResource>? Icons { get; init; }

        public required OblivionPspStringDatabase? Strings { get; init; }

        public required IReadOnlyDictionary<uint, string> StringEditorIds { get; init; }

        public required string? Label { get; init; }

        public required int Budget { get; init; }

        public required string[] ItemEditorIds { get; init; }

        public required string[] RuleEditorIds { get; init; }

        public required string[] IconEditorIds { get; init; }

        /// <summary>The pack's journal and its joins (OPJE records and the items' Description).</summary>
        public OblivionPspJournalLinks? Journal { get; init; }

        /// <summary>A stored rule name (ordinal) to its OPRU EditorID; the first record wins.</summary>
        public Dictionary<string, string> RuleEditorIdByName { get; } = new(StringComparer.Ordinal);

        /// <summary>An asset string (ordinal) to the items that store it, array order.</summary>
        public Dictionary<string, List<int>> AssetUsers { get; } = new(StringComparer.Ordinal);

        /// <summary>A stored icon hash to the first icon record from index 1 that holds it (item rule 11's lookup).</summary>
        public Dictionary<uint, int> IconFirstByHash { get; } = new();

        /// <summary>A stored icon hash to every icon record that holds it, record 0 included, array order.</summary>
        public Dictionary<uint, List<int>> IconIndexesByHash { get; } = new();

        /// <summary>A stored icon hash to the items whose icon name stores it, array order.</summary>
        public Dictionary<uint, List<int>> ItemsNamingIconHash { get; } = new();

        /// <summary>Per icon record, the items whose lookup gives it (a hash of 0 takes none).</summary>
        public List<int>[] ItemsTakingIcon { get; private set; } = [];

        /// <summary>Builds every join once; each loop is bounded by a table's count.</summary>
        public void BuildJoins()
        {
            if (Rules is { } rules)
            {
                for (var position = 0; position < rules.Table.Rules.Count; position++)
                {
                    RuleEditorIdByName.TryAdd(rules.Table.Rules[position].Name.Name, RuleEditorIds[position]);
                }
            }

            var icons = Icons?.Table.Icons ?? [];
            for (var position = 0; position < icons.Count; position++)
            {
                var hash = icons[position].Name.StoredHash;
                if (!IconIndexesByHash.TryGetValue(hash, out var holders))
                {
                    holders = [];
                    IconIndexesByHash[hash] = holders;
                }

                holders.Add(position);
                if (position > 0)
                {
                    IconFirstByHash.TryAdd(hash, position);
                }
            }

            ItemsTakingIcon = new List<int>[icons.Count];
            for (var position = 0; position < ItemsTakingIcon.Length; position++)
            {
                ItemsTakingIcon[position] = [];
            }

            var items = Items?.Table.Items ?? [];
            for (var position = 0; position < items.Count; position++)
            {
                var item = items[position];
                if (item.Asset is { } asset)
                {
                    if (!AssetUsers.TryGetValue(asset, out var users))
                    {
                        users = [];
                        AssetUsers[asset] = users;
                    }

                    users.Add(position);
                }

                var hash = item.Icon.StoredHash;
                if (!ItemsNamingIconHash.TryGetValue(hash, out var naming))
                {
                    naming = [];
                    ItemsNamingIconHash[hash] = naming;
                }

                naming.Add(position);
                if (hash != 0 && IconFirstByHash.TryGetValue(hash, out var taken))
                {
                    ItemsTakingIcon[taken].Add(position);
                }
            }
        }
    }
}
