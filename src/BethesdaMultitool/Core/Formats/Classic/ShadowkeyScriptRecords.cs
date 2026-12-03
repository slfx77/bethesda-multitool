using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>The created <c>.ent</c> rows of one zone that load one script, and how many.</summary>
/// <param name="Zone">The zone's stem.</param>
/// <param name="Rows">The rows of that zone that load the script.</param>
internal sealed record ShadowkeyScriptZoneRows(string Zone, int Rows);

/// <summary>
///     The script records of a Shadowkey (2004, N-Gage) application directory: one <c>SSIM</c> per file of the script
///     index (<see cref="ShadowkeyScriptInventory" />), its FormID <see cref="ShadowkeyRecordSource.ScriptDomain" /> and
///     the 24-bit name hash of its key (<see cref="ClassicNameHash.Of" />), its EditorID the key with its extension
///     (<see cref="ClassicRecordNaming.ToEditorId" />: <c>azra_s</c>, <c>monsters_goblin_s</c>). Each file read is parsed
///     once by <see cref="ShadowkeySimkinScript.ParseText" />, and four fields say what that reader kept and skipped
///     (<see cref="ShadowkeyScriptReaderFields" />); a kept method's Members line also counts its statements and
///     blocks, cut once per file (<see cref="ShadowkeySimkinStatements" />). The scripts are byte text, kept as
///     Latin-1 (every byte one character, U+0000 to U+00FF); the install's binary files are LITTLE-endian (the
///     N-Gage's ARM), which nothing here reads.
///     <para>
///         Fields, in this order: <c>File</c> (the relative path as the install spells it), <c>Folder</c> (the part
///         before its last backslash, or <c>(root)</c>), <c>Bytes</c> (long: the bytes read, else the listed size),
///         <c>LineEndings</c> (<see cref="DescribeLineEndings" />, when the bytes were read), then <c>Reader</c>,
///         <c>Members</c>, <c>Skipped</c> and <c>ReaderNotes</c> (<see cref="ShadowkeyScriptReaderFields" />, when the
///         bytes were read), <c>Opens</c> (its naming calls, <see cref="ShadowkeyMenuOpenings" />), <c>PlacementsLoading</c>
///         (int: the created rows of every zone that load the file), <c>ZonesLoading</c> (per zone, its stem and its
///         rows, in the order the zones are visited, when there is a row), <c>OtherSpellings</c> (the later spellings of
///         the key, which get no record, when there is one), then <c>Source</c> (the bytes as Latin-1, unchanged: no line
///         end converted, nothing trimmed or replaced) or <c>SourceOmitted</c> (why there is none). The FULL name is
///         <c>File</c>.
///     </para>
///     <para>
///         Bounds: a script past <see cref="ShadowkeyScriptInventory.MaximumScriptBytes" /> keeps its record without its
///         source; the sources are kept, in key order, while their total stays within <see cref="MaximumSourceBytes" />,
///         and from the first file that would pass it every later file that was read names the bound instead (retail
///         1,057,138 bytes in all, the largest file 21,784; measured 2026-11-17).
///     </para>
/// </summary>
internal static class ShadowkeyScriptRecords
{
    /// <summary>Bits of the FormID index an <c>SSIM</c> spends on its key's name hash.</summary>
    public const int HashBits = 24;

    /// <summary>The most source bytes the script records of one install keep together (16 MiB).</summary>
    public const long MaximumSourceBytes = 16L * 1024 * 1024;

    private const string RootFolder = "(root)";
    private const string FileField = "File";
    private const string FolderField = "Folder";
    private const string BytesField = "Bytes";
    private const string LineEndingsField = "LineEndings";
    private const string OpensField = "Opens";
    private const string PlacementsLoadingField = "PlacementsLoading";
    private const string ZonesLoadingField = "ZonesLoading";
    private const string OtherSpellingsField = "OtherSpellings";
    private const string SourceField = "Source";
    private const string SourceOmittedField = "SourceOmitted";
    private const string NotReadReason = "the file did not read";

