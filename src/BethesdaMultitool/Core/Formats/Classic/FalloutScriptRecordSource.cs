using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The script records of a Fallout (1997) or Fallout 2 (1998) install (F12-SCRIPT-RECORDS): one <c>FSCR</c> per
///     compiled script the install resolves (<c>SCRIPTS\*.INT</c>, the winning copy of each: 952 in both Fallout
///     builds, 1,443 in both Fallout 2 builds), then one per name <c>SCRIPTS.LST</c> gives that no layer ships (62 and
///     40: Fallout's <c>1dedgul1</c>, <c>JunkDemo</c>, Fallout 2's <c>Test2</c>, <c>ChopShop</c>), so every line of the
///     list stands on a record and every script word of a prototype or a map has a record to name. FormIDs by
///     <see cref="FalloutScriptRecordIds" />. The EditorID is the stem as the first line spells it (<c>Killian</c>),
///     else as the file spells it; the name is the first line's comment (<c>Killian, law enforcement in Junktown</c>),
///     none when unlisted or uncommented.
///     <para>
///         Fields, in this order: <c>File</c> (the path as the winning layer spells it; for a name no layer ships, the
///         path it would have), <c>Shipped</c> (false only for such a name), <c>Layer</c> (the winning layer's name:
///         <c>master.dat</c>, <c>patch000.dat</c>, or the loose folder <c>DATA</c>), <c>Bytes</c> (int),
///         <c>ListLines</c> (every <c>SCRIPTS.LST</c> line naming the stem as <c>line: text</c>, the line 0-based and
///         its text as stored, one per text line; none when unlisted), <c>IdCollidesWith</c> (when its hash was another
///         stem's), then <c>Code</c> (the file's bytes, a byte array, which the record view reads; nothing else prints
///         it) or
///         <c>CodeOmitted</c> (<see cref="CodeOmission" />'s name: why it is not kept).
///     </para>
///     <para>
///         COST: every script's bytes are read (and inflated from its DAT) at every load and kept for the session,
///         nothing is decoded (3,492,074 and 3,493,766 bytes on the Fallout builds, 15,453,054 and 15,447,038 on
///         Fallout 2's; measured with tools/m1_census.py). The record view decodes the one script it shows
///         (<c>FalloutRecordDetailBuilder</c>), on the Records panel's UI thread. The scripts' bytes are kept up to
///         <see cref="MaximumCodeBytes" /> for an install and <see cref="FalloutScriptFile.MaximumFileBytes" /> for one
///         script (the reader's own bound; the largest is 485,504 bytes).
///     </para>
/// </summary>
internal static class FalloutScriptRecordSource
{
    /// <summary>Record type for a script.</summary>
    public const string RecordType = "FSCR";

    /// <summary>The most script bytes the records of one install keep together (32 MiB).</summary>
    public const long MaximumCodeBytes = 32L * 1024 * 1024;

    /// <summary>Field: the script's path.</summary>
    public const string FileField = "File";

    /// <summary>Field: false for a name <c>SCRIPTS.LST</c> gives that no layer ships.</summary>
    public const string ShippedField = "Shipped";

    /// <summary>Field: the winning layer's name.</summary>
    public const string LayerField = "Layer";

    /// <summary>Field: the file's size.</summary>
    public const string BytesField = "Bytes";

    /// <summary>Field: the <c>SCRIPTS.LST</c> lines naming the script.</summary>
    public const string ListLinesField = "ListLines";

    /// <summary>Field: the stem whose hash the script's would have taken.</summary>
    public const string IdCollidesWithField = "IdCollidesWith";

    /// <summary>Field: the file's bytes.</summary>
    public const string CodeField = "Code";

    /// <summary>Field: why the bytes are not kept.</summary>
    public const string CodeOmittedField = "CodeOmitted";

    /// <summary>Why a script's bytes are not kept on its record.</summary>
    internal enum CodeOmission
    {
        /// <summary>No layer holds a readable copy.</summary>
        Unreadable,

        /// <summary>The file is over the reader's bound for one script.</summary>
        ScriptBound,

        /// <summary>The install's scripts passed <see cref="MaximumCodeBytes" /> before it.</summary>
        InstallBound
    }

