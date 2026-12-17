using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Coverage;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing;

internal readonly record struct EsmRecordDescriptor(
    string Signature,
    uint DataSize,
    uint Flags,
    uint FormId,
    long Offset,
    bool IsBigEndian);

internal readonly record struct EsmSubrecordDescriptor(
    string Signature,
    int DataOffset,
    int DataLength);

/// <summary>What <see cref="EsmDescriptorScanner" /> found in one plugin.</summary>
/// <param name="ScanResult">The records, their descriptor lists and the GRUP framing.</param>
/// <param name="GrupHeaders">Every group header in file order.</param>
/// <param name="FormIdMap">FormID to EditorID.</param>
/// <param name="LandRecords">
///     Each LAND the scan parsed while it had the payload inflated, in record order; null when the caller did not
///     ask (the extractLandRecords overload of <c>Scan</c>) and for TES3 framing. They still need their cells and
///     worlds: <see cref="EsmWorldExtractor.PublishLandRecords" />.
/// </param>
internal sealed record EsmDescriptorScanResult(
    EsmRecordScanResult ScanResult,
    List<GrupHeaderInfo> GrupHeaders,
    Dictionary<uint, string> FormIdMap,
    List<ExtractedLandRecord>? LandRecords = null);

internal static class EsmDescriptorScanner
{
    /// <summary>
    ///     Walks every record/GRUP in the plugin (TES3 or TES4+ framing), collecting record
    ///     descriptors, GRUP headers, and a FormID → EditorID map.
    /// </summary>
    /// <param name="onBytesScanned">
    ///     Optional progress callback invoked once per top-level record/GRUP with the byte offset consumed
    ///     so far. Callers should throttle their own reporting on large ESMs.
    /// </param>
    internal static EsmDescriptorScanResult Scan(
        ReadOnlySpan<byte> data, Action<long>? onBytesScanned = null, CancellationToken cancellationToken = default)
    {
        return Scan(data, onBytesScanned, false, cancellationToken);
    }

    /// <inheritdoc cref="Scan(ReadOnlySpan{byte}, Action{long}, CancellationToken)" />
    /// <param name="extractLandRecords">
    ///     Parse each TES4 LAND's terrain from the payload the scan already holds, so a caller that needs the
    ///     terrain does not inflate every LAND a second time (<see cref="EsmDescriptorScanResult.LandRecords" />).
    /// </param>
    internal static EsmDescriptorScanResult Scan(
        ReadOnlySpan<byte> data, Action<long>? onBytesScanned, bool extractLandRecords,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var scanResult = new EsmRecordScanResult();
        var grupHeaders = new List<GrupHeaderInfo>();
        scanResult.PlacementGroups = grupHeaders;
        var formIdMap = new Dictionary<uint, string>();
        var refrStates = new Dictionary<long, RefrState>();

        var bigEndian = EsmParser.IsBigEndian(data);
        var format = PluginFormat.Detect(data);

        // TES3 (Morrowind) is a flat record stream with a different framing — no GRUPs, no FormIDs,
        // 16-byte record headers, and 4-byte subrecord sizes. Walk it separately.
        if (GameProfiles.For(format.Game).IsTes3)
        {
            return ScanTes3(data, scanResult, grupHeaders, formIdMap, cancellationToken);
        }

        var walker = new EsmTes4RecordWalker(data, format, bigEndian);
        var toftMarkers = new List<ToftMarker>();
        var lands = extractLandRecords ? new List<ExtractedLandRecord>() : null;
        walker.Walk((bytes, offset, header) => ProcessRecord(bytes, offset, header, bigEndian, format, scanResult,
            formIdMap, refrStates, lands), grupHeaders, toftMarkers, onBytesScanned, cancellationToken);
        FinalizeRefrRecords(scanResult, refrStates);
        // The Oblivion Xbox 360 master's moved exterior blocks, tied to their worlds by its empty TOFT records.
        scanResult.ConsoleWorldRegions = OblivionConsoleWorldRegions.Build(toftMarkers, grupHeaders, format.Game);
        return new EsmDescriptorScanResult(scanResult, grupHeaders, formIdMap, lands);
    }

