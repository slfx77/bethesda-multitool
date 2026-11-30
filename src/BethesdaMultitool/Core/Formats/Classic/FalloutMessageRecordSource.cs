using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The message-file records of a Fallout (1997) or Fallout 2 (1998) install (F12-SCRIPT-RECORDS): ONE <c>FMSG</c>
///     PER <c>.MSG</c> FILE under <c>TEXT\ENGLISH\&lt;folder&gt;\</c> (the owner's answer of November 23, 2026 to
///     ask-f12-messages-20261123: per file, its lines listed inside), the winning copy of each: 648 (621 DIALOG and 27
///     GAME) on the Fallout CD, 649 on Steam, 833 (802 and 31) on the Fallout 2 CD, 834 on Steam. FormIDs by
///     <see cref="FalloutScriptRecordIds" /> (<c>DIALOG/KILLIAN</c> hashed, ignoring case), EditorID
///     <c>FOLDER_STEM</c>: the folder upper-cased, the stem as the winning copy spells it (<c>DIALOG_KILLIAN</c>;
///     Fallout 2's <c>DIALOG_ACBrahmn</c>, whose master.dat spells <c>text\english\dialog\ACBrahmn.msg</c>, and whose
///     Steam patch000.dat spells <c>Text\English\Dialog\dcMom.msg</c>: tools/m5_folder_case.py), name the stem and
///     <see cref="Extension" /> (<c>KILLIAN.MSG</c>, <c>ACBrahmn.MSG</c>).
///     <para>
///         Fields, in this order: <c>File</c>, <c>Folder</c>, <c>Layer</c> (as a script's), <c>Bytes</c> (int),
///         <c>Entries</c> (int: every entry, each copy of a repeated number included), <c>RepeatedNumbers</c> (the
///         numbers that stand on more than one entry, in file order, when there is one), <c>SpeechEntries</c> (int: the
///         entries with a speech field, when there is one), <c>IdCollidesWith</c> (when the name's hash was another
///         file's), then ONE FIELD PER ENTRY in file order: its number (<c>113</c>; a later copy of a number
///         <c>113 (2nd)</c>, <c>113 (3rd)</c>), its text as stored; and right after it, for an entry with a speech
///         field, <c>113 speech</c> with that field. The speech field stays apart because 142 Fallout and 331 Fallout 2
///         texts themselves begin with a bracket. <see cref="EntriesOf" /> reads the entries back in order, so
///         <see cref="FalloutMessageFile.FromEntries" /> gives the lookup the file gives (the last copy of a number;
///         which one the game takes is not known).
///     </para>
///     <para>
///         Census (tools/m1_census.py, the four builds of Sample/Builds): entries 36,190 / 36,407 / 69,119 / 69,214;
///         entries repeating a number of their file 39 in 12 files / 39 / 734 in 22 files / 729; the largest DIALOG
///         file 869 (OBJ_DUDE) and 1,273 (NCPROSTI) entries, the largest file COMBATAI.MSG (4,587 and 3,537).
///     </para>
/// </summary>
internal static class FalloutMessageRecordSource
{
    /// <summary>Record type for a message file.</summary>
    public const string RecordType = "FMSG";

    /// <summary>The folder the message files' folders stand in.</summary>
    public const string TextDirectory = @"TEXT\ENGLISH";

    /// <summary>The extension of a message file.</summary>
    public const string Extension = ".MSG";

    /// <summary>Field: the file's path.</summary>
    public const string FileField = "File";

    /// <summary>
    ///     Field: the folder under <see cref="TextDirectory" />, upper-cased (<c>DIALOG</c>, <c>GAME</c>).
    /// </summary>
    public const string FolderField = "Folder";

    /// <summary>Field: the winning layer's name.</summary>
    public const string LayerField = "Layer";

    /// <summary>Field: the file's size.</summary>
    public const string BytesField = "Bytes";