    /// <summary>The FormID of the script record of <paramref name="key" />: the script domain and the key's 24-bit hash.</summary>
    /// <param name="key">The normalized relative path (the hash ignores case).</param>
    /// <returns>The FormID.</returns>
    public static uint FormIdOf(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return ClassicFormIdScheme.Compose(ShadowkeyRecordSource.ScriptDomain, ClassicNameHash.Of(key, HashBits));
    }

    /// <summary>The EditorID of the script record of <paramref name="key" />: the key with its extension, letters and digits kept.</summary>
    /// <param name="key">The normalized relative path.</param>
    /// <returns>The EditorID, for example <c>monsters_goblin_s</c>.</returns>
    public static string EditorIdOf(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return ClassicRecordNaming.ToEditorId(key);
    }

    /// <summary>
    ///     The line ends of a file, counted on its bytes in one pass: a CR followed by an LF is one CR LF (both bytes
    ///     taken), another CR a lone CR, another LF a lone LF. The kinds present, in the order CR LF, CR, LF: none gives
    ///     <c>none</c>; one gives <c>CR LF only</c>, <c>CR only</c> or <c>LF only</c>; several give <c>mixed: </c> and
    ///     each kind with its count, joined by ", " (<c>mixed: CR LF 120, CR 3</c>).
    /// </summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <returns>The description.</returns>
    public static string DescribeLineEndings(ReadOnlySpan<byte> bytes)
    {
        var crlf = 0;
        var cr = 0;
        var lf = 0;
        var i = 0;
        while (i < bytes.Length)
        {
            if (bytes[i] == (byte)'\r')
            {
                if (i + 1 < bytes.Length && bytes[i + 1] == (byte)'\n')
                {
                    crlf++;
                    i += 2;
                    continue;
                }

                cr++;
            }
            else if (bytes[i] == (byte)'\n')
            {
                lf++;
            }

            i++;
        }

        var kinds = new List<(string Name, int Count)>(3);
        if (crlf > 0)
        {
            kinds.Add(("CR LF", crlf));
        }

        if (cr > 0)
        {
            kinds.Add(("CR", cr));
        }

        if (lf > 0)
        {
            kinds.Add(("LF", lf));
        }

        return kinds.Count switch
        {
            0 => "none",
            1 => kinds[0].Name + " only",
            _ => "mixed: " + string.Join(", ",
                kinds.Select(static kind => string.Create(CultureInfo.InvariantCulture, $"{kind.Name} {kind.Count}")))
        };
    }

    /// <summary>The script records of <paramref name="scripts" />, in their order.</summary>
    /// <param name="install">The mounted install the files are read from.</param>
    /// <param name="scripts">The script index (<see cref="ShadowkeyScriptInventory.List" />).</param>
    /// <param name="rows">Per key, the zones whose created rows load it and how many rows each.</param>
    /// <param name="cancellationToken">Checked before each file.</param>
    /// <returns>The records.</returns>
    public static List<GenericEsmRecord> Build(
        IGameFileSystem install,
        IReadOnlyList<ShadowkeyScriptFile> scripts,
        Dictionary<string, List<ShadowkeyScriptZoneRows>> rows,
        CancellationToken cancellationToken)
    {
        return Build(install, scripts, rows, ShadowkeyScriptInventory.MaximumScriptBytes, MaximumSourceBytes,
            cancellationToken);
    }

    /// <summary>The records, with the two byte bounds given (tests reach them with small ones).</summary>
    /// <param name="install">The mounted install the files are read from.</param>
    /// <param name="scripts">The script index.</param>
    /// <param name="rows">Per key, the zones whose created rows load it and how many rows each.</param>
    /// <param name="maximumScriptBytes">The most bytes of one file kept.</param>
    /// <param name="maximumSourceBytes">The most source bytes kept together.</param>
    /// <param name="cancellationToken">Checked before each file.</param>
    /// <returns>The records.</returns>
    internal static List<GenericEsmRecord> Build(
        IGameFileSystem install,
        IReadOnlyList<ShadowkeyScriptFile> scripts,
        Dictionary<string, List<ShadowkeyScriptZoneRows>> rows,
        int maximumScriptBytes,
        long maximumSourceBytes,
        CancellationToken cancellationToken)
    {
        return Build(install, scripts, rows, maximumScriptBytes, maximumSourceBytes, null, cancellationToken);
    }

