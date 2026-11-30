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
///     the eight typed groups, named through <c>resource.rht</c> and <c>English.stf</c>, and one <c>VSTF</c> per
///     non-empty string of <c>English.stf</c>. Original RE 2026-11-29 (VB-OPEN) from the staged build; the only other
///     reference is GPL and none of it is consulted or ported.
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
///         Strings: <c>English.stf</c> holds 3,281; the 3,246 non-empty ones become <c>VSTF</c> records whose FormID
///         index is the string's own id, the number <c>GENT</c> cites. No file read here ties a string to a speaker or
///         a conversation. The links are most likely in the compiled scripts of <c>Scripts.grp</c> (a byte scan of the
///         <c>Bobby</c> script finds 4-byte-aligned runs of conversation ids, 287 to 294 and 296 to 302), whose
///         bytecode is not decoded, so the strings are a flat list, as Brotherhood of Steel's <c>BOST</c>.
///     </para>
/// </summary>
internal static class VanBurenRecordSource
{
    /// <summary>Domain byte of the entity-template records (Brotherhood of Steel holds 0x60 to 0x62).</summary>
    public const byte TemplateDomain = 0x63;

    /// <summary>Domain byte of the string records.</summary>
    public const byte StringDomain = 0x64;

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
            var bytes = ReadFile(installRoot, group.ArchivePath);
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
                var record = BuildTemplate(group, entry, resource, template, strings);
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
    /// <returns>The record.</returns>
    public static GenericEsmRecord BuildTemplate(
        VanBurenEntityGroup group,
        VanBurenGrpEntry entry,
        VanBurenResourceEntry? resource,
        VanBurenEntityTemplate template,
        VanBurenStringTable? strings)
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
        fields["EntryName"] = entry.Name;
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

        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(TemplateDomain, ClassicNameHash.Of(key, 24)),
            RecordType = group.RecordType,
            EditorId = ClassicRecordNaming.ToEditorId(name ?? group.Stem + "_" + entry.Name),
            FullName = string.IsNullOrEmpty(fullName) ? null : ClassicRecordNaming.Summarize(fullName),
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
    private static VanBurenStringTable? ReadStringTable(string installRoot)
    {
        var bytes = ReadFile(installRoot, StringTableFileName);
        return bytes is not null && VanBurenStringTable.TryParse(bytes, StringTableFileName, out var table, out _)
            ? table
            : null;
    }

    /// <summary>The resource index at the root, or null when it is absent or does not tile.</summary>
    private static VanBurenResourceIndex? ReadResourceIndex(string installRoot)
    {
        var bytes = ReadFile(installRoot, VanBurenResourceIndex.FileName);
        return bytes is not null &&
               VanBurenResourceIndex.TryParse(bytes, VanBurenResourceIndex.FileName, out var index, out _)
            ? index
            : null;
    }

    /// <summary>A file's bytes by its engine-relative path (any case on a case-sensitive host), or null.</summary>
    private static byte[]? ReadFile(string installRoot, string engineRelativePath)
    {
        var path = HostPath.TryResolveExisting(installRoot, engineRelativePath);
        return path is not null && File.Exists(path) ? File.ReadAllBytes(path) : null;
    }
}