    /// <summary>Field: how many entries the file holds.</summary>
    public const string EntriesField = "Entries";

    /// <summary>Field: the numbers that stand on more than one entry.</summary>
    public const string RepeatedNumbersField = "RepeatedNumbers";

    /// <summary>Field: how many entries carry a speech field.</summary>
    public const string SpeechEntriesField = "SpeechEntries";

    /// <summary>Field: the file whose hash the file's would have taken.</summary>
    public const string IdCollidesWithField = "IdCollidesWith";

    /// <summary>What follows an entry's key in the key of its speech field.</summary>
    public const string SpeechSuffix = " speech";

    /// <summary>Appends the message-file records of an install, in path order.</summary>
    /// <param name="install">The install.</param>
    /// <param name="records">The collection the records are appended to.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static void Populate(
        FalloutScriptInstall install, RecordCollection records, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(records);
        // The folder upper-cased: one install may spell it two ways (Fallout 2 Steam: "dialog" in master.dat,
        // "Dialog" in patch000.dat), and its records' EditorIDs and Folder field must not follow the layer.
        var files = new List<(string Path, string Folder, string Stem, string Layer)>();
        foreach (var entry in install.EnumerateFiles(TextDirectory + "\\"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var parts = entry.Path.Split('\\');
            if (parts.Length == 4 && parts[3].Length > Extension.Length &&
                parts[3].EndsWith(Extension, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(parts[0] + "\\" + parts[1], TextDirectory, StringComparison.OrdinalIgnoreCase))
            {
                files.Add((entry.Path, parts[2].ToUpperInvariant(), parts[3][..^Extension.Length],
                    FalloutScriptRecordSource.LayerName(entry.Source)));
            }
        }

        var taken = new Dictionary<uint, string>();
        foreach (var file in files.OrderBy(static file => file.Path, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(static file => file.Path, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (install.Read(file.Path) is not { } bytes)
            {
                continue;
            }

            var key = file.Folder + "/" + file.Stem;
            var index = ClassicNameHash.Of(key, FalloutScriptRecordIds.MessageHashBits);
            string? collided = null;
            while (taken.TryGetValue(index, out var other))
            {
                collided ??= other;
                index = (index + 1) & ClassicFormIdScheme.MaxIndex;
            }

            taken[index] = key;
            records.GenericRecords.Add(Build(file.Path, file.Folder, file.Stem, file.Layer, bytes.Length,
                FalloutMessageFile.ReadEntries(bytes),
                ClassicFormIdScheme.Compose(FalloutScriptRecordIds.MessageDomain, index), collided));
        }
    }

    /// <summary>The record of one message file.</summary>
    /// <param name="path">The file's path.</param>
    /// <param name="folder">Its folder under <see cref="TextDirectory" />, upper-cased.</param>
    /// <param name="stem">Its name without the extension.</param>
    /// <param name="layer">The winning layer's name.</param>
    /// <param name="size">Its size.</param>
    /// <param name="entries">Its entries in file order (<see cref="FalloutMessageFile.ReadEntries" />).</param>
    /// <param name="formId">The record's FormID.</param>
    /// <param name="collidedWith">The file whose hash it met, or null.</param>
    /// <returns>The record.</returns>
    internal static GenericEsmRecord Build(
        string path, string folder, string stem, string layer, int size, IReadOnlyList<FalloutMessageEntry> entries,
        uint formId, string? collidedWith)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [FileField] = path,
            [FolderField] = folder,
            [LayerField] = layer,
            [BytesField] = size,
            [EntriesField] = entries.Count
        };

        var copies = new Dictionary<int, int>();
        var repeated = new List<int>();
        var speech = 0;
        foreach (var entry in entries)
        {
            var copy = copies.GetValueOrDefault(entry.Number) + 1;
            copies[entry.Number] = copy;
            if (copy == 2)
            {
                repeated.Add(entry.Number);
            }

            if (entry.Speech.Length > 0)
            {
                speech++;
            }
        }

        if (repeated.Count > 0)
        {
            fields[RepeatedNumbersField] = string.Join(", ",
                repeated.Select(static number => number.ToString(CultureInfo.InvariantCulture)));
        }

        if (speech > 0)
        {
            fields[SpeechEntriesField] = speech;
        }

        if (collidedWith is not null)
        {
            fields[IdCollidesWithField] = collidedWith;
        }

        copies.Clear();
        foreach (var entry in entries)
        {
            var copy = copies.GetValueOrDefault(entry.Number) + 1;
            copies[entry.Number] = copy;
            var key = EntryKey(entry.Number, copy);
            fields[key] = entry.Text;
            if (entry.Speech.Length > 0)
            {
                fields[key + SpeechSuffix] = entry.Speech;
            }
        }

        return new GenericEsmRecord
        {
            FormId = formId,
            RecordType = RecordType,
            EditorId = ClassicRecordNaming.ToEditorId(folder + "_" + stem),
            FullName = stem + Extension,
            Fields = fields
        };
    }

    /// <summary>
    ///     The field key of an entry: its number for the first copy (<c>113</c>), then the copy's ordinal
    ///     (<c>113 (2nd)</c>, <c>113 (3rd)</c>, <c>113 (4th)</c>).
    /// </summary>
    /// <param name="number">The entry's number.</param>
    /// <param name="copy">Which copy of the number it is, from 1.</param>
    /// <returns>The key.</returns>
    public static string EntryKey(int number, int copy)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(copy, 1);
        var text = number.ToString(CultureInfo.InvariantCulture);
        return copy == 1 ? text : string.Create(CultureInfo.InvariantCulture, $"{text} ({copy}{Ordinal(copy)})");
    }