    /// <summary>Collects matching TES4 record headers from a mapping without reading unrelated record payloads.</summary>
    internal static EsmRecordScanResult ScanSelectedHeaders(IMemoryAccessor accessor, long length, PluginFormat format,
        bool bigEndian, BethesdaGame game, Func<string, bool> include, CancellationToken token)
    {
        var result = new EsmRecordScanResult { Game = game };
        var walker = new EsmTes4RecordWalker(accessor, length, format, bigEndian);
        walker.Walk((_, offset, header) =>
        {
            if (include(header.Signature))
            {
                result.MainRecords.Add(Describe(header, offset, bigEndian, format));
            }
        }, null, null, null, token);
        return result;
    }

    /// <summary>
    ///     Scan a Morrowind (TES3) plugin: a flat sequence of records with no GRUPs and no FormIDs.
    ///     Each record is a 16-byte header (Type + Data Size + Header1 + Flags) followed by its
    ///     subrecords, which use a 4-byte size field (vs 2-byte in TES4+). Sequential FormIDs are
    ///     synthesized so the FormID-keyed downstream pipeline can index the records. Subrecord-level
    ///     semantics differ entirely from TES4 — this enumerates record types and editor IDs so the
    ///     plugin loads and its structure is browsable; per-type field parsing is not modeled here.
    /// </summary>
    private static EsmDescriptorScanResult ScanTes3(
        ReadOnlySpan<byte> data,
        EsmRecordScanResult scanResult,
        List<GrupHeaderInfo> grupHeaders,
        Dictionary<uint, string> formIdMap,
        CancellationToken cancellationToken)
    {
        const int tes3HeaderSize = 16;
        uint syntheticFormId = 1;
        long offset = 0;
        scanResult.IsTes3 = true;

        while (offset + tes3HeaderSize <= data.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sig = ReadSignature(data[(int)offset..], false);
            if (!IsValidSignature(sig))
            {
                break;
            }

            var dataSize = ReadUInt32(data, (int)offset + 4, false);
            var flags = ReadUInt32(data, (int)offset + 12, false);
            var dataStart = offset + tes3HeaderSize;
            if (dataStart + dataSize > data.Length)
            {
                break;
            }

            var formId = syntheticFormId++;
            var record = new DetectedMainRecord(sig, dataSize, flags, formId, offset, false)
            {
                HeaderSize = tes3HeaderSize
            };
            scanResult.MainRecords.Add(record);

            ProcessTes3Subrecords(
                data.Slice((int)dataStart, (int)dataSize), record, formId, scanResult, formIdMap);

            offset = dataStart + dataSize;
        }

        return new EsmDescriptorScanResult(scanResult, grupHeaders, formIdMap);
    }

    private static void ProcessTes3Subrecords(
        ReadOnlySpan<byte> recordData,
        DetectedMainRecord record,
        uint formId,
        EsmRecordScanResult scanResult,
        Dictionary<uint, string> formIdMap)
    {
        var offset = 0;
        while (offset + 8 <= recordData.Length)
        {
            var sig = ReadSignature(recordData[offset..], false);
            if (!IsValidSignature(sig))
            {
                break;
            }

            var length = checked((int)ReadUInt32(recordData, offset + 4, false));
            offset += 8;
            if (length < 0 || offset + length > recordData.Length)
            {
                break;
            }

            var subData = recordData.Slice(offset, length);
            switch (sig)
            {
                case "NAME": // Morrowind's per-record object/editor ID
                {
                    var editorId = EsmStringUtils.ReadNullTermString(subData);
                    scanResult.EditorIds.Add(new EdidRecord(editorId, record.Offset));
                    if (!string.IsNullOrEmpty(editorId))
                    {
                        formIdMap.TryAdd(formId, editorId);
                    }

                    break;
                }
                case "FNAM": // display / full name
                    scanResult.FullNames.Add(new TextSubrecord(
                        "FULL", EsmStringUtils.ReadNullTermString(subData), record.Offset));
                    break;
                case "MODL":
                    scanResult.ModelPaths.Add(new TextSubrecord(
                        "MODL", EsmStringUtils.ReadNullTermString(subData), record.Offset));
                    break;
            }

            offset += length;
        }
    }

