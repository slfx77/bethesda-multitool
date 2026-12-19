using System.Buffers.Binary;
using System.Collections.Frozen;
using System.Diagnostics;
using System.IO.Compression;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Inspection;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing;

/// <summary>
///     Scans a TES4 plugin for a lookup of definitions: the parser then gets every record outside the placed world.
///     <para>
///         Cells, placements, landscape and navmeshes are most of a master's records and most of its load, and no
///         definition's panel reads them. Three things of theirs it does read, and the scan keeps those: every
///         record's editor ID, the display name of each record left out, and the object each placed reference places
///         (a script variable is named through the object its owner places).
///     </para>
/// </summary>
internal static class EsmDefinitionScanner
{
    /// <summary>The placed world. An ID that any record of these types holds needs the full load.</summary>
    private static readonly FrozenSet<string> WorldTypes = FrozenSet.ToFrozenSet(
    [
        "REFR", "ACHR", "ACRE", "PGRE", "PMIS", "PBEA", "PARW", "PCBE", "PFLA", "PHZD", "PBAR", "PCON", "LAND", "NAVM",
        "NAVI", "PGRD", "ROAD", "CELL", "WRLD"
    ], StringComparer.Ordinal);

    /// <summary>
    ///     World types with nothing to keep but a rare editor ID, which comes first. These are large, and the later
    ///     games compress them, so only their start is inflated. LAND has no editor ID and is not read.
    /// </summary>
    private static readonly FrozenSet<string> StartOnlyTypes =
        FrozenSet.ToFrozenSet(["NAVM", "NAVI", "PGRD", "ROAD"], StringComparer.Ordinal);

    /// <summary>How much of a <see cref="StartOnlyTypes" /> record is inflated: more than any editor ID needs.</summary>
    private const int StartLength = 512;

