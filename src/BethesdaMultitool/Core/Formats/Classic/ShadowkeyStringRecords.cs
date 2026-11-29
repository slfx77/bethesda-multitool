using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The string records of a Shadowkey (2004, N-Gage) application directory: one <c>STXT</c> per entry of
///     <c>stringtable.eng</c>, its FormID <see cref="ShadowkeyRecordSource.StringDomain" /> and the entry's 0-based id,
///     with the text of the same id in the other five tables beside the English. The tables are LITTLE-endian UTF-16
///     (Shadowkey runs on the N-Gage's ARM); the only reader of their bytes is <see cref="ShadowkeyStringTable.Parse" />.
///     <para>
///         The English table decides the records (the owner's call O6 of October 2026): an install without it gets no
///         string record, whatever other tables it holds, and a present English table that does not read stops the load,
///         as every other present, malformed file of the source does. Another table never stops the records: a table that
///         does not read puts one sentence, <c>(not read: reason)</c>, in its field of every record, and a table with
///         fewer entries than the English says so on the ids it lacks. <c>stringtable.euk</c> is shown only where its text
///         differs from the English (measured 2026-11-17 on retail: nowhere, the two are equal entry for entry).
///     </para>
///     <para>
///         Fields, in this order: <c>Id</c> (int), <c>Text</c> (the English text exactly as stored: an empty entry is
///         empty, trailing spaces stay), <c>TextFre</c>, <c>TextGer</c>, <c>TextIta</c>, <c>TextSpa</c> (when the file
///         exists), <c>TextEuk</c> (when the file exists and its text differs or a sentence applies), <c>Length</c> (the
///         English text's UTF-16 code units, int) and <c>SameAsEnglish</c> (the languages among fre, ger, ita and spa, in
///         that order, whose text of the id equals the English ordinally, joined by ", "; only when there is one). The
///         FULL name is the English text on one line (<see cref="ClassicRecordNaming.Summarize" />), none when that is
///         empty. Nothing is repaired.
///     </para>
///     <para>
///         Bounds: a table file of at most <see cref="MaximumTableBytes" /> bytes, at most <see cref="MaximumEntries" />
///         English entries (so the index stays below 24 bits). Past either, the English table is refused rather than cut;
///         another table past the size bound is a table that does not read.
///     </para>
/// </summary>
internal static class ShadowkeyStringRecords
{
    /// <summary>The table that decides the records.</summary>
    public const string EnglishTableName = "stringtable.eng";

    /// <summary>The largest table file read (16 MiB; the largest retail table, <c>.ger</c>, is 411,506 bytes).</summary>
    public const int MaximumTableBytes = 16 * 1024 * 1024;

    /// <summary>The most English entries taken, so that every id fits the 24-bit FormID index.</summary>
    public const int MaximumEntries = 1 << 20;

    private const string TablePrefix = "stringtable.";
    private const string UkLanguage = "euk";
    private const string IdField = "Id";
    private const string TextField = "Text";
    private const string LengthField = "Length";
    private const string SameAsEnglishField = "SameAsEnglish";

    /// <summary>The other tables' languages in field order: fre, ger, ita, spa, then euk.</summary>
    public static IReadOnlyList<string> OtherLanguages { get; } = ["fre", "ger", "ita", "spa", UkLanguage];