    /// <summary>The record list's entry for one record header.</summary>
    internal static DetectedMainRecord Describe(MainRecordHeader header, long offset, bool bigEndian, PluginFormat format)
    {
        return new DetectedMainRecord(header.Signature, header.DataSize, header.Flags, header.FormId, offset, bigEndian)
        {
            HeaderSize = format.RecordHeaderSize,
            FormVersion = header.FormVersion
        };
    }

    private static void ProcessRecord(
        ReadOnlySpan<byte> recordBytes,
        long offset,
        MainRecordHeader header,
        bool bigEndian,
        PluginFormat format,
        EsmRecordScanResult scanResult,
        Dictionary<uint, string> formIdMap,
        Dictionary<long, RefrState> refrStates,
        List<ExtractedLandRecord>? lands)
    {
        var record = Describe(header, offset, bigEndian, format);
        scanResult.MainRecords.Add(record);

        if (header.DataSize > recordBytes.Length - format.RecordHeaderSize)
        {
            return;
        }

        var recordData = recordBytes.Slice(format.RecordHeaderSize, (int)header.DataSize);
        if ((header.Flags & EsmParser.CompressedFlag) != 0 && recordData.Length > 4)
        {
            var decompressed = EsmParser.DecompressRecordData(recordData, bigEndian);
            if (decompressed == null)
            {
                return;
            }

            ProcessSubrecords(decompressed, record, scanResult, formIdMap, refrStates);
            AddLand(lands, decompressed, record);
            // The display-name pass reads this same payload through the same inflate. Without FULL bytes it
            // finds no name, and with clean bounds it reports no issue, so it can skip the second inflate.
            var payload = decompressed.AsSpan();
            if (payload.IndexOf("FULL"u8) < 0 && payload.IndexOf("LLUF"u8) < 0 &&
                EsmSubrecordUtils.FindBoundsIssue(payload, bigEndian) is null)
            {
                scanResult.CompressedRecordsWithoutFullName.Add(offset);
            }

            return;
        }

        ProcessSubrecords(recordData, record, scanResult, formIdMap, refrStates);
        if (lands is not null && record.RecordType == "LAND")
        {
            AddLand(lands, recordData.ToArray(), record);
        }
    }

    /// <summary>Parses a LAND's terrain from its payload, as the world extractor's own LAND pass does.</summary>
    private static void AddLand(List<ExtractedLandRecord>? lands, byte[] payload, DetectedMainRecord record)
    {
        if (lands is not null && record.RecordType == "LAND" &&
            EsmWorldExtractor.ExtractLandFromBuffer(payload, payload.Length, record) is { } land)
        {
            lands.Add(land);
        }
    }