    /// <summary>
    ///     Scans the plugin, or returns null when the lookup needs the full load: a game not listed here, an ID no
    ///     record holds, or one a record of the placed world holds.
    /// </summary>
    /// <param name="filePath">The plugin on disk.</param>
    /// <param name="ids">FormIDs in hexadecimal, or editor IDs in any case, as <c>show</c> takes them.</param>
    /// <param name="progress">The analysis progress sink.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    internal static AnalysisResult? TryAnalyze(string filePath, IReadOnlyList<string> ids,
        IProgress<AnalysisProgress>? progress, CancellationToken cancellationToken)
    {
        // Both loads were compared over every definition of these games' masters (Starfield: every 25th surface tree).
        if (GameDetector.DetectFromFile(filePath).Game is not (BethesdaGame.Oblivion or BethesdaGame.Fallout3 or
            BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76 or
            BethesdaGame.Starfield))
        {
            return null;
        }

        var stopwatch = Stopwatch.StartNew();
        progress?.Report(new AnalysisProgress { Phase = "Loading", PercentComplete = 4 });
        var data = File.ReadAllBytes(filePath);
        if (EsmParser.ParseFileHeader(data) is not { } header)
        {
            return null;
        }

        progress?.Report(new AnalysisProgress
        {
            Phase = "Scanning Records",
            PercentComplete = 10,
            TotalBytes = data.LongLength
        });
        var bigEndian = EsmParser.IsBigEndian(data);
        var format = PluginFormat.Detect(data);
        var records = new List<DetectedMainRecord>();
        var groups = new List<GrupHeaderInfo>();
        new EsmTes4RecordWalker(data, format, bigEndian).Walk(
            (_, offset, record) => records.Add(EsmDescriptorScanner.Describe(record, offset, bigEndian, format)),
            groups, null, null, cancellationToken);

        var lookup = new Lookup(ids);
        if (!AreDefinitions(lookup.FormIds, records))
        {
            return null;
        }

        foreach (var record in records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (record.RecordType != "LAND")
            {
                lookup.Read(record, Payload(data, record));
            }
        }

        if (!lookup.FoundEveryEditorId || !AreDefinitions(lookup.NamedFormIds, records))
        {
            return null;
        }

        var fileName = Path.GetFileName(filePath);
        var result = new AnalysisResult
        {
            FilePath = filePath,
            FileSize = data.LongLength,
            BuildType = bigEndian ? "Xbox 360 ESM" : "PC ESM",
            FormIdMap = lookup.EditorIdByFormId,
            EsmRecords = new EsmRecordScanResult
            {
                Game = GameDetector.DetectFromBytes(data, fileName).Game,
                PluginMasterCount = header.Masters.Count,
                PluginFileName = fileName,
                PluginMasterFileNames = header.Masters,
                MainRecords = records.FindAll(static record => !WorldTypes.Contains(record.RecordType)),
                EditorIds = lookup.EditorIds,
                FullNames = lookup.FullNames,
                LeftOutNames = lookup.LeftOutNames,
                PlacementBases = lookup.PlacementBases,
                TopicToInfoMap = EsmFileAnalyzer.BuildAllMaps(
                    records.FindAll(static record => record.RecordType == "INFO"),
                    groups.FindAll(static group => group.GroupType == 7), [], cancellationToken).TopicToInfo
            }
        };
        result.AnalysisTime = stopwatch.Elapsed;
        progress?.Report(new AnalysisProgress
        {
            Phase = "Analysis Complete",
            PercentComplete = 80,
            FilesFound = result.EsmRecords.MainRecords.Count
        });
        return result;
    }

    /// <summary>Whether records hold each of these FormIDs, and none of those records is of the placed world.</summary>
    private static bool AreDefinitions(HashSet<uint> formIds, List<DetectedMainRecord> records)
    {
        if (formIds.Contains(0))
        {
            return false;
        }

        var found = new HashSet<uint>();
        foreach (var record in records)
        {
            if (!formIds.Contains(record.FormId))
            {
                continue;
            }

            if (WorldTypes.Contains(record.RecordType))
            {
                return false;
            }

            found.Add(record.FormId);
        }

        return found.Count == formIds.Count;
    }

    /// <summary>
    ///     The record's subrecords, inflated if stored compressed, and then of <see cref="StartOnlyTypes" /> the first
    ///     bytes alone; empty when the file does not hold them whole.
    /// </summary>
    private static ReadOnlySpan<byte> Payload(byte[] data, DetectedMainRecord record)
    {
        var start = record.Offset + record.HeaderSize;
        if (record.DataSize > data.LongLength - start)
        {
            return [];
        }

        var stored = data.AsSpan((int)start, (int)record.DataSize);
        if (!record.IsCompressed || stored.Length <= 4)
        {
            return stored;
        }

        return StartOnlyTypes.Contains(record.RecordType)
            ? InflateStart(data, (int)start + 4, stored.Length - 4)
            : EsmParser.DecompressRecordData(stored, record.IsBigEndian);
    }

    private static ReadOnlySpan<byte> InflateStart(byte[] data, int start, int length)
    {
        var result = new byte[StartLength];
        try
        {
            using var zlib = new ZLibStream(new MemoryStream(data, start, length), CompressionMode.Decompress);
            return result.AsSpan(0, zlib.ReadAtLeast(result, result.Length, false));
        }
        catch (InvalidDataException)
        {
            return [];
        }
    }

    /// <summary>What a lookup asks for, and the names and placement links read on the way to it.</summary>
    private sealed class Lookup
    {
        private static readonly uint Edid = EsmSubrecordUtils.SignatureToUInt32("EDID");
        private static readonly uint Full = EsmSubrecordUtils.SignatureToUInt32("FULL");
        private static readonly uint Name = EsmSubrecordUtils.SignatureToUInt32("NAME");
        private static readonly uint Extended = EsmSubrecordUtils.SignatureToUInt32("XXXX");

        private readonly HashSet<string> _editorIds = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _foundEditorIds = new(StringComparer.OrdinalIgnoreCase);

        internal Lookup(IReadOnlyList<string> ids)
        {
            foreach (var id in ids)
            {
                if (PlacementQuery.TryParseFormId(id, out var formId))
                {
                    FormIds.Add(formId);
                }
                else
                {
                    _editorIds.Add(id);
                }
            }
        }

        internal HashSet<uint> FormIds { get; } = [];

        /// <summary>The FormIDs of the records that hold an editor ID asked for.</summary>
        internal HashSet<uint> NamedFormIds { get; } = [];

        internal bool FoundEveryEditorId => _foundEditorIds.Count == _editorIds.Count;
        internal Dictionary<uint, string> EditorIdByFormId { get; } = [];
        internal List<EdidRecord> EditorIds { get; } = [];
        internal List<TextSubrecord> FullNames { get; } = [];
        internal List<LeftOutName> LeftOutNames { get; } = [];
        internal List<PlacementBase> PlacementBases { get; } = [];

        /// <summary>
        ///     Keeps one record's names and placement link. The bounds rules are the full scan's: a payload is read up
        ///     to the first signature or length that cannot be one.
        /// </summary>
        internal void Read(DetectedMainRecord record, ReadOnlySpan<byte> payload)
        {
            // The links the full load makes (EsmWorldExtractor): a hazard or a projectile stands in its cell's
            // PlacedHazards there and is named by its own ID, so a link here would name it by its base instead.
            var isPlacement = PlacedRecordTypes.IsReference(record.RecordType) || record.RecordType == "PGRE";
            uint baseFormId = 0;
            uint? extendedLength = null;
            while (payload.Length >= EsmParser.SubrecordHeaderSize)
            {
                var signature = EsmSubrecordUtils.ReadSignatureAsUInt32(payload, record.IsBigEndian);
                var storedLength = record.IsBigEndian
                    ? BinaryPrimitives.ReadUInt16BigEndian(payload[4..])
                    : BinaryPrimitives.ReadUInt16LittleEndian(payload[4..]);
                payload = payload[EsmParser.SubrecordHeaderSize..];
                if (signature == Extended && storedLength == 4 && payload.Length >= 4)
                {
                    extendedLength = RecordParserContext.ReadFormId(payload, record.IsBigEndian);
                    payload = payload[4..];
                    continue;
                }

                var length = extendedLength ?? storedLength;
                extendedLength = null;
                if (length > payload.Length || !IsSignature(signature))
                {
                    break;
                }

                var body = payload[..(int)length];
                payload = payload[(int)length..];
                if (signature == Edid)
                {
                    ReadEditorId(record, body);
                }
                else if (signature == Full)
                {
                    ReadFullName(record, body);
                }
                else if (signature == Name && isPlacement && length >= 4)
                {
                    baseFormId = RecordParserContext.ReadFormId(body, record.IsBigEndian);
                }
            }

            if (baseFormId != 0 && record.FormId != 0)
            {
                PlacementBases.Add(new PlacementBase(record.FormId, baseFormId, record.RecordType));
            }
        }

        private void ReadEditorId(DetectedMainRecord record, ReadOnlySpan<byte> body)
        {
            var editorId = EsmStringUtils.ReadNullTermString(body);
            EditorIds.Add(new EdidRecord(editorId, record.Offset));
            if (record.FormId != 0 && !string.IsNullOrEmpty(editorId))
            {
                EditorIdByFormId.TryAdd(record.FormId, editorId);
            }

            if (_editorIds.Contains(editorId))
            {
                _foundEditorIds.Add(editorId);
                NamedFormIds.Add(record.FormId);
            }
        }

        private void ReadFullName(DetectedMainRecord record, ReadOnlySpan<byte> body)
        {
            if (!WorldTypes.Contains(record.RecordType))
            {
                FullNames.Add(new TextSubrecord("FULL", EsmStringUtils.ReadNullTermString(body), record.Offset));
            }
            else if (record.FormId != 0)
            {
                // Kept as stored: a localized plugin's name is a string ID, and its tables are not open yet.
                LeftOutNames.Add(new LeftOutName(record.FormId, record.RecordType, body.ToArray()));
            }
        }

        private static bool IsSignature(uint signature)
        {
            for (var shift = 0; shift < 32; shift += 8)
            {
                var character = (char)(byte)(signature >> shift);
                if (!char.IsAsciiLetterOrDigit(character) && character != '_')
                {
                    return false;
                }
            }

            return true;
        }
    }
}
