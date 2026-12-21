using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Synthesizes browsable records from one Oblivion PSP (cancelled) UMD, an extracted tree or
///     the image itself (<c>.iso</c>, or the <c>.chd</c> the corpus stores): one record per entry
///     of the <c>GR.ARC</c> data pack, then one record per key of the pack's string database, then
///     one record per template member (<c>OPTM</c>) and one per placed spawner (<c>OPAC</c>), then one record per item
///     (<c>OPIT</c>), rule (<c>OPRU</c>) and icon (<c>OPIC</c>) of the pack's item, rule and icon tables, then one record
///     per entry of the pack's <c>journaldata.xml</c> (<c>OPJE</c>).
///     <para>
///         Identity is a hash of the ENTRY NAME, never its table position, because the point of
///         this title is the cross-build diff: seven dated betas survive, and the same resource
///         moves position between them as the pack is rebuilt. Hashing the name makes
///         <c>diff</c> between two staged builds compare like with like, so a record that changed
///         size shows up as a changed record rather than as a deletion plus an insertion.
///     </para>
///     <para>
///         The pack is read through <see cref="OblivionPspPackSource" /> where it is stored rather
///         than through the mounted filesystem. The entry records need only its header, record table
///         and name table, which together are a few kilobytes, plus 12 bytes of each entry. The string
///         records need the read string database and the id names of its keys, which are found by
///         scanning the WHOLE pack and, for an install, its boot file for runs of name characters
///         (the boot file's bytes are searched as data: no instruction is decoded). So the first load
///         of a pack in a process reads the whole pack once when its read database has keys (a retail
///         pack reaches 216 MB); a later load of the same pack and boot file takes the names from the
///         process's cache, and a pack without a read database is not scanned. The template and spawner
///         records need every member whose name starts with a template prefix or that opens with a class
///         registry chunk, each read whole once per load by the strict entry reader
///         (<see cref="OblivionPspActorSet" />) and released when the records are made. The item, rule and icon records
///         need every entry-shaped member read whole once more, by the block resource scan
///         (<see cref="OblivionPspBlockResourceScan" />), which keeps only the block resources' payloads.
///         The journal entry records need the one member <c>journaldata.xml</c>, read whole once, at most 1 MiB
///         (<see cref="OblivionPspJournalSource" />).
///         In an image those bytes are read through the image's window over the pack's sectors, so an
///         image and the tree extracted from it give the same records.
///     </para>
///     <para>
///         Last come one record per distinct conversation (<c>OPCV</c>) and one per distinct quest (<c>OPQU</c>)
///         (<see cref="OblivionPspTalkRecords" />), read from the same block resource scan's conversation and quest
///         payloads; the scan's payload copies, the read resources and their content keys are released when the records
///         are made.
///     </para>
/// </summary>
internal static class OblivionPspRecordSource
{
    /// <summary>The single reserved domain byte for Oblivion PSP records.</summary>
    public const byte Domain = 0x4F;

    /// <summary>The record signature used for a pack entry.</summary>
    public const string PackEntryRecordType = "OPAK";

    /// <summary>
    ///     The domain byte of a string record: one per key of the pack's read string database, its index
    ///     the key's low 24 bits. No other record source uses it.
    /// </summary>
    public const byte StringDomain = 0x70;

    /// <summary>The record signature used for one key of a string database.</summary>
    public const string StringRecordType = "OPST";

    /// <summary>
    ///     The EditorID prefix of a string record whose key's id name is not taken: <c>Sdb_</c> and the key
    ///     as eight upper-case hex digits.
    /// </summary>
    public const string KeyEditorIdPrefix = "Sdb_";

    /// <summary>
    ///     The domain byte of a placed spawner record: its index is <see cref="ClassicNameHash.Of" /> of
    ///     <c>&lt;zone member name&gt;/&lt;entity GUID&gt;</c>, 24 bits. No other record source uses it.
    /// </summary>
    public const byte ActorDomain = 0x6E;

    /// <summary>The record signature used for a placed spawner.</summary>
    public const string ActorRecordType = "OPAC";

    /// <summary>
    ///     The domain byte of a template member record: its index is the index of its member's entry record. No
    ///     other record source uses it.
    /// </summary>
    public const byte TemplateDomain = 0x6F;