    private static void ProcessSubrecords(
        ReadOnlySpan<byte> recordData,
        DetectedMainRecord record,
        EsmRecordScanResult scanResult,
        Dictionary<uint, string> formIdMap,
        Dictionary<long, RefrState> refrStates)
    {
        var offset = 0;
        uint? extendedSize = null;

        while (offset + EsmParser.SubrecordHeaderSize <= recordData.Length)
        {
            var sig = ReadSignature(recordData[offset..], record.IsBigEndian);
            if (!IsValidSignature(sig))
            {
                break;
            }

            var dataLen = ReadUInt16(recordData, offset + 4, record.IsBigEndian);
            offset += EsmParser.SubrecordHeaderSize;

            if (sig == "XXXX" && dataLen == 4 && offset + 4 <= recordData.Length)
            {
                extendedSize = ReadUInt32(recordData, offset, record.IsBigEndian);
                offset += 4;
                continue;
            }

            var effectiveLength = checked((int)(extendedSize ?? dataLen));
            extendedSize = null;
            if (effectiveLength < 0 || offset + effectiveLength > recordData.Length)
            {
                break;
            }

            var subData = recordData.Slice(offset, effectiveLength);
            ProcessSubrecord(sig, subData, record, scanResult, formIdMap, refrStates);
            offset += effectiveLength;
        }
    }

    private static void ProcessSubrecord(
        string sig,
        ReadOnlySpan<byte> subData,
        DetectedMainRecord record,
        EsmRecordScanResult scanResult,
        Dictionary<uint, string> formIdMap,
        Dictionary<long, RefrState> refrStates)
    {
        switch (sig)
        {
            case "EDID":
            {
                var editorId = EsmStringUtils.ReadNullTermString(subData);
                scanResult.EditorIds.Add(new EdidRecord(editorId, record.Offset));
                if (record.FormId != 0 && !string.IsNullOrEmpty(editorId))
                {
                    formIdMap.TryAdd(record.FormId, editorId);
                }

                AddRefrField(sig, subData, record, refrStates);
                break;
            }
            case "FULL":
                scanResult.FullNames.Add(new TextSubrecord("FULL", EsmStringUtils.ReadNullTermString(subData),
                    record.Offset));
                AddRefrField(sig, subData, record, refrStates);
                break;
            case "DESC":
                scanResult.Descriptions.Add(new TextSubrecord("DESC", EsmStringUtils.ReadNullTermString(subData),
                    record.Offset));
                break;
            case "MODL":
                scanResult.ModelPaths.Add(new TextSubrecord("MODL", EsmStringUtils.ReadNullTermString(subData),
                    record.Offset));
                break;
            case "ICON":
            case "MICO":
                scanResult.IconPaths.Add(new TextSubrecord(sig, EsmStringUtils.ReadNullTermString(subData),
                    record.Offset));
                break;
            case "NAME" when subData.Length >= 4:
                scanResult.NameReferences.Add(new NameSubrecord(ReadUInt32(subData, 0, record.IsBigEndian),
                    record.Offset, record.IsBigEndian));
                AddRefrField(sig, subData, record, refrStates);
                break;
            case "DATA" when subData.Length >= 24 && EsmDataExtractor.IsPositionRecord(record.RecordType):
                scanResult.Positions.Add(EsmDataExtractor.ExtractPosition(subData[..24].ToArray(), record.Offset,
                    record.IsBigEndian));
                AddRefrField(sig, subData, record, refrStates);
                break;
            case "CTDA" when ConditionSubrecordDecoder.IsSupportedBodyLength(subData.Length):
                scanResult.Conditions.Add(EsmDataExtractor.ExtractCondition(subData.ToArray(), record.Offset,
                    record.IsBigEndian));
                break;
            case "XCLC" when subData.Length >= 8 && record.RecordType == "CELL":
                scanResult.CellGrids.Add(new CellGridSubrecord
                {
                    GridX = ReadInt32(subData, 0, record.IsBigEndian),
                    GridY = ReadInt32(subData, 4, record.IsBigEndian),
                    CellFormId = record.FormId,
                    Offset = record.Offset,
                    IsBigEndian = record.IsBigEndian
                });
                break;
            default:
                AddRefrField(sig, subData, record, refrStates);
                break;
        }
    }

