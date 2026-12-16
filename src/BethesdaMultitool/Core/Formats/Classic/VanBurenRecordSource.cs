using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     One of the Van Buren prototype's eight entity-template groups and the record type its templates become.
/// </summary>
/// <param name="Stem">The archive's stem under <c>data\</c>, e.g. <c>_WEA</c>.</param>
/// <param name="RecordType">The signature of its records, e.g. <c>VWEA</c>.</param>
internal sealed record VanBurenEntityGroup(string Stem, string RecordType)
{
    /// <summary>
    ///     The extension a map's <c>EME2</c> placement writes after a template's name (<c>CrittersCow.CRT</c>): the
    ///     stem without its underscore.
    /// </summary>
    public string Extension => Stem[1..];

    /// <summary>The archive's engine-relative path.</summary>
    public string ArchivePath => @"data\" + Stem + ".grp";
}

/// <summary>
///     Synthesizes records for the cancelled Van Buren prototype (2003-12-9): one per <c>EEN2</c> entity template in
///     the eight typed groups, named through <c>resource.rht</c> and <c>English.stf</c>, one <c>VSCR</c> per compiled
///     script of <c>data\Scripts.grp</c> (VB-SCRIPTS), and one <c>VSTF</c> per non-empty string of
///     <c>English.stf</c>. Original RE 2026-11-29 (VB-OPEN) and 2026-12-02 (the scripts' read, F3.exe the oracle)
///     from the staged build; the only other reference is GPL and none of it is consulted or ported.
///     <para>
///         Templates: <c>VAMO</c> 20, <c>VARM</c> 22, <c>VCON</c> 48, <c>VCRT</c> 108, <c>VDOR</c> 13, <c>VITM</c> 5,
///         <c>VUSE</c> 18, <c>VWEA</c> 51, the 285 records of the groups, each walked whole by
///         <see cref="VanBurenEntityTemplate" />. A group is a signature because the build keys it so:
///         <c>resource.rht</c> gives each group its own type id (2400 the weapons, 1400 the critters, ...) and each
///         its own chunk sequence.
///     </para>
///     <para>
///         ⚑ IDENTITY IS THE NAME, not the position. <c>resource.rht</c> names all 285 (285 distinct names), and the
///         maps cite a template by that name plus the group's extension: of the 226 length-prefixed <c>NAME.EXT</c>
///         strings in the 37 <c>Maps.grp</c> levels, 215 are a name of that group (the 11 others name templates the
///         build does not ship). So the EditorID is the index's name (<c>Weapons9mm_Autoloader</c>), never the model
///         string (<c>GD_WP_9mmAutoloader</c>; the 285 model strings hold only 176 distinct values), and the FormID
///         index is <see cref="ClassicNameHash" /> of the reference (<c>Weapons9mm_Autoloader.WEA</c>) under one
///         domain: 0 collisions over the 285. A collision throws rather than renumbering, and names a name the index
///         gives twice (equal ignoring case, as the hash folds case) as such. An entry the index does not name keeps
///         its archive name (<c>_AMO\00003.EEN2</c>) as its key, which no reference can equal.
///     </para>
///     <para>
///         ⚠ A missing or malformed file degrades SILENTLY, as Battlespire's source does: a group archive that does
///         not tile or a record that does not walk contributes nothing, and without the string table or the index
///         the templates lose their texts or their names (docs/formats/reference/van-buren.md).
///     </para>
///     <para>
///         ⚑ Names: <c>GENT</c>'s ids are ONE-BASED <c>English.stf</c> ids. 107 of the 285 carry a name id and all
///         107 resolve to a non-empty string; 34 carry a description id (34 non-empty), 20 a second name id (19
///         non-empty) and 7 a second description id (6 non-empty): id 285 is an empty string (Bobby's second pair).
///         The other 178 carry no name id, so their FullName is null rather than a guess.
///     </para>
///     <para>
///         ⚑ Scripts: <c>EEOV</c>'s body holds, at +13, two u16-length strings: the conversation the template names
///         (a type-300 name; 4 of 285, the DialogueScript field) and its entity script (<c>NAME.amx</c>, a type-1200
///         name; 58 of 285, all resolving, the EntityScript field); the 13 bytes before them are not interpreted. The
///         119 scripts (83 type 1200, 36 type 300, all in <c>Scripts.grp</c>) become <c>VSCR</c> records keyed by the
///         name the game loads, <c>NAME.dlg</c> or <c>NAME.amx</c> (F3.exe's BeginDialogue appends <c>.dlg</c>): four
///         names exist as both types (<c>10 Caravaner</c>, <c>10 Mormon</c>, <c>10 Worker</c>, <c>13 Salvager</c>), so
///         the suffix keeps the keys apart. 0 FormID collisions over the 119 under domain 0x65.
///     </para>
///     <para>
///         Strings: <c>English.stf</c> holds 3,281; the 3,246 non-empty ones become <c>VSTF</c> records whose FormID
///         index is the string's own id, the number <c>GENT</c> cites. The conversations that say them are in the
///         Dialogue tab (VanBurenDialogueView); the records stay a flat list, as Brotherhood of Steel's <c>BOST</c>.
///     </para>
/// </summary>
internal static class VanBurenRecordSource
{
    /// <summary>Domain byte of the entity-template records (Brotherhood of Steel holds 0x60 to 0x62).</summary>
    public const byte TemplateDomain = 0x63;