    /// <summary>The record signature used for a template member.</summary>
    public const string TemplateRecordType = "OPTM";

    /// <summary>
    ///     The domain byte of an item record: its index is <see cref="ClassicNameHash.Of" /> of the stored item name, 24
    ///     bits. No other record source uses it.
    /// </summary>
    public const byte ItemDomain = 0x73;

    /// <summary>The record signature used for an item.</summary>
    public const string ItemRecordType = "OPIT";

    /// <summary>The domain byte of a rule record: its index is the hash of the stored rule name.</summary>
    public const byte RuleDomain = 0x74;

    /// <summary>The record signature used for a rule.</summary>
    public const string RuleRecordType = "OPRU";

    /// <summary>
    ///     The domain byte of an icon record: its index is the hash of the stored icon name, with <c>#k</c> after the
    ///     k-th record of a name the table holds again.
    /// </summary>
    public const byte IconDomain = 0x75;

    /// <summary>The record signature used for an icon.</summary>
    public const string IconRecordType = "OPIC";

    /// <summary>
    ///     The domain byte of a journal entry record: its index is <see cref="ClassicNameHash.Of" /> of the entry's stored
    ///     ITEMNAME in <c>journaldata.xml</c>, with <c>#k</c> after the k-th entry of a name, 24 bits. No other record source
    ///     uses it.
    /// </summary>
    public const byte JournalDomain = 0x6D;

    /// <summary>The record signature used for a journal entry.</summary>
    public const string JournalRecordType = "OPJE";

    /// <summary>
    ///     The domain byte of a conversation record: its index is <see cref="ClassicNameHash.Of" /> of the stored name,
    ///     or <c>name#k</c> for the k-th content of a name, 24 bits. No other record source uses it.
    /// </summary>
    public const byte ConversationDomain = 0x71;

    /// <summary>The record signature used for a conversation.</summary>
    public const string ConversationRecordType = "OPCV";

    /// <summary>The domain byte of a quest record, indexed as a conversation record is. No other record source uses it.</summary>
    public const byte QuestDomain = 0x72;

    /// <summary>The record signature used for a quest.</summary>
    public const string QuestRecordType = "OPQU";

    /// <summary>The pack's name inside the UMD tree's <c>USRDIR</c>.</summary>
    public const string PackFileName = "GR.ARC";

    /// <summary>How many bytes are sniffed to classify an entry's payload.</summary>
    private const int SniffLength = 12;

    /// <summary>
    ///     The string record field that holds the key as text (<c>0x01E0D3BC</c>): a uint between 0x10000 and
    ///     0x10000000 would be shown as a FormID.
    /// </summary>
    private const string KeyField = "Key";

    /// <summary>The string record field that holds the key's single id name.</summary>
    private const string IdNameField = "IdName";

    /// <summary>The string record field that holds the stored text.</summary>
    private const string TextField = "Text";

    /// <summary>
    ///     The string record field that holds the text escaped on one line, present only when the escape changes it: a
    ///     unit such as 0x0D is invisible in <c>show</c>, <c>list</c> and <c>diff</c>.
    /// </summary>
    private const string TextEscapedField = "TextEscaped";

    /// <summary>The words that end the read member's status when its keys are the string records.</summary>
    private const string ReadRecordsTail = "; the OPST records";

    private const uint RenderWareLibrary36 = 0x1802FFFF;
    private const uint RenderWareLibrary37 = 0x1C020065;