    private static void AddRefrField(
        string sig,
        ReadOnlySpan<byte> subData,
        DetectedMainRecord record,
        Dictionary<long, RefrState> refrStates)
    {
        if (!PlacedRecordTypes.IsPlaced(record.RecordType))
        {
            return;
        }

        var state = GetOrCreateRefrState(refrStates, record);
        switch (sig)
        {
            case "EDID":
                state.EditorId = EsmStringUtils.ReadNullTermString(subData);
                break;
            case "NAME" when subData.Length >= 4:
                state.BaseFormId = ReadUInt32(subData, 0, record.IsBigEndian);
                break;
            case "DATA" when subData.Length >= 24:
                state.Position = EsmDataExtractor.ExtractPosition(subData[..24].ToArray(), record.Offset,
                    record.IsBigEndian);
                break;
            case "XSCL" when subData.Length == 4:
                state.Scale = ReadSingle(subData, 0, record.IsBigEndian);
                break;
            case "XRDS" when subData.Length == 4:
                var radius = ReadSingle(subData, 0, record.IsBigEndian);
                // Signed ExtraRadius adjustment; negative retail values are intentional.
                if (float.IsFinite(radius))
                {
                    state.Radius = radius;
                }

                break;
            case "XOWN" when subData.Length == 4:
                state.OwnerFormId = ReadUInt32(subData, 0, record.IsBigEndian);
                break;
            case "XEZN" when subData.Length == 4:
                state.EncounterZoneFormId = ReadUInt32(subData, 0, record.IsBigEndian);
                break;
            // FO4/FO76 per-placement material swap (MSWP FormID) — re-skins the base's NIF by
            // substituting whole .bgsm materials (colorway skins, billboard ads).
            case "XMSP" when subData.Length == 4:
                state.MaterialSwapFormId = ReadUInt32(subData, 0, record.IsBigEndian);
                break;
            case "XEMI" when subData.Length == 4:
                state.EmittanceFormId = ReadUInt32(subData, 0, record.IsBigEndian);
                break;
            case "XCNT" when subData.Length >= 4:
                state.Count = (short)ReadInt32(subData, 0, record.IsBigEndian);
                break;
            case "XLOC" when subData.Length >= 20:
                state.LockLevel = subData[0];
                state.LockKeyFormId = ReadUInt32(subData, 4, record.IsBigEndian);
                state.LockFlags = subData[8];
                state.LockNumTries = ReadUInt32(subData, 12, record.IsBigEndian);
                state.LockTimesUnlocked = ReadUInt32(subData, 16, record.IsBigEndian);
                break;
            case "XTEL" when subData.Length >= 4:
                state.DestinationDoorFormId = ReadUInt32(subData, 0, record.IsBigEndian);
                if (subData.Length >= 28)
                {
                    state.TeleportPosRot = new PositionSubrecord(
                        ReadSingle(subData, 4, record.IsBigEndian),
                        ReadSingle(subData, 8, record.IsBigEndian),
                        ReadSingle(subData, 12, record.IsBigEndian),
                        ReadSingle(subData, 16, record.IsBigEndian),
                        ReadSingle(subData, 20, record.IsBigEndian),
                        ReadSingle(subData, 24, record.IsBigEndian),
                        record.Offset,
                        record.IsBigEndian);
                }

                if (subData.Length >= 29)
                {
                    state.TeleportFlags = subData[28];
                }

                break;
            case "XESP" when subData.Length >= 8:
                state.EnableParentFormId = ReadUInt32(subData, 0, record.IsBigEndian);
                state.EnableParentFlags = subData[4];
                break;
            case "XSRF" when subData.Length >= 4: // Special Rendering Flags (0x2 = Imposter)
                state.SpecialRenderingFlags = ReadUInt32(subData, 0, record.IsBigEndian);
                break;
            case "XLKR" when subData.Length >= 8:
                state.LinkedRefKeywordFormId = ReadUInt32(subData, 0, record.IsBigEndian);
                state.LinkedRefFormId = ReadUInt32(subData, 4, record.IsBigEndian);
                break;
            case "XLKR" when subData.Length == 4:
                state.LinkedRefFormId = ReadUInt32(subData, 0, record.IsBigEndian);
                break;
            case "XBSD" when subData.Length >= 20:
                state.BendableSpline = BendableSplineDataReader.ReadPlacement(subData, record.IsBigEndian);
                break;
            case "XPRM":
                state.DecalBox = PlacedDecalBox.WithBox(state.DecalBox, subData, record.IsBigEndian);
                break;
            case "XCDD":
                state.DecalBox = PlacedDecalBox.WithFullBox(state.DecalBox, subData, record.IsBigEndian);
                break;
            case "XPDD":
                state.DecalBox = PlacedDecalBox.WithFactors(state.DecalBox, subData, record.IsBigEndian);
                break;
            case "XMRK":
                state.IsMapMarker = true;
                break;
            case "TNAM" when subData.Length == 2:
                state.MarkerType = ReadUInt16(subData, 0, record.IsBigEndian);
                break;
            case "FULL":
                // Keep the RAW FULL bytes: in a localized plugin (Skyrim/FO4) this is a 4-byte string ID, not
                // inline text — the .STRINGS table needed to resolve it isn't loaded yet at scan time, so the
                // eager null-term decode yields garbage. The consumer (WorldRecordHandler.ExtractMapMarkers)
                // re-resolves these bytes via RecordParserContext.ReadFullName once the table is available.
                // The eager decode stays as a fallback for paths without a context (and is correct for
                // non-localized FNV/Xbox FULLs, which are inline strings).
                state.MarkerNameRaw = subData.ToArray();
                state.MarkerName = EsmStringUtils.ReadNullTermString(subData);
                break;
        }
    }