    /// <summary>
    ///     The entries a message-file record keeps, in file order, read back from its fields (<see cref="Build" />'s
    ///     keys): a field whose key begins with a digit is an entry, a key ending in <see cref="SpeechSuffix" /> the
    ///     speech field of the entry before it.
    /// </summary>
    /// <param name="record">A message-file record.</param>
    /// <returns>The entries.</returns>
    public static IReadOnlyList<FalloutMessageEntry> EntriesOf(GenericEsmRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var entries = new List<FalloutMessageEntry>();
        string? lastKey = null;
        foreach (var (key, value) in record.Fields)
        {
            if (key.Length == 0 || !char.IsAsciiDigit(key[0]) || value is not string text)
            {
                continue;
            }

            if (key.EndsWith(SpeechSuffix, StringComparison.Ordinal))
            {
                if (lastKey is not null && entries.Count > 0 &&
                    string.Equals(key[..^SpeechSuffix.Length], lastKey, StringComparison.Ordinal))
                {
                    entries[^1] = entries[^1] with { Speech = text };
                }

                continue;
            }

            var digits = 0;
            while (digits < key.Length && char.IsAsciiDigit(key[digits]))
            {
                digits++;
            }

            if (int.TryParse(key.AsSpan(0, digits), NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                entries.Add(new FalloutMessageEntry(number, string.Empty, text));
                lastKey = key;
            }
        }

        return entries;
    }

    /// <summary>The message file a record keeps, read back (<see cref="EntriesOf" />), named by its path.</summary>
    /// <param name="record">A message-file record.</param>
    /// <returns>The file.</returns>
    public static FalloutMessageFile MessagesOf(GenericEsmRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var name = record.Fields.GetValueOrDefault(FileField) as string ?? record.FullName ?? string.Empty;
        return FalloutMessageFile.FromEntries(name, EntriesOf(record));
    }

    private static string Ordinal(int copy)
    {
        return (copy % 100) switch
        {
            11 or 12 or 13 => "th",
            _ => (copy % 10) switch
            {
                1 => "st",
                2 => "nd",
                3 => "rd",
                _ => "th"
            }
        };
    }
}