    /// <summary>Domain byte of the string records.</summary>
    public const byte StringDomain = 0x64;

    /// <summary>Domain byte of the script records (Oblivion PSP starts at 0x6D).</summary>
    public const byte ScriptDomain = 0x65;

    /// <summary>Record type of one compiled script of <c>Scripts.grp</c>.</summary>
    public const string ScriptRecordType = "VSCR";

    /// <summary>The scripts' group (archive stem and resource.rht group name).</summary>
    public const string ScriptGroup = "Scripts";

    /// <summary>The scripts' archive's engine-relative path.</summary>
    public const string ScriptArchivePath = @"data\Scripts.grp";

    /// <summary>The resource.rht type of a conversation script, which the game loads as <c>NAME.dlg</c>.</summary>
    public const uint DialogueScriptType = 300;

    /// <summary>The resource.rht type of an entity or map script, which the game loads as <c>NAME.amx</c>.</summary>
    public const uint EntityScriptType = 1200;

    /// <summary>A template's field naming the conversation its EEOV names.</summary>
    public const string DialogueScriptField = "DialogueScript";

    /// <summary>A template's field naming the entity script its EEOV names.</summary>
    public const string EntityScriptField = "EntityScript";

    /// <summary>
    ///     Where <c>EEOV</c>'s two script names start in its body (285 of 285; no other offset from +8 to +18 gives a
    ///     non-empty name that resolves).
    /// </summary>
    public const int EeovScriptsOffset = 13;

    /// <summary>Record type of one string of <c>English.stf</c>.</summary>
    public const string StringRecordType = "VSTF";

    /// <summary>The string table's name at the install root.</summary>
    public const string StringTableFileName = "English.stf";

    /// <summary>The eight template groups in the order the build's <c>data\</c> lists them.</summary>
    public static IReadOnlyList<VanBurenEntityGroup> Groups { get; } =
    [
        new("_AMO", "VAMO"),
        new("_ARM", "VARM"),
        new("_CON", "VCON"),
        new("_CRT", "VCRT"),
        new("_DOR", "VDOR"),
        new("_ITM", "VITM"),
        new("_USE", "VUSE"),
        new("_WEA", "VWEA")
    ];

