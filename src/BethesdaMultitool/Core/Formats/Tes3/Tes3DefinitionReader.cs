using System.Buffers;
using System.Collections.ObjectModel;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>Reads original object definitions for the record browser and consumers of typed TES3 data.</summary>
internal sealed class Tes3DefinitionReader(RecordParserContext context, bool includeDisplayFields)
{
    private const int ScriptNameLength = 32;
    private const int MaxFieldsPerRecord = 256;
    private readonly IReadOnlyDictionary<string, RecordDef>? _schema =
        includeDisplayFields ? EsmSchemas.IndexForGame(BethesdaGame.Morrowind) : null;

    /// <summary>Reads only the requested definition types with their original scan-assigned IDs and deletion flags.</summary>
    internal RecordCollection ReadDefinitions(IReadOnlySet<string> types, CancellationToken cancellationToken)
    {
        var records = new List<GenericEsmRecord>();
        var editorIds = new Dictionary<uint, string>();
        var names = new Dictionary<uint, string>();
        var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            foreach (var record in context.ScanResult.MainRecords)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!types.Contains(record.RecordType)) continue;
                var parsed = Read(record, buffer).Record;
                records.Add(parsed);
                if (!string.IsNullOrEmpty(parsed.EditorId)) editorIds[record.FormId] = parsed.EditorId;
                if (!string.IsNullOrEmpty(parsed.FullName)) names[record.FormId] = parsed.FullName;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
        return new RecordCollection
        {
            IsTes3 = true,
            Game = context.Game,
            GenericRecords = records,
            TotalRecordsProcessed = records.Count,
            FormIdToEditorId = editorIds,
            FormIdToDisplayName = names
        };
    }

    /// <summary>Reads the original header and typed TES3 data. Detailed browsing also decodes the field tables.</summary>
    internal (GenericEsmRecord Record, List<RawSubrecord> Subs) Read(DetectedMainRecord record, byte[] buffer)
    {
        var read = context.ReadRecordData(record, buffer);
        if (read == null)
        {
            return (new GenericEsmRecord
            {
                FormId = record.FormId,
                RecordType = record.RecordType,
                EditorId = context.GetEditorId(record.FormId),
                Tes3 = Tes3RecordData.Empty,
                Offset = record.Offset,
                IsBigEndian = false
            }, []);
        }

        var (data, dataSize) = read.Value;
        var type = record.RecordType;

        string? editorId = null;
        string? fullName = null;
        string? modelPath = null;
        var fields = includeDisplayFields ? new Dictionary<string, object?>(StringComparer.Ordinal) : null;
        var sigCounts = includeDisplayFields ? new Dictionary<string, int>(StringComparer.Ordinal) : null;
        var rawSubs = new List<RawSubrecord>();
        var decodedCount = 0;
        var truncated = 0;

        foreach (var sub in Tes3SubrecordUtils.IterateSubrecords(data, dataSize))
        {
            var span = data.AsSpan(sub.DataOffset, sub.DataLength);
            var sig = sub.Signature;

            // Captured once for the schema decode below and (for DIAL/INFO) the dialogue extractor.
            rawSubs.Add(new RawSubrecord(sig, span.ToArray()));

            // Header-level fields: surfaced via EditorId / FullName / ModelPath rather than the table.
            if (TryCaptureHeaderField(type, sig, span, ref editorId, ref fullName, ref modelPath) || fields is null)
            {
                continue;
            }

            if (decodedCount >= MaxFieldsPerRecord)
            {
                truncated++;
                continue;
            }

            var owner = NextOwnerKey(sigCounts!, sig);
            foreach (var field in Tes3SubrecordDecoder.Decode(type, sig, span))
            {
                fields[$"{owner}.{field.Name}"] = field.Value;
            }

            decodedCount++;
        }

        if (truncated > 0 && fields is not null)
        {
            fields["(more).subrecords"] = $"+{truncated} additional subrecords not shown";
        }

        // Schema-driven DecodedTree (the GUI Records tab renders this via EsmBrowserTreeBuilder's
        // early-return, identical to the TES4 family). The legacy Fields above stay for the CLI/report/
        // semdiff surfaces. TES3 is little-endian and refs are strings, so no FormID resolver is needed. Its text
        // is Windows-1252, decoded as the cursor and the record-data readers decode it (tes3Text).
        IReadOnlyList<DecodedNode>? tree = null;
        if (_schema != null && _schema.TryGetValue(type, out var def))
        {
            tree = SchemaRecordDecoder.Decode(def, rawSubs, tes3Text: true);
        }

        return (new GenericEsmRecord
        {
            FormId = record.FormId,
            RecordType = type,
            EditorId = editorId ?? context.GetEditorId(record.FormId),
            FullName = fullName,
            ModelPath = modelPath,
            Fields = fields ?? (IReadOnlyDictionary<string, object?>)ReadOnlyDictionary<string, object?>.Empty,
            DecodedTree = tree,
            // Beside the Fields and the tree above, which every existing TES3 consumer keeps reading.
            Tes3 = Tes3RecordDataReader.Read(type, rawSubs, record.Flags),
            Offset = record.Offset,
            IsBigEndian = false
        }, rawSubs);
    }

    // Pulls the id / display-name / model out into the record header. Returns true when the subrecord
    // was consumed as a header field (and should not also appear in the generic field table).
    private static bool TryCaptureHeaderField(
        string type, string sig, ReadOnlySpan<byte> span,
        ref string? editorId, ref string? fullName, ref string? modelPath)
    {
        switch (sig)
        {
            case "MODL":
                modelPath = ReadString(span);
                return true;

            case "NAME" when type == "INFO":
                // INFO's NAME is the spoken response text, not an id; keep a short preview as the name
                // and let the full text appear in the field table.
                fullName = Preview(ReadString(span));
                return false;

            case "INAM" when type == "INFO":
                editorId = ReadString(span);
                return true;

            case "NAME" when type == "CELL":
                editorId = ReadString(span);
                fullName ??= editorId;
                return true;

            case "NAME":
                editorId = ReadString(span);
                return true;

            // A BODY's FNAM is the race whose skin the part is (xEdit's 'Skin Race', wbDefinitionsTES3.pas line 980)
            // and a SOUN's the sound's file (xEdit's 'Sound Filename', line 2315), not names: each stays in the field
            // table and the decoded tree, and the record is titled by its id (RECORDS-POLISH-1: the boot part
            // a_netch_m_boot_f opened as "Argonian", a sound as its .wav). xEdit gives BODY, GLOB and SOUN no name
            // FNAM (wbKnownSubRecordSignaturesNoFNAM). Tes3IdIndex names no BODY, and a SOUN now has no FullName.
            case "FNAM" when type is not ("GLOB" or "BODY" or "SOUN"):
                fullName = ReadString(span);
                return true;

            // A SCPT has no NAME: its id is the first 32 bytes of SCHD, zero-padded (xEdit's layout,
            // Tes3Schema.g.cs:1399-1403; measured: 632 of 632 SCPT records of Morrowind.esm start with a 52-byte
            // SCHD and none has a NAME). A SCHD shorter than 32 bytes gives no id. SCHD is not consumed: it stays
            // in the field table and the decoded tree.
            case "SCHD" when type == "SCPT":
                if (span.Length >= ScriptNameLength &&
                    new Tes3Cursor(span).ReadFixedString(ScriptNameLength) is { Length: > 0 } scriptId)
                {
                    editorId = scriptId;
                }

                return false;

            default:
                return false;
        }
    }

    private static string NextOwnerKey(Dictionary<string, int> sigCounts, string sig)
    {
        var n = sigCounts.GetValueOrDefault(sig) + 1;
        sigCounts[sig] = n;
        return n == 1 ? sig : $"{sig} {n}";
    }

    private static string ReadString(ReadOnlySpan<byte> span)
    {
        var c = new Tes3Cursor(span);
        return c.ReadRemainingString();
    }

    private static string Preview(string text)
    {
        text = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return text.Length <= 60 ? text : text[..57] + "...";
    }
}