    /// <summary>The records, with the two byte bounds given, and each file that was read as the records parsed it.</summary>
    /// <param name="install">The mounted install the files are read from.</param>
    /// <param name="scripts">The script index.</param>
    /// <param name="rows">Per key, the zones whose created rows load it and how many rows each.</param>
    /// <param name="maximumScriptBytes">The most bytes of one file kept.</param>
    /// <param name="maximumSourceBytes">The most source bytes kept together.</param>
    /// <param name="parsed">When not null, receives one parsed script per file whose bytes were read, in record order.</param>
    /// <param name="cancellationToken">Checked before each file.</param>
    /// <returns>The records.</returns>
    internal static List<GenericEsmRecord> Build(
        IGameFileSystem install,
        IReadOnlyList<ShadowkeyScriptFile> scripts,
        Dictionary<string, List<ShadowkeyScriptZoneRows>> rows,
        int maximumScriptBytes,
        long maximumSourceBytes,
        List<ShadowkeyParsedScript>? parsed,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(scripts);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumScriptBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumSourceBytes);
        cancellationToken.ThrowIfCancellationRequested();

        var records = new List<GenericEsmRecord>(scripts.Count);
        var keys = scripts.Select(static s => s.Key).ToHashSet(StringComparer.Ordinal);
        var keptBytes = 0L;
        var totalPassed = false;
        foreach (var script in scripts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = Read(install, script, maximumScriptBytes, out var omitted);
            if (bytes is not null)
            {
                if (!totalPassed && keptBytes + bytes.LongLength <= maximumSourceBytes)
                {
                    keptBytes += bytes.LongLength;
                }
                else
                {
                    totalPassed = true;
                    omitted = string.Create(CultureInfo.InvariantCulture,
                        $"the install's script sources pass the {maximumSourceBytes} bytes the records keep together");
                }
            }

            records.Add(BuildRecord(script, rows, keys, bytes, omitted, out var parsedScript, cancellationToken));
            if (parsed is not null && parsedScript is not null)
            {
                parsed.Add(parsedScript);
            }
        }