    /// <summary>
    ///     Reads the pack of the install at <paramref name="installRoot" /> and appends one record
    ///     per entry, then one <see cref="StringRecordType" /> record per key of the pack's read
    ///     string database, in the database's table order, then one <see cref="TemplateRecordType" /> record
    ///     per template member and one <see cref="ActorRecordType" /> record per placed spawner
    ///     (<see cref="OblivionPspActorRecords" />), then the <see cref="ItemRecordType" />,
    ///     <see cref="RuleRecordType" /> and <see cref="IconRecordType" /> records, and one
    ///     <see cref="JournalRecordType" /> record per entry of <c>journaldata.xml</c>
    ///     (<see cref="OblivionPspItemRecords" />). The root is the extracted tree's
    ///     directory, the UMD image that IS the install (a file, which
    ///     <c>ClassicSourceProbe.TryDetectDiscInstall</c> admitted), whose pack is read inside it at
    ///     the same path, or the pack's own file (no boot file is then read for names). An install
    ///     with no pack leaves the collection empty rather than throwing: the analyzer runs on
    ///     whatever a staged build actually ships. A refused string database, or two keys whose low
    ///     24 bits are equal, make no string record and leave the entry records: the string member's
    ///     <c>Strings</c> field says why. Two placed spawners whose identities share a record index throw, as two
    ///     entry names do, and so do two item, rule or icon names of one table and two journal entry identities.
    ///     <para>
    ///         Then one <see cref="ConversationRecordType" /> record per distinct conversation and one
    ///         <see cref="QuestRecordType" /> record per distinct quest (<see cref="OblivionPspTalkRecords" />); two
    ///         conversation or quest identities of one record index throw the same way.
    ///     </para>
    /// </summary>
    public static void Populate(
        string installRoot, RecordCollection records, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(installRoot);
        ArgumentNullException.ThrowIfNull(records);
        cancellationToken.ThrowIfCancellationRequested();

        using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, installRoot);
        if (pack is null)
        {
            return;
        }

        var strings = OblivionPspStringDatabases.Load(pack, cancellationToken);
        var entryNames = EntryNamesByEditorId(pack.Archive.Entries);
        var texts = BuildStringRecords(strings, entryNames, out var indexClash);
        var statuses = MemberStatuses(strings, indexClash);
        var textsByIdName = StringsByIdName(texts);
        var memberFields = new OblivionPspMemberFields();
        var actors = OblivionPspActorSet.Load(pack, cancellationToken);
        var actorRecords = OblivionPspActorRecords.Build(actors, strings.Read,
            OblivionPspPersistentStreamTable.Retail.Match(pack.Archive)?.Build, TakenEditorIds(entryNames, texts),
            memberFields);
        var scan = OblivionPspBlockResourceScan.Scan(pack, cancellationToken);
        var journal = OblivionPspJournalSource.Load(pack, cancellationToken);
        var itemRecords = OblivionPspItemRecords.Build(scan, strings.Read, StringEditorIdsByKey(strings, texts),
            OblivionPspPersistentStreamTable.Retail.Match(pack.Archive)?.Build,
            EditorIdOwners(entryNames, texts, actorRecords), memberFields, journal);

        var talk = OblivionPspTalkResources.Load(scan, strings, cancellationToken);
        var talkRecords = OblivionPspTalkRecords.Build(talk,
            OblivionPspPersistentStreamTable.Retail.Match(pack.Archive)?.Build,
            TalkTakenEditorIds(entryNames, texts, actorRecords, itemRecords), memberFields);

        var seen = new Dictionary<uint, string>();
        Span<byte> sniff = stackalloc byte[SniffLength];

        foreach (var entry in pack.Archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var formId = ClassicFormIdScheme.Compose(Domain, ClassicNameHash.Of(entry.Name, 24));
            if (seen.TryGetValue(formId, out var clash))
            {
                throw new InvalidOperationException(
                    $"Oblivion PSP pack entries '{clash}' and '{entry.Name}' hash to the same record id " +
                    $"0x{formId:X8}; the name hash must be widened rather than renumbered.");
            }

            seen[formId] = entry.Name;
            records.GenericRecords.Add(
                BuildEntryRecord(entry, Classify(pack, entry, sniff), formId, statuses, textsByIdName, memberFields));
        }