    /// <summary>Appends the script records of an install.</summary>
    /// <param name="install">The install (its mount, list and game).</param>
    /// <param name="records">The collection the records are appended to.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static void Populate(
        FalloutScriptInstall install, RecordCollection records, CancellationToken cancellationToken)
    {
        Populate(install, records, MaximumCodeBytes, cancellationToken);
    }

    /// <summary>
    ///     Appends the script records of an install, keeping at most <paramref name="maximumCodeBytes" /> of their
    ///     bytes.
    /// </summary>
    /// <param name="install">The install (its mount, list and game).</param>
    /// <param name="records">The collection the records are appended to.</param>
    /// <param name="maximumCodeBytes">The most script bytes kept together.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    internal static void Populate(
        FalloutScriptInstall install, RecordCollection records, long maximumCodeBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(records);
        var list = install.List;
        var sources = install.ListScripts(cancellationToken);
        var ids = FalloutScriptRecordIds.Assign(sources.Select(static source => source.Stem), list);
        var shipped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long kept = 0;
        foreach (var source in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!shipped.Add(source.Stem))
            {
                continue;
            }

            var bytes = install.Read(source.Path);
            byte[]? code = null;
            CodeOmission? omitted = null;
            if (bytes is null)
            {
                omitted = CodeOmission.Unreadable;
            }
            else if (bytes.Length > FalloutScriptFile.MaximumFileBytes)
            {
                omitted = CodeOmission.ScriptBound;
            }
            else if (kept + bytes.Length > maximumCodeBytes)
            {
                omitted = CodeOmission.InstallBound;
            }
            else
            {
                kept += bytes.Length;
                code = bytes;
            }

            var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [FileField] = source.Path,
                [LayerField] = LayerName(source.Source)
            };
            if (bytes is not null)
            {
                fields[BytesField] = bytes.Length;
            }

            var lines = list?.LinesOf(source.Stem) ?? Array.Empty<FalloutScriptListEntry>();
            AddListLines(fields, lines);
            if (ids.CollidedWith.TryGetValue(source.Stem, out var other))
            {
                fields[IdCollidesWithField] = other;
            }

            if (code is not null)
            {
                fields[CodeField] = code;
            }
            else
            {
                fields[CodeOmittedField] = omitted.ToString();
            }

            records.GenericRecords.Add(Record(ids.Ids[source.Stem], lines, source.Stem, fields));
        }

        if (list is null)
        {
            return;
        }

        // The names the list gives that no layer ships, each once, in line order.
        foreach (var entry in list.Entries)
        {
            if (entry.Stem.Length == 0 || !shipped.Add(entry.Stem))
            {
                continue;
            }

            var lines = list.LinesOf(entry.Stem);
            var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [FileField] = FalloutScriptInstall.ScriptDirectory + "\\" + entry.Stem +
                              FalloutScriptInstall.ScriptExtension,
                [ShippedField] = false
            };
            AddListLines(fields, lines);
            records.GenericRecords.Add(Record(FalloutScriptRecordIds.Listed(lines[0].ListNumber), lines, entry.Stem,
                fields));
        }
    }

    /// <summary>
    ///     The <c>SCRIPTS.LST</c> lines of the script records of a collection, each with its 0-based place, for
    ///     <see cref="FalloutScriptList.FromLines" />: every line that names a script, since every name has a record.
    /// </summary>
    /// <param name="records">The records of a Fallout install.</param>
    /// <returns>The lines.</returns>
    public static IReadOnlyList<(int Line, string Text)> ListLinesOf(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var lines = new List<(int Line, string Text)>();
        foreach (var record in records.GenericRecords)
        {
            if (record.RecordType == RecordType)
            {
                lines.AddRange(ListLinesOf(record));
            }
        }

        return lines;
    }

    /// <summary>The <c>SCRIPTS.LST</c> lines one script record keeps, each with its 0-based place.</summary>
    /// <param name="record">A script record.</param>
    /// <returns>The lines, in line order; empty for a script no line names.</returns>
    public static IReadOnlyList<(int Line, string Text)> ListLinesOf(GenericEsmRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.Fields.GetValueOrDefault(ListLinesField) is not string text || text.Length == 0)
        {
            return [];
        }

        var lines = new List<(int Line, string Text)>();
        foreach (var stored in text.Split('\n'))
        {
            var colon = stored.IndexOf(": ", StringComparison.Ordinal);
            if (colon > 0 && int.TryParse(stored.AsSpan(0, colon), NumberStyles.None, CultureInfo.InvariantCulture,
                    out var line))
            {
                lines.Add((line, stored[(colon + 2)..]));
            }
        }

        return lines;
    }

    /// <summary>
    ///     The bytes a script record keeps, or null when they are not kept (<c>CodeOmitted</c>, not shipped).
    /// </summary>
    /// <param name="record">A script record.</param>
    /// <returns>The bytes.</returns>
    public static byte[]? CodeOf(GenericEsmRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return record.Fields.GetValueOrDefault(CodeField) as byte[];
    }

    /// <summary>The script's stem: its file name without the extension (<c>KILLIAN</c>), or null.</summary>
    /// <param name="record">A script record.</param>
    /// <returns>The stem.</returns>
    public static string? StemOf(GenericEsmRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (record.Fields.GetValueOrDefault(FileField) is not string path)
        {
            return null;
        }

        var name = EnginePath.FileName(path);
        return name.EndsWith(FalloutScriptInstall.ScriptExtension, StringComparison.OrdinalIgnoreCase)
            ? name[..^FalloutScriptInstall.ScriptExtension.Length]
            : name;
    }

    /// <summary>
    ///     The name of the layer a winning copy comes from: an archive's file name (<c>master.dat</c>), or the loose
    ///     folder's (<c>DATA</c>); never the host path, which would differ between two copies of one install.
    /// </summary>
    /// <param name="source">The layer's label (<c>GameFileEntry.Source</c>).</param>
    /// <returns>The name.</returns>
    public static string LayerName(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(source));
        return name.Length > 0 ? name : source;
    }

    private static void AddListLines(Dictionary<string, object?> fields, IReadOnlyList<FalloutScriptListEntry> lines)
    {
        if (lines.Count == 0)
        {
            return;
        }

        var text = new StringBuilder();
        foreach (var line in lines)
        {
            if (text.Length > 0)
            {
                text.Append('\n');
            }

            text.Append(line.Line.ToString(CultureInfo.InvariantCulture)).Append(": ").Append(line.Text);
        }

        fields[ListLinesField] = text.ToString();
    }

    private static GenericEsmRecord Record(
        uint formId, IReadOnlyList<FalloutScriptListEntry> lines, string fileStem, Dictionary<string, object?> fields)
    {
        var first = lines.Count > 0 ? lines[0] : null;
        return new GenericEsmRecord
        {
            FormId = formId,
            RecordType = RecordType,
            EditorId = ClassicRecordNaming.ToEditorId(first?.Stem ?? fileStem),
            FullName = first is { Comment.Length: > 0 } ? ClassicRecordNaming.Summarize(first.Comment) : null,
            Fields = fields
        };
    }
}