        return records;
    }

    /// <summary>
    ///     One file's bytes, or null with the reason: past the byte bound by its listed size, or not read by the file
    ///     system (an archive entry whose stored size understates its bytes lands here too).
    /// </summary>
    private static byte[]? Read(
        IGameFileSystem install, ShadowkeyScriptFile script, int maximumScriptBytes, out string? omitted)
    {
        if (script.Size > maximumScriptBytes)
        {
            omitted = string.Create(CultureInfo.InvariantCulture,
                $"the install lists the file at {script.Size} bytes, more than the {maximumScriptBytes} bytes a script record keeps");
            return null;
        }

        if (install.TryReadAllBytesBounded(script.VirtualPath, maximumScriptBytes) is { } read)
        {
            omitted = null;
            return read.Data;
        }

        omitted = NotReadReason;
        return null;
    }

    /// <summary>One script record; the fields and the FULL name as the type's summary states them.</summary>
    private static GenericEsmRecord BuildRecord(
        ShadowkeyScriptFile script,
        Dictionary<string, List<ShadowkeyScriptZoneRows>> rows,
        HashSet<string> keys,
        byte[]? bytes,
        string? omitted,
        out ShadowkeyParsedScript? parsedScript,
        CancellationToken cancellationToken)
    {
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [FileField] = script.RelativePath,
            [FolderField] = FolderOf(script.RelativePath),
            [BytesField] = bytes?.LongLength ?? script.Size
        };

        string? text = null;
        parsedScript = null;
        if (bytes is not null)
        {
            fields[LineEndingsField] = DescribeLineEndings(bytes);
            text = Encoding.Latin1.GetString(bytes);
            var starts = ShadowkeySimkinLines.Starts(text);
            var simkin = ShadowkeySimkinScript.ParseText(text, script.Key, true);
            var bodies = new ShadowkeySimkinBody[simkin.Methods.Count];
            for (var m = 0; m < bodies.Length; m++)
            {
                bodies[m] = ShadowkeySimkinStatements.Read(simkin.Methods[m], text, starts, cancellationToken);
            }

            parsedScript = new ShadowkeyParsedScript(script.Key, script.RelativePath, text, simkin, starts)
            {
                Bodies = bodies
            };
            ShadowkeyScriptReaderFields.Add(fields, parsedScript, cancellationToken);
            if (OpensOf(parsedScript, keys, cancellationToken) is { } opens)
            {
                fields[OpensField] = opens;
            }
        }

        var placements = 0;
        string? zonesLoading = null;
        if (rows.TryGetValue(script.Key, out var zones) && zones.Count > 0)
        {
            placements = zones.Sum(static zone => zone.Rows);
            zonesLoading = string.Join(", ",
                zones.Select(static zone => string.Create(CultureInfo.InvariantCulture, $"{zone.Zone} {zone.Rows}")));
        }

        fields[PlacementsLoadingField] = placements;
        if (placements > 0 && zonesLoading is not null)
        {
            fields[ZonesLoadingField] = zonesLoading;
        }

        if (script.OtherSpellings.Count > 0)
        {
            fields[OtherSpellingsField] = string.Join(", ", script.OtherSpellings);
        }

        if (bytes is not null && omitted is null)
        {
            fields[SourceField] = text;
        }
        else if (omitted is not null)
        {
            fields[SourceOmittedField] = omitted;
        }

        return new GenericEsmRecord
        {
            FormId = FormIdOf(script.Key),
            RecordType = ShadowkeyRecordSource.ScriptRecordType,
            EditorId = EditorIdOf(script.Key),
            FullName = script.RelativePath,
            Fields = fields
        };
    }

    /// <summary>
    ///     The Opens field: the script's naming calls (<see cref="ShadowkeyMenuOpenings.Find" />) in line order,
    ///     <c>{member} line {L}: {Method}("{name}") -> {key}</c>, or for a call in tokens the reader skipped
    ///     <c>line {L}, in tokens BMT's reader skipped: OpenMenu("{name}") -> {key}</c>, the key being
    ///     <c>no script of this name (BMT's name rule)</c> when no file has it; at most
    ///     <see cref="ShadowkeyMenuRecords.MaximumListLines" /> lines, then how many more; null when there is none.
    /// </summary>
    private static string? OpensOf(ShadowkeyParsedScript script, HashSet<string> keys,
        CancellationToken cancellationToken)
    {
        var lines = ShadowkeyMenuOpenings.Find([script], keys, cancellationToken)
            .OrderBy(static naming => naming.Line)
            .Select(OpensLine)
            .ToList();
        return ShadowkeyMenuRecords.Bounded(lines, ShadowkeyMenuRecords.MaximumListLines, string.Empty);
    }

    private static string OpensLine(ShadowkeyMenuNaming naming)
    {
        var named = "(\"" + ShadowkeySimkinLines.Escape(naming.NameAsRead) + "\") -> " +
                    (naming.Target ?? "no script of this name (BMT's name rule)");
        return naming.InSkippedTokens
            ? string.Create(CultureInfo.InvariantCulture, $"line {naming.Line}, in tokens BMT's reader skipped: OpenMenu") +
              named
            : naming.Member + string.Create(CultureInfo.InvariantCulture, $" line {naming.Line}: ") +
              ShadowkeyMenuOpenings.NameOf(naming.Method) + named;
    }

    /// <summary>The part of a relative path before its last backslash, or <c>(root)</c>.</summary>
    private static string FolderOf(string relativePath)
    {
        var slash = relativePath.LastIndexOf('\\');
        return slash < 0 ? RootFolder : relativePath[..slash];
    }
}