    /// <summary>
    ///     Reads the install at <paramref name="installRoot" /> and appends its records: the templates of every group
    ///     archive that tiles, then the strings. A missing or malformed file contributes nothing; without the string
    ///     table the templates keep their ids and lose their names, and without the index their archive names stand in.
    /// </summary>
    /// <param name="installRoot">The folder holding <c>English.stf</c>, <c>resource.rht</c> and <c>data\</c>.</param>
    /// <param name="records">The collection to append to.</param>
    /// <param name="cancellationToken">Observed between records.</param>
    /// <exception cref="InvalidDataException">Two templates hash to one FormID.</exception>
    public static void Populate(
        string installRoot,
        RecordCollection records,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(installRoot);
        ArgumentNullException.ThrowIfNull(records);

        var strings = ReadStringTable(installRoot);
        var index = ReadResourceIndex(installRoot);
        var keys = new Dictionary<uint, string>();
        foreach (var group in Groups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = ReadInstallFile(installRoot, group.ArchivePath);
            if (bytes is null || !VanBurenGrpArchive.TryParse(bytes, group.Stem + ".grp", out var archive, out _))
            {
                continue;
            }

            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var payload = bytes.AsSpan((int)entry.Offset, entry.Size);
                if (!VanBurenEntityTemplate.TryParse(payload, group.Stem + "\\" + entry.Name, out var template, out _))
                {
                    continue;
                }

                var resource = index?.Lookup(group.Stem, entry.Index);
                var key = TemplateKey(group, entry, resource);
                var record = BuildTemplate(group, entry, resource, template, strings,
                    ReadEeovScripts(payload, template), ReadCreature(payload, template));
                if (!keys.TryAdd(record.FormId, key))
                {
                    // The hash folds case, so one name given twice (in any case) lands here too: that is the index's
                    // fault, not the hash's, and says so.
                    var stored = keys[record.FormId];
                    throw new InvalidDataException(string.Equals(stored, key, StringComparison.OrdinalIgnoreCase)
                        ? $"{VanBurenResourceIndex.FileName} names two templates {key}."
                        : $"{group.Stem}.grp: template '{key}' hashes to the same FormID as '{stored}' " +
                          $"(0x{record.FormId:X8}); the name hash needs widening.");
                }

                records.GenericRecords.Add(record);
            }
        }

        PopulateScripts(installRoot, index, records, cancellationToken);
        if (strings is null)
        {
            return;
        }