    private static void FinalizeRefrRecords(EsmRecordScanResult scanResult, Dictionary<long, RefrState> refrStates)
    {
        if (refrStates.Count == 0)
        {
            return;
        }

        foreach (var state in refrStates.Values)
        {
            if (state.BaseFormId == 0)
            {
                continue;
            }

            scanResult.RefrRecords.Add(new ExtractedRefrRecord
            {
                Header = state.Header,
                BaseFormId = state.BaseFormId,
                Position = state.Position,
                Scale = state.Scale,
                Radius = state.Radius,
                Count = state.Count,
                OwnerFormId = state.OwnerFormId,
                EncounterZoneFormId = state.EncounterZoneFormId,
                MaterialSwapFormId = state.MaterialSwapFormId,
                EmittanceFormId = state.EmittanceFormId,
                LockLevel = state.LockLevel,
                LockKeyFormId = state.LockKeyFormId,
                LockFlags = state.LockFlags,
                LockNumTries = state.LockNumTries,
                LockTimesUnlocked = state.LockTimesUnlocked,
                DestinationDoorFormId = state.DestinationDoorFormId,
                TeleportPosRot = state.TeleportPosRot,
                TeleportFlags = state.TeleportFlags,
                EnableParentFormId = state.EnableParentFormId,
                EnableParentFlags = state.EnableParentFlags,
                SpecialRenderingFlags = state.SpecialRenderingFlags,
                IsMapMarker = state.IsMapMarker,
                MarkerType = state.MarkerType,
                MarkerName = state.MarkerName,
                MarkerNameRaw = state.MarkerNameRaw,
                EditorId = state.EditorId,
                LinkedRefKeywordFormId = state.LinkedRefKeywordFormId,
                LinkedRefFormId = state.LinkedRefFormId,
                BendableSpline = state.BendableSpline,
                DecalBox = state.DecalBox
            });
        }

        refrStates.Clear();
    }

    private static RefrState GetOrCreateRefrState(Dictionary<long, RefrState> refrStates, DetectedMainRecord record)
    {
        if (refrStates.TryGetValue(record.Offset, out var state))
        {
            return state;
        }

        state = new RefrState(record);
        refrStates[record.Offset] = state;
        return state;
    }