        records.GenericRecords.AddRange(texts);
        records.GenericRecords.AddRange(actorRecords);
        records.GenericRecords.AddRange(itemRecords);
        records.GenericRecords.AddRange(talkRecords);
    }

    /// <summary>
    ///     The EditorIDs of the entry, string, template, spawner, item, rule, icon and journal entry records, ignoring
    ///     case: a conversation or quest record whose EditorID is one of them takes its record index instead.
    /// </summary>
    private static HashSet<string> TalkTakenEditorIds(Dictionary<string, string> entryNames,
        List<GenericEsmRecord> texts, IReadOnlyList<GenericEsmRecord> actorRecords,
        IReadOnlyList<GenericEsmRecord> itemRecords)
    {
        var taken = TakenEditorIds(entryNames, texts);
        foreach (var record in actorRecords.Concat(itemRecords))
        {
            if (record.EditorId is { } editorId)
            {
                taken.Add(editorId);
            }
        }

        return taken;
    }

    /// <summary>The name of every pack entry by its record's EditorID, ignoring case; the first entry wins.</summary>
    private static Dictionary<string, string> EntryNamesByEditorId(IReadOnlyList<OblivionPspArchiveEntry> entries)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            names.TryAdd(ClassicRecordNaming.ToEditorId(entry.Name), entry.Name);
        }

        return names;
    }

    /// <summary>
    ///     The EditorIDs of the entry and string records, ignoring case: a placed spawner record whose short EditorID is
    ///     one of them takes the whole GUID instead.
    /// </summary>
    private static HashSet<string> TakenEditorIds(Dictionary<string, string> entryNames, List<GenericEsmRecord> texts)
    {
        var taken = new HashSet<string>(entryNames.Keys, StringComparer.OrdinalIgnoreCase);
        foreach (var text in texts)
        {
            if (text.EditorId is { } editorId)
            {
                taken.Add(editorId);
            }
        }

        return taken;
    }

    /// <summary>
    ///     Every EditorID of the entry, string, template and spawner records, ignoring case, with the words that name its
    ///     record (<c>the OPST record item_elven_longsword</c>); the first record wins. The item, rule and icon records
    ///     check theirs against these.
    /// </summary>
    private static Dictionary<string, string> EditorIdOwners(Dictionary<string, string> entryNames,
        List<GenericEsmRecord> texts, IReadOnlyList<GenericEsmRecord> actorRecords)
    {
        var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var editorId in entryNames.Keys)
        {
            owners.TryAdd(editorId, "the " + PackEntryRecordType + " record " + editorId);
        }

        foreach (var record in texts.Concat(actorRecords))
        {
            if (record.EditorId is { } editorId)
            {
                owners.TryAdd(editorId, "the " + record.RecordType + " record " + editorId);
            }
        }

        return owners;
    }

    /// <summary>
    ///     The EditorID of the string record of each key of the read database: the string records are made one per entry,
    ///     in the database's entry order, so the two lists pair by position. Empty when no string record was made.
    /// </summary>
    private static Dictionary<uint, string> StringEditorIdsByKey(OblivionPspStringDatabases strings,
        List<GenericEsmRecord> texts)
    {
        var byKey = new Dictionary<uint, string>();
        if (strings.Read is not { } database || texts.Count != database.Entries.Count)
        {
            return byKey;
        }

        for (var position = 0; position < texts.Count; position++)
        {
            if (texts[position].EditorId is { } editorId)
            {
                byKey.TryAdd(database.Entries[position].Key, editorId);
            }
        }

        return byKey;
    }

    /// <summary>
    ///     The string records of the read database, in its table order (key order in the five later builds, stored order
    ///     in the June 2006 <c>String.db</c>). None when no database was read, or when two keys share their low 24 bits:
    ///     their records would share a FormID, so <paramref name="indexClash" /> names the first such pair for the read
    ///     member's <c>Strings</c> field instead (no retail build has one).
    /// </summary>
    private static List<GenericEsmRecord> BuildStringRecords(
        OblivionPspStringDatabases strings, Dictionary<string, string> entryNames, out string? indexClash)
    {
        indexClash = null;
        var texts = new List<GenericEsmRecord>();
        if (strings.Read is not { } database || strings.Names is not { } names)
        {
            return texts;
        }

        var keysByIndex = new Dictionary<uint, uint>();
        foreach (var entry in database.Entries)
        {
            var index = entry.Key & ClassicFormIdScheme.MaxIndex;
            if (keysByIndex.TryGetValue(index, out var earlier))
            {
                indexClash = string.Create(CultureInfo.InvariantCulture,
                    $"not shown as records: keys 0x{earlier:X8} and 0x{entry.Key:X8} share the record index 0x{index:X6}");
                return texts;
            }

            keysByIndex[index] = entry.Key;
        }

        var editorIds = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in database.Entries)
        {
            var record = BuildStringRecord(entry, database.Name, names, entryNames, editorIds);
            editorIds.TryAdd(record.EditorId!, entry.Key);
            texts.Add(record);
        }

        return texts;
    }

    /// <summary>
    ///     One string record. FormID: <see cref="StringDomain" /> and the key's low 24 bits. EditorID: the key's single
    ///     id name, unless it starts with <see cref="KeyEditorIdPrefix" />, equals a pack entry's EditorID or equals an
    ///     earlier string's EditorID (each ignoring case, so that <c>show</c>, which takes the first record whose EditorID
    ///     equals the request ignoring case, reaches every record); else <see cref="KeyEditorIdPrefix" /> and the key.
    ///     FULL name: the text on one line, none when that is empty. Fields, in this order: Key, IdName (whenever the key
    ///     has a single name), IdNameStatus, IdNameCandidates (several names), EditorIdNote (a name not taken), Text,
    ///     TextEscaped (only when the text holds a backslash or a unit below 0x20: the same text with those units escaped,
    ///     as <c>OblivionPspStringDatabase.Escape</c> writes it), Length and Offset (UTF-16 units), KeysAtOffset, File (the
    ///     member read).
    /// </summary>
    private static GenericEsmRecord BuildStringRecord(OblivionPspStringEntry entry, string member,
        OblivionPspStringNames names, Dictionary<string, string> entryNames, Dictionary<string, uint> editorIds)
    {
        var keyName = names.For(entry.Key);
        var idName = keyName?.Name;
        var note = idName is null ? null : EditorIdNote(idName, entryNames, editorIds);
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [KeyField] = KeyText(entry.Key)
        };
        if (idName is not null)
        {
            fields[IdNameField] = idName;
        }

        fields["IdNameStatus"] = IdNameStatus(keyName, names);
        if (keyName is { Name: null, CandidateCount: > 1 })
        {
            fields["IdNameCandidates"] = Candidates(keyName);
        }

        if (note is not null)
        {
            fields["EditorIdNote"] = note;
        }

        fields[TextField] = entry.Text;
        var escaped = OblivionPspStringDatabase.Escape(entry.Text);
        if (!ReferenceEquals(escaped, entry.Text))
        {
            fields[TextEscapedField] = escaped;
        }

        fields["Length"] = entry.Text.Length;
        fields["Offset"] = entry.Offset;
        fields["KeysAtOffset"] = entry.KeysAtOffset;
        fields["File"] = member;

        var summary = ClassicRecordNaming.Summarize(entry.Text);
        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(StringDomain, entry.Key & ClassicFormIdScheme.MaxIndex),
            RecordType = StringRecordType,
            EditorId = idName is not null && note is null ? idName : KeyEditorId(entry.Key),
            FullName = summary.Length == 0 ? null : summary,
            Fields = fields
        };
    }

    /// <summary>
    ///     Why a key's single id name is not its EditorID, or null when it is: the name has the form of a key EditorID, is
    ///     a pack entry's EditorID, or is an earlier string's EditorID (each ignoring case).
    /// </summary>
    private static string? EditorIdNote(
        string idName, Dictionary<string, string> entryNames, Dictionary<string, uint> editorIds)
    {
        if (idName.StartsWith(KeyEditorIdPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return "the name has the form of a key EditorID";
        }

        if (entryNames.TryGetValue(idName, out var entryName))
        {
            return $"the pack entry '{entryName}' has this EditorID";
        }

        return editorIds.TryGetValue(idName, out var earlier)
            ? string.Create(CultureInfo.InvariantCulture, $"the string 0x{earlier:X8} has this EditorID, ignoring case")
            : null;
    }

    /// <summary>
    ///     Where the key's single id name was found, how many names hash to the key, or that none does; an input whose
    ///     names are the pack's only says why.
    /// </summary>
    private static string IdNameStatus(OblivionPspKeyName? keyName, OblivionPspStringNames names)
    {
        var culture = CultureInfo.InvariantCulture;
        if (keyName is { Name: not null })
        {
            return keyName.Places switch
            {
                OblivionPspNamePlaces.Pack => "one stored name hashes to this key; found in the pack",
                OblivionPspNamePlaces.BootFile => string.Create(culture,
                    $"one stored name hashes to this key; found in the boot file ({names.BootName})"),
                _ => string.Create(culture,
                    $"one stored name hashes to this key; found in the pack and in the boot file ({names.BootName})")
            };
        }

        if (keyName is { CandidateCount: > 1 })
        {
            return keyName.CandidateCount > OblivionPspStringNames.CandidateListLimit
                ? string.Create(culture,
                    $"several stored names hash to this key: more than {OblivionPspStringNames.CandidateListLimit}")
                : string.Create(culture, $"several stored names hash to this key: {keyName.CandidateCount}");
        }

        return names.BootState switch
        {
            OblivionPspBootFileState.Read =>
                NoName(string.Create(culture, $"the pack or the boot file ({names.BootName})")),
            OblivionPspBootFileState.NoInstall =>
                NoName("the pack") + " (names from the pack only: this input has no boot file)",
            OblivionPspBootFileState.Absent =>
                NoName("the pack") +
                " (names from the pack only: the install holds no PSP_GAME/SYSDIR/EBOOT.BIN or BOOT.BIN)",
            _ => NoName("the pack") + string.Create(culture,
                $" (names from the pack only: the boot file is {names.BootBytes} bytes and the reader stops at {OblivionPspPackSource.MaximumBootFileBytes / (1024 * 1024)} MiB)")
        };
    }

    /// <summary>The status of a key no stored name of the searched lengths hashes to, in the places searched.</summary>
    private static string NoName(string places)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"no stored name of {OblivionPspStringNames.MinimumNameLength} to {OblivionPspStringNames.MaximumNameLength} characters in {places} hashes to this key");
    }

    /// <summary>The names that hash to a key, in ordinal order, joined; " ..." when more were found than are listed.</summary>
    private static string Candidates(OblivionPspKeyName keyName)
    {
        var listed = string.Join(", ", keyName.Candidates);
        return keyName.CandidateCount > keyName.Candidates.Count ? listed + " ..." : listed;
    }

    /// <summary>A key as a record shows it: <c>0x</c> and eight upper-case hex digits.</summary>
    private static string KeyText(uint key)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{key:X8}");
    }

    /// <summary>The EditorID of a string record whose key's id name is not taken.</summary>
    private static string KeyEditorId(uint key)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{KeyEditorIdPrefix}{key:X8}");
    }

    /// <summary>
    ///     Each string member's status by its entry's index: the reader's own; when the read member's keys made no records
    ///     (a shared index), its last words (<c>; the OPST records</c>) are replaced by the shared-index clause.
    /// </summary>
    private static Dictionary<int, string> MemberStatuses(OblivionPspStringDatabases strings, string? indexClash)
    {
        var statuses = new Dictionary<int, string>();
        foreach (var member in strings.Members)
        {
            statuses[member.Entry.Index] = indexClash is not null && member.State == OblivionPspStringMemberState.Read
                ? WithoutRecordsTail(member.Status) + "; " + indexClash
                : member.Status;
        }

        return statuses;
    }

    /// <summary>The read member's status without the words that say its keys are the string records.</summary>
    private static string WithoutRecordsTail(string status)
    {
        return status.EndsWith(ReadRecordsTail, StringComparison.Ordinal) ? status[..^ReadRecordsTail.Length] : status;
    }

    /// <summary>The string records by id name, ignoring case, for the names that exactly one string record holds.</summary>
    private static Dictionary<string, GenericEsmRecord> StringsByIdName(List<GenericEsmRecord> texts)
    {
        var byName = new Dictionary<string, GenericEsmRecord>(StringComparer.OrdinalIgnoreCase);
        var repeated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var text in texts)
        {
            if (text.Fields.TryGetValue(IdNameField, out var value) && value is string idName &&
                !byName.TryAdd(idName, text))
            {
                repeated.Add(idName);
            }
        }

        foreach (var idName in repeated)
        {
            byName.Remove(idName);
        }

        return byName;
    }

    /// <summary>
    ///     Builds the record form of one pack entry. A string member's record carries <c>Strings</c>, what became of
    ///     it. An entry whose EditorID equals, ignoring case, the id name of exactly one string record carries that
    ///     string's <c>StringKey</c> and <c>StringText</c>, and <c>StringTextEscaped</c> when the string carries
    ///     <c>TextEscaped</c>. Measured on the retail builds: such names are the entries'
    ///     own (zones such as Rhalta_2, test rooms, armours) and the texts read as the entries' display names
    ///     ("Rhalta Zone 2", "Elven Armour"); that the game shows that text for the entry is Inferred, not read.
    ///     Last come the fields other readers add to the entry (<paramref name="memberFields" />), in the order
    ///     they were added: <c>Template</c> on a template member, <c>Actors</c> on a member that holds placed
    ///     spawners or that the spawner reader notes.
    /// </summary>
    private static GenericEsmRecord BuildEntryRecord(OblivionPspArchiveEntry entry, string kind, uint formId,
        Dictionary<int, string> statuses, Dictionary<string, GenericEsmRecord> stringsByIdName,
        OblivionPspMemberFields memberFields)
    {
        var editorId = ClassicRecordNaming.ToEditorId(entry.Name);
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Index"] = entry.Index,
            ["Offset"] = entry.Offset,
            ["Size"] = entry.Size,
            ["Kind"] = kind
        };

        // Zero-length entries are legal and interesting: the community repack of the February 2007
        // disc truncated Hub_5_Demo to nothing while keeping its record.
        if (entry.Size == 0)
        {
            fields["Empty"] = true;
        }

        if (statuses.TryGetValue(entry.Index, out var status))
        {
            fields["Strings"] = status;
        }

        if (stringsByIdName.TryGetValue(editorId, out var text))
        {
            fields["StringKey"] = text.Fields[KeyField];
            fields["StringText"] = text.Fields[TextField];
            if (text.Fields.TryGetValue(TextEscapedField, out var escaped))
            {
                fields["StringTextEscaped"] = escaped;
            }
        }

        foreach (var (name, value) in memberFields.For(entry.Index))
        {
            fields[name] = value;
        }

        return OblivionPspRecordLinks.Attach(new GenericEsmRecord
        {
            FormId = formId,
            RecordType = PackEntryRecordType,
            EditorId = editorId,
            FullName = entry.Name,
            Fields = fields
        }, new OblivionPspRecordLinks
        {
            TemplateRecordId = fields.ContainsKey(OblivionPspActorRecords.TemplateField)
                ? ClassicFormIdScheme.Compose(TemplateDomain, ClassicFormIdScheme.IndexOf(formId))
                : null
        });
    }

    /// <summary>
    ///     Classifies a payload from its first bytes, falling back to the name's extension for the
    ///     formats that carry no magic. Most entries in the 2007 builds are RenderWare streams,
    ///     whose 12-byte chunk header ends in a library id — the same 3.6 and 3.7 constants that
    ///     independently corroborate the pack's little-endian reading.
    ///     <para>
    ///         Measured across the seven staged builds: the 2006-2007 packs run 74-127 RenderWare
    ///         streams plus a steady 6 language databases, 2-3 JPEG, 2 PNG and 1-2 XML — but the
    ///         June 2006 tech demo is the other way round, 43 JPEG against 14 RenderWare, because it
    ///         is a prison/crypt slideshow build rather than a game. A caller must not assume the
    ///         pack is mostly geometry.
    ///     </para>
    ///     <para>
    ///         The name fallback only ever fires for entries that HAVE an extension, which from
    ///         November 2006 is a handful of strays (<c>.sdb</c> string databases, <c>.xml</c>) and
    ///         in the June build is most of the pack (<c>.log</c>, <c>.db</c>, <c>.txd</c>).
    ///     </para>
    /// </summary>
    private static string Classify(OblivionPspPackSource pack, OblivionPspArchiveEntry entry, Span<byte> sniff)
    {
        if (entry.Size == 0)
        {
            return "empty";
        }

        if (entry.Size >= SniffLength)
        {
            pack.ReadAt(entry.Offset, sniff);

            var library = BinaryPrimitives.ReadUInt32LittleEndian(sniff[8..]);
            if (library is RenderWareLibrary36 or RenderWareLibrary37)
            {
                return "renderware";
            }

            if (sniff[0] == 0x89 && sniff[1] == 'P' && sniff[2] == 'N' && sniff[3] == 'G')
            {
                return "png";
            }

            if (sniff[0] == 0xFF && sniff[1] == 0xD8)
            {
                return "jpeg";
            }

            if (sniff[0] == '<')
            {
                return "xml";
            }
        }

        // No magic matched. An extension in the name is the only other evidence the pack offers,
        // and it is what identifies the six per-language .sdb string databases every build ships.
        var extension = Path.GetExtension(entry.Name);
        return extension.Length > 1 ? extension[1..].ToLowerInvariant() : "unknown";
    }
}