    /// <summary>The FormID of the string record of <paramref name="id" />: the string domain and the id itself.</summary>
    /// <param name="id">The entry's 0-based id.</param>
    /// <returns>The FormID.</returns>
    public static uint FormIdOf(int id)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(id);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(id, MaximumEntries);
        return ClassicFormIdScheme.Compose(ShadowkeyRecordSource.StringDomain, (uint)id);
    }

    /// <summary>The EditorID of the string record of <paramref name="id" />: <c>String</c> and the id in at least four digits.</summary>
    /// <param name="id">The entry's 0-based id.</param>
    /// <returns>The EditorID, for example <c>String0179</c>.</returns>
    public static string EditorIdOf(int id)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(id);
        return string.Create(CultureInfo.InvariantCulture, $"String{id:D4}");
    }

    /// <summary>The field that holds the text of one of <see cref="OtherLanguages" />: <c>Text</c> and the capitalized language.</summary>
    /// <param name="language">The table's extension, for example <c>fre</c>.</param>
    /// <returns>The field name, for example <c>TextFre</c>.</returns>
    public static string FieldOf(string language)
    {
        ArgumentException.ThrowIfNullOrEmpty(language);
        return "Text" + char.ToUpperInvariant(language[0]) + language[1..];
    }

    /// <summary>
    ///     The English texts of string records built by <see cref="Build(IGameFileSystem, string, CancellationToken)" />,
    ///     by id (record n has id n), so the table is parsed once for the menu records.
    /// </summary>
    /// <param name="records">The string records, in id order.</param>
    /// <returns>The texts by id.</returns>
    /// <exception cref="InvalidDataException">A record's Id is not its position, or it holds no text (never from Build).</exception>
    internal static string[] TextsOf(List<GenericEsmRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var texts = new string[records.Count];
        for (var i = 0; i < records.Count; i++)
        {
            var fields = records[i].Fields;
            if (fields.GetValueOrDefault(IdField) is not int id || id != i ||
                fields.GetValueOrDefault(TextField) is not string text)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"string record {i} does not hold the id {i} and its text"));
            }

            texts[i] = text;
        }

        return texts;
    }

    /// <summary>
    ///     The string records of the install's tables under <paramref name="root" />, in id order; none when the
    ///     install holds no <c>stringtable.eng</c>.
    /// </summary>
    /// <param name="install">The mounted install.</param>
    /// <param name="root">The application directory's virtual path (empty for the file system's root).</param>
    /// <param name="cancellationToken">Checked before each table and each record.</param>
    /// <returns>The records.</returns>
    /// <exception cref="InvalidDataException">The English table is present and does not read, or passes a bound.</exception>
    public static List<GenericEsmRecord> Build(
        IGameFileSystem install, string root, CancellationToken cancellationToken)
    {
        return Build(install, root, MaximumEntries, cancellationToken);
    }

    /// <summary>The records, with the English entry bound given (tests reach the refusal with a small one).</summary>
    /// <param name="install">The mounted install.</param>
    /// <param name="root">The application directory's virtual path (empty for the file system's root).</param>
    /// <param name="maximumEntries">The most English entries taken, at most <see cref="MaximumEntries" />.</param>
    /// <param name="cancellationToken">Checked before each table and each record.</param>
    /// <returns>The records.</returns>
    internal static List<GenericEsmRecord> Build(
        IGameFileSystem install, string root, int maximumEntries, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumEntries);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumEntries, MaximumEntries);
        cancellationToken.ThrowIfCancellationRequested();

        var records = new List<GenericEsmRecord>();
        if (ReadEnglish(install, root) is not { } english)
        {
            return records;
        }

        var count = english.Strings.Count;
        if (count > maximumEntries)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{EnglishTableName}': the table holds {count} entries, more than the {maximumEntries} the string records take; refused rather than cut."));
        }

        var others = new List<OtherTable>(OtherLanguages.Count);
        foreach (var language in OtherLanguages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ReadOther(install, root, language) is { } other)
            {
                others.Add(other);
            }
        }

        records.Capacity = count;
        for (var id = 0; id < count; id++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            records.Add(BuildRecord(id, english.Strings[id], others));
        }

        return records;
    }

    /// <summary>
    ///     The English table, or null when the install holds none. A present table past the size bound, one that does not
    ///     read, or one the parser refuses stops the load.
    /// </summary>
    private static ShadowkeyStringTable? ReadEnglish(IGameFileSystem install, string root)
    {
        var path = Combine(root, EnglishTableName);
        if (install.TryStat(path) is not { } entry)
        {
            return null;
        }

        if (entry.Size > MaximumTableBytes)
        {
            throw new InvalidDataException(TooLarge(EnglishTableName, entry.Size) + "; refused rather than cut.");
        }

        if (install.TryReadAllBytesBounded(path, MaximumTableBytes) is not { } read)
        {
            throw new InvalidDataException("'" + EnglishTableName + "' is listed but did not read.");
        }

        return ShadowkeyStringTable.Parse(read.Data, EnglishTableName);
    }

    /// <summary>
    ///     Another language's table: null when the file is absent; else its entries, or the sentence its field shows on
    ///     every record when it does not read (past the size bound, not read by the file system, or refused by the parser).
    /// </summary>
    private static OtherTable? ReadOther(IGameFileSystem install, string root, string language)
    {
        var name = TablePrefix + language;
        var path = Combine(root, name);
        if (install.TryStat(path) is not { } entry)
        {
            return null;
        }

        var field = FieldOf(language);
        if (entry.Size > MaximumTableBytes)
        {
            return NotRead(language, name, field, TooLarge(name, entry.Size));
        }

        if (install.TryReadAllBytesBounded(path, MaximumTableBytes) is not { } read)
        {
            return NotRead(language, name, field, "'" + name + "': the file did not read");
        }

        try
        {
            return new OtherTable(language, name, field, ShadowkeyStringTable.Parse(read.Data, name).Strings, null);
        }
        catch (InvalidDataException error)
        {
            return NotRead(language, name, field, error.Message);
        }
    }

    /// <summary>A table that did not read: no entries and the one sentence its field shows.</summary>
    private static OtherTable NotRead(string language, string name, string field, string reason)
    {
        return new OtherTable(language, name, field, [], "(not read: " + reason + ")");
    }

    /// <summary>The reason a table file past <see cref="MaximumTableBytes" /> is not read.</summary>
    private static string TooLarge(string name, long size)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"'{name}': the file is {size} bytes, more than the {MaximumTableBytes} bytes a string table may hold");
    }

    /// <summary>One string record; the fields and the FULL name as the type's summary states them.</summary>
    private static GenericEsmRecord BuildRecord(int id, string text, List<OtherTable> others)
    {
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [IdField] = id,
            [TextField] = text
        };

        List<string>? sameAsEnglish = null;
        foreach (var other in others)
        {
            var otherText = TextOf(other, id, out var isEntry);
            var equal = isEntry && string.Equals(otherText, text, StringComparison.Ordinal);
            if (string.Equals(other.Language, UkLanguage, StringComparison.Ordinal))
            {
                if (!equal)
                {
                    fields[other.Field] = otherText;
                }

                continue;
            }

            fields[other.Field] = otherText;
            if (equal)
            {
                sameAsEnglish ??= [];
                sameAsEnglish.Add(other.Language);
            }
        }

        fields[LengthField] = text.Length;
        if (sameAsEnglish is not null)
        {
            fields[SameAsEnglishField] = string.Join(", ", sameAsEnglish);
        }

        var summary = ClassicRecordNaming.Summarize(text);
        return new GenericEsmRecord
        {
            FormId = FormIdOf(id),
            RecordType = ShadowkeyRecordSource.StringRecordType,
            EditorId = EditorIdOf(id),
            FullName = summary.Length == 0 ? null : summary,
            Fields = fields
        };
    }

    /// <summary>
    ///     What another table shows for <paramref name="id" />: its sentence when it did not read, its entry when it has
    ///     one (<paramref name="isEntry" /> true), else the sentence that it holds fewer entries.
    /// </summary>
    private static string TextOf(OtherTable other, int id, out bool isEntry)
    {
        if (other.NotReadSentence is { } sentence)
        {
            isEntry = false;
            return sentence;
        }

        if (id < other.Strings.Count)
        {
            isEntry = true;
            return other.Strings[id];
        }

        isEntry = false;
        return string.Create(CultureInfo.InvariantCulture,
            $"({other.Name} holds {other.Strings.Count} entries; none has this id)");
    }

    private static string Combine(string root, string fileName)
    {
        return root.Length == 0 ? fileName : root + "\\" + fileName;
    }

    /// <summary>
    ///     Another language's table as the records use it: its language, file name and field, its entries, and the
    ///     sentence shown instead when it did not read (then it has no entries).
    /// </summary>
    private sealed record OtherTable(
        string Language, string Name, string Field, IReadOnlyList<string> Strings, string? NotReadSentence);
}