    private static string ReadSignature(ReadOnlySpan<byte> data, bool bigEndian)
    {
        if (data.Length < 4)
        {
            return string.Empty;
        }

        // Pooled through the shared table: the descriptor scan visits every record in the file, so
        // this allocated one signature string per record on top of the parser's own.
        var (b0, b1, b2, b3) = bigEndian
            ? (data[3], data[2], data[1], data[0])
            : (data[0], data[1], data[2], data[3]);
        if (EsmSignaturePool.TryIntern(b0, b1, b2, b3, out var pooled))
        {
            return pooled;
        }

        Span<byte> ordered = stackalloc byte[4];
        ordered[0] = b0;
        ordered[1] = b1;
        ordered[2] = b2;
        ordered[3] = b3;
        return Encoding.ASCII.GetString(ordered);
    }

    private static bool IsValidSignature(string signature)
    {
        if (signature.Length != 4)
        {
            return false;
        }

        foreach (var c in signature)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c != '_')
            {
                return false;
            }
        }

        return true;
    }

    private static ushort ReadUInt16(ReadOnlySpan<byte> data, int offset, bool bigEndian)
    {
        return bigEndian
            ? BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset, 2))
            : BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(offset, 2));
    }

    private static uint ReadUInt32(ReadOnlySpan<byte> data, int offset, bool bigEndian)
    {
        return bigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(data.Slice(offset, 4))
            : BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset, 4));
    }

    private static int ReadInt32(ReadOnlySpan<byte> data, int offset, bool bigEndian)
    {
        return bigEndian
            ? BinaryPrimitives.ReadInt32BigEndian(data.Slice(offset, 4))
            : BinaryPrimitives.ReadInt32LittleEndian(data.Slice(offset, 4));
    }

    private static float ReadSingle(ReadOnlySpan<byte> data, int offset, bool bigEndian)
    {
        return bigEndian
            ? BinaryPrimitives.ReadSingleBigEndian(data.Slice(offset, 4))
            : BinaryPrimitives.ReadSingleLittleEndian(data.Slice(offset, 4));
    }

    private sealed class RefrState(DetectedMainRecord header)
    {
        public DetectedMainRecord Header { get; } = header;
        public uint BaseFormId { get; set; }
        public PositionSubrecord? Position { get; set; }
        public float Scale { get; set; } = 1.0f;
        public float? Radius { get; set; }
        public short? Count { get; set; }
        public uint? OwnerFormId { get; set; }
        public uint? EncounterZoneFormId { get; set; }
        public uint? MaterialSwapFormId { get; set; }
        public uint? EmittanceFormId { get; set; }
        public byte? LockLevel { get; set; }
        public uint? LockKeyFormId { get; set; }
        public byte? LockFlags { get; set; }
        public uint? LockNumTries { get; set; }
        public uint? LockTimesUnlocked { get; set; }
        public uint? DestinationDoorFormId { get; set; }
        public PositionSubrecord? TeleportPosRot { get; set; }
        public byte? TeleportFlags { get; set; }
        public uint? EnableParentFormId { get; set; }
        public byte? EnableParentFlags { get; set; }
        public uint? SpecialRenderingFlags { get; set; }
        public uint? LinkedRefKeywordFormId { get; set; }
        public uint? LinkedRefFormId { get; set; }
        public BendableSplinePlacementData? BendableSpline { get; set; }
        public PlacedDecalBox? DecalBox { get; set; }
        public bool IsMapMarker { get; set; }
        public ushort? MarkerType { get; set; }
        public string? MarkerName { get; set; }

        /// <summary>
        ///     Raw FULL subrecord bytes (a 4-byte string ID in a localized plugin) for late resolution
        ///     against the .STRINGS table, which isn't loaded at scan time. See the FULL case above.
        /// </summary>
        public byte[]? MarkerNameRaw { get; set; }

        public string? EditorId { get; set; }
    }
}