        for (var i = 0; i < strings.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (strings.Strings[i].Length > 0)
            {
                records.GenericRecords.Add(BuildString((uint)(i + 1), strings.Strings[i]));
            }
        }
    }

    /// <summary>
    ///     The key a template's FormID hashes: its index name plus the group's extension, as a map cites it
    ///     (<c>Ammo9mm.AMO</c>), or, for an entry the index does not name, the group and the archive's entry name
    ///     (<c>_AMO\00003.EEN2</c>), which holds a backslash no cited name does.
    /// </summary>
    /// <param name="group">The template's group.</param>
    /// <param name="entry">Its archive entry.</param>
    /// <param name="resource">The index's record for the entry, or null.</param>
    /// <returns>The key.</returns>
    public static string TemplateKey(VanBurenEntityGroup group, VanBurenGrpEntry entry, VanBurenResourceEntry? resource)
    {
        ArgumentNullException.ThrowIfNull(group);
        return resource is { Name.Length: > 0 } named
            ? named.Name + "." + group.Extension
            : group.Stem + "\\" + entry.Name;
    }

    /// <summary>The record of one entity template.</summary>
    /// <param name="group">The template's group.</param>
    /// <param name="entry">Its archive entry.</param>
    /// <param name="resource">The index's record for the entry, or null when the index does not name it.</param>
    /// <param name="template">The walked template.</param>
    /// <param name="strings">The string table, or null when the install has none that tiles.</param>
    /// <param name="scripts">The two script names its EEOV holds (<see cref="ReadEeovScripts" />), empty: none.</param>
    /// <param name="creature">What a creature's template says about it, or null.</param>
    /// <returns>The record.</returns>
    public static GenericEsmRecord BuildTemplate(
        VanBurenEntityGroup group,
        VanBurenGrpEntry entry,
        VanBurenResourceEntry? resource,
        VanBurenEntityTemplate template,
        VanBurenStringTable? strings,
        (string Dialogue, string Entity) scripts,
        VanBurenCreature? creature = null)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(template);

        var key = TemplateKey(group, entry, resource);
        var name = resource is { Name.Length: > 0 } named ? named.Name : null;
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (name is not null)
        {
            fields["Template"] = key;
        }

        fields["Group"] = group.Stem;
        fields["Entry"] = entry.Index;
        fields["EntryName"] = ListedName(entry, resource);
        if (resource is { } indexed)
        {
            fields["ResourceType"] = indexed.TypeId;
        }

        fields["Chunks"] = template.ChunkSequence;
        AddText(fields, "Model", template.Model);
        AddText(fields, "Texture", template.Texture);
        AddText(fields, "SecondTexture", template.SecondTexture);
        var fullName = AddString(fields, "Name", template.NameId, strings);
        AddString(fields, "Description", template.DescriptionId, strings);
        AddString(fields, "SecondName", template.SecondNameId, strings);
        AddString(fields, "SecondDescription", template.SecondDescriptionId, strings);
        AddText(fields, DialogueScriptField, scripts.Dialogue);
        AddText(fields, EntityScriptField, scripts.Entity);
        if (creature is not null)
        {
            AddCreature(fields, creature);
        }

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(TemplateDomain, ClassicNameHash.Of(key, 24)),
            RecordType = group.RecordType,
            EditorId = ClassicRecordNaming.ToEditorId(name ?? group.Stem + "_" + entry.Name),
            FullName = string.IsNullOrEmpty(fullName) ? null : ClassicRecordNaming.Summarize(fullName),
            Fields = fields
        };
    }

    /// <summary>Adds a creature's numbers, its portrait and the templates of its items.</summary>
    private static void AddCreature(Dictionary<string, object?> fields, VanBurenCreature creature)
    {
        var numbers = creature.Numbers;
        fields["Level"] = numbers.Level;
        fields["Race"] = numbers.RaceText;
        fields["Gender"] = numbers.GenderText;
        if (numbers.Age > 0)
        {
            fields["Age"] = numbers.Age;
        }

        AddText(fields, "Portrait", numbers.Portrait);
        foreach (var (name, value) in VanBurenCreatureNumbers.AttributeNames.Zip(numbers.Attributes))
        {
            fields[name] = value;
        }

        foreach (var (name, value) in numbers.SkillTexts)
        {
            fields[name] = value;
        }

        AddNumbered(fields, "Item", creature.Items);
    }

    /// <summary>A creature template's chunk, or null for another template and for a chunk that does not read.</summary>
    private static VanBurenCreature? ReadCreature(ReadOnlySpan<byte> payload, VanBurenEntityTemplate template)
    {
        try
        {
            return VanBurenCreature.Read(payload, template);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>The name the archive lists a template or a script by; neither needs its bytes for it.</summary>
    private static string ListedName(VanBurenGrpEntry entry, VanBurenResourceEntry? resource)
    {
        return (resource is { } named ? VanBurenResourceNames.NameOf(named, default) : null) ?? entry.Name;
    }

    /// <summary>
    ///     The two script names a template's <c>EEOV</c> holds at body + 13, each a u16 length and that many bytes: the
    ///     conversation (a type-300 name) and the entity script (<c>NAME.amx</c>). Both empty when the strings do not
    ///     fit the chunk or hold a byte outside printable ASCII.
    /// </summary>
    /// <param name="payload">The template's bytes.</param>
    /// <param name="template">The walked template (its first chunk is EEOV).</param>
    /// <returns>The two names, empty for none.</returns>
    public static (string Dialogue, string Entity) ReadEeovScripts(ReadOnlySpan<byte> payload,
        VanBurenEntityTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var chunk = template.Chunks[0];
        var at = chunk.Offset + VanBurenEntityTemplate.ChunkHeaderLength + EeovScriptsOffset;
        var end = chunk.Offset + chunk.Length;
        if (!TryReadShortString(payload, ref at, end, out var dialogue) ||
            !TryReadShortString(payload, ref at, end, out var entity))
        {
            return (string.Empty, string.Empty);
        }

        return (dialogue, entity);
    }

    /// <summary>
    ///     The key of a script's record: its index name plus the suffix the game loads it by (<c>04 Marie.dlg</c>,
    ///     <c>04_Marie.amx</c>).
    /// </summary>
    /// <param name="name">The resource.rht name.</param>
    /// <param name="typeId">Its resource.rht type (300 or 1200).</param>
    /// <returns>The key.</returns>
    public static string ScriptKey(string name, uint typeId)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name + (typeId == DialogueScriptType ? ".dlg" : ".amx");
    }

    /// <summary>The FormID of a script's record: its key hashed under <see cref="ScriptDomain" />.</summary>
    /// <param name="key">The key (<see cref="ScriptKey" />).</param>
    /// <returns>The FormID.</returns>
    public static uint ScriptFormId(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return ClassicFormIdScheme.Compose(ScriptDomain, ClassicNameHash.Of(key, 24));
    }

    /// <summary>
    ///     The record of one compiled script: its key and archive entry, its resource type, its source path and
    ///     includes, its header's versions, flags and block sizes, its publics, natives and public variables, the
    ///     calls F3.exe refuses for their argument count, and, for a conversation, its node, line and reply counts and
    ///     its start link. Everything here was measured or read in F3.exe; nothing is evaluated.
    /// </summary>
    /// <param name="entry">Its archive entry.</param>
    /// <param name="resource">The index's record for the entry, or null when the index does not name it.</param>
    /// <param name="script">The parsed script.</param>
    /// <returns>The record.</returns>
    public static GenericEsmRecord BuildScript(VanBurenGrpEntry entry, VanBurenResourceEntry? resource,
        VanBurenSmallScript script)
    {
        ArgumentNullException.ThrowIfNull(script);
        var named = resource is { Name.Length: > 0 } ? resource : null;
        var key = named is { } known ? ScriptKey(known.Name, known.TypeId) : ScriptGroup + "\\" + entry.Name;
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (named is not null)
        {
            fields["Script"] = key;
        }

        fields["Group"] = ScriptGroup;
        fields["Entry"] = entry.Index;
        fields["EntryName"] = ListedName(entry, resource);
        if (resource is { } indexed)
        {
            fields["ResourceType"] = indexed.TypeId;
        }

        if (script.SourcePath is { } source)
        {
            fields["Source"] = source;
        }

        var include = 0;
        foreach (var file in script.Files)
        {
            if (file.Index != 0)
            {
                include++;
                fields["Include" + include.ToString(CultureInfo.InvariantCulture)] = file.Path;
            }
        }

        fields["FileVersion"] = script.FileVersion;
        fields["AmxVersion"] = script.AmxVersion;
        fields["Flags"] = script.Flags;
        fields["CodeBytes"] = script.DataOffset - script.CodeOffset;
        fields["DataBytes"] = script.HeapOffset - script.DataOffset;
        fields["StackHeapBytes"] = script.StackTop - script.HeapOffset;
        fields["Functions"] = script.Functions.Count;
        AddNumbered(fields, "Public", script.Publics.Select(static entry => entry.Name));
        AddNumbered(fields, "Native", script.Natives.Select(static entry => entry.Name));
        fields["PublicVariables"] = script.PublicVariables.Count;
        AddNumbered(fields, "Refused", script.Calls.Where(VanBurenSmallNatives.IsRefused).Select(call =>
            RefusedText(script, call)));
        if (resource is { TypeId: DialogueScriptType })
        {
            var dialogue = VanBurenDialogueScript.Read(script);
            fields["Nodes"] = dialogue.Nodes.Count;
            fields["NodeLines"] = dialogue.LineCount;
            fields["Replies"] = dialogue.ReplyCount;
            if (dialogue.StartCalls.Count > 0)
            {
                fields["StartLink"] = string.Join(", ", dialogue.StartCalls);
            }
        }

        return new GenericEsmRecord
        {
            FormId = ScriptFormId(key),
            RecordType = ScriptRecordType,
            EditorId = ClassicRecordNaming.ToEditorId(named is not null ? key : ScriptGroup + "_" + entry.Name),
            Fields = fields
        };
    }

    /// <summary>The record of one string of <c>English.stf</c>.</summary>
    /// <param name="id">The string's one-based id.</param>
    /// <param name="text">Its text.</param>
    /// <returns>The record.</returns>
    public static GenericEsmRecord BuildString(uint id, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfZero(id);

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(StringDomain, id),
            RecordType = StringRecordType,
            EditorId = $"STF_{id:D4}",
            FullName = ClassicRecordNaming.Summarize(text),
            Fields = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Id"] = id,
                ["Length"] = text.Length,
                ["Text"] = ClassicRecordNaming.OneLine(text)
            }
        };
    }

    /// <summary>
    ///     The text of a one-based string id: id <c>n</c> is the table's string <c>n - 1</c>. Null for 0, for an id
    ///     past the table, and when there is no table.
    /// </summary>
    /// <param name="strings">The string table, or null.</param>
    /// <param name="id">The id.</param>
    /// <returns>The text, or null.</returns>
    public static string? Resolve(VanBurenStringTable? strings, uint id)
    {
        return strings is not null && id >= 1 && id <= (uint)strings.Count ? strings.Strings[(int)id - 1] : null;
    }

    /// <summary>
    ///     Appends a record per compiled script of <c>Scripts.grp</c> (an entry whose magic says so, whatever its
    ///     tag). A missing or malformed archive, or a script that does not parse, contributes nothing; a FormID
    ///     collision throws, as the templates' does.
    /// </summary>
    private static void PopulateScripts(string installRoot, VanBurenResourceIndex? index, RecordCollection records,
        CancellationToken cancellationToken)
    {
        var bytes = ReadInstallFile(installRoot, ScriptArchivePath);
        if (bytes is null || !VanBurenGrpArchive.TryParse(bytes, ScriptGroup + ".grp", out var archive, out _))
        {
            return;
        }

        var keys = new Dictionary<uint, string>();
        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var payload = bytes.AsSpan((int)entry.Offset, entry.Size);
            if (!VanBurenSmallScript.IsSmallScript(payload) ||
                !VanBurenSmallScript.TryParse(payload, ScriptGroup + "\\" + entry.Name, out var script, out _))
            {
                continue;
            }

            var record = BuildScript(entry, index?.Lookup(ScriptGroup, entry.Index), script);
            var key = (string?)record.Fields.GetValueOrDefault("Script") ?? record.EditorId ?? string.Empty;
            if (!keys.TryAdd(record.FormId, key))
            {
                throw new InvalidDataException(
                    $"{ScriptGroup}.grp: script '{key}' hashes to the same FormID as '{keys[record.FormId]}' " +
                    $"(0x{record.FormId:X8}); the name hash needs widening.");
            }

            records.GenericRecords.Add(record);
        }
    }

    /// <summary>
    ///     A refused call as data: the function holding it, the native, and the argument counts passed and checked
    ///     (<c>LA2_R1_N1: FloatingSpeechText 3/6</c>).
    /// </summary>
    private static string RefusedText(VanBurenSmallScript script, VanBurenSmallCall call)
    {
        var function = call.Function >= 0 && call.Function < script.Functions.Count
            ? script.Functions[call.Function].Name
            : string.Empty;
        var passed = (call.ArgumentCount ?? 0).ToString(CultureInfo.InvariantCulture);
        var expected = (VanBurenSmallNatives.CheckedArgumentCount(call.Name) ?? 0)
            .ToString(CultureInfo.InvariantCulture);
        return function + ": " + call.Name + " " + passed + "/" + expected;
    }

    /// <summary>Adds <c>&lt;prefix&gt;1</c> to <c>&lt;prefix&gt;n</c>, one per value (the view lists them).</summary>
    private static void AddNumbered(Dictionary<string, object?> fields, string prefix, IEnumerable<string> values)
    {
        var number = 0;
        foreach (var value in values)
        {
            number++;
            fields[prefix + number.ToString(CultureInfo.InvariantCulture)] = value;
        }
    }

    /// <summary>
    ///     A u16 length and that many printable ASCII bytes, inside [<paramref name="at" />, <paramref name="end" />).
    /// </summary>
    private static bool TryReadShortString(ReadOnlySpan<byte> payload, ref int at, int end, out string text)
    {
        text = string.Empty;
        if (at < 0 || at + 2 > end || end > payload.Length)
        {
            return false;
        }

        var length = BinaryPrimitives.ReadUInt16LittleEndian(payload[at..]);
        if (at + 2 + length > end)
        {
            return false;
        }

        var bytes = payload.Slice(at + 2, length);
        foreach (var b in bytes)
        {
            if (b is < 0x20 or > 0x7E)
            {
                return false;
            }
        }

        text = Encoding.ASCII.GetString(bytes);
        at += 2 + length;
        return true;
    }

    /// <summary>Adds a string field when it is not empty.</summary>
    private static void AddText(Dictionary<string, object?> fields, string key, string value)
    {
        if (value.Length > 0)
        {
            fields[key] = value;
        }
    }

    /// <summary>
    ///     Adds a non-zero string id as <c>&lt;key&gt;Id</c> and, when the table holds it, its text as
    ///     <c>&lt;key&gt;</c> (an empty string the table holds is shown empty). Returns the text, or null.
    /// </summary>
    private static string? AddString(
        Dictionary<string, object?> fields,
        string key,
        uint id,
        VanBurenStringTable? strings)
    {
        if (id == 0)
        {
            return null;
        }

        fields[key + "Id"] = id;
        var text = Resolve(strings, id);
        if (text is not null)
        {
            fields[key] = ClassicRecordNaming.OneLine(text);
        }

        return text;
    }

    /// <summary>The string table at the root, or null when it is absent or does not tile.</summary>
    /// <param name="installRoot">The install root.</param>
    /// <returns>The table, or null.</returns>
    internal static VanBurenStringTable? ReadStringTable(string installRoot)
    {
        var bytes = ReadInstallFile(installRoot, StringTableFileName);
        return bytes is not null && VanBurenStringTable.TryParse(bytes, StringTableFileName, out var table, out _)
            ? table
            : null;
    }

    /// <summary>The resource index at the root, or null when it is absent or does not tile.</summary>
    /// <param name="installRoot">The install root.</param>
    /// <returns>The index, or null.</returns>
    internal static VanBurenResourceIndex? ReadResourceIndex(string installRoot)
    {
        var bytes = ReadInstallFile(installRoot, VanBurenResourceIndex.FileName);
        return bytes is not null &&
               VanBurenResourceIndex.TryParse(bytes, VanBurenResourceIndex.FileName, out var index, out _)
            ? index
            : null;
    }

    /// <summary>A file's bytes by its engine-relative path (any case on a case-sensitive host), or null.</summary>
    /// <param name="installRoot">The install root.</param>
    /// <param name="engineRelativePath">The path, e.g. <c>data\Scripts.grp</c>.</param>
    /// <returns>The bytes, or null.</returns>
    internal static byte[]? ReadInstallFile(string installRoot, string engineRelativePath)
    {
        var path = HostPath.TryResolveExisting(installRoot, engineRelativePath);
        return path is not null && File.Exists(path) ? File.ReadAllBytes(path) : null;
    }
}
