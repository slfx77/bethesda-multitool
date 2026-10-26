using System.Buffers;
using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;

internal sealed class MiscRecordHandler(RecordParserContext context) : RecordHandlerBase(context)
{
    #region Generic Records

    /// <summary>
    ///     Parse records of the given type into GenericEsmRecord instances.
    ///     Captures EDID, FULL, MODL, OBND as named properties, and all other
    ///     subrecords into the Fields dictionary using schema-based parsing when available.
    /// </summary>
    internal List<GenericEsmRecord> ParseGenericRecords(string recordType)
    {
        var records = new List<GenericEsmRecord>();

        if (Context.Accessor == null)
        {
            foreach (var record in Context.GetRecordsByType(recordType))
            {
                records.Add(new GenericEsmRecord
                {
                    FormId = record.FormId,
                    RecordType = recordType,
                    EditorId = Context.GetEditorId(record.FormId),
                    FullName = Context.FormIdToFullName.GetValueOrDefault(record.FormId),
                    Offset = record.Offset,
                    IsBigEndian = record.IsBigEndian
                });
            }

            return records;
        }

        var buffer = ArrayPool<byte>.Shared.Rent(4096);
        try
        {
            foreach (var record in Context.GetRecordsByType(recordType))
            {
                var recordData = Context.ReadRecordData(record, buffer);
                if (recordData == null)
                {
                    records.Add(new GenericEsmRecord
                    {
                        FormId = record.FormId,
                        RecordType = recordType,
                        EditorId = Context.GetEditorId(record.FormId),
                        FullName = Context.FormIdToFullName.GetValueOrDefault(record.FormId),
                        Offset = record.Offset,
                        IsBigEndian = record.IsBigEndian
                    });
                    continue;
                }

                var (data, dataSize) = recordData.Value;

                string? editorId = null;
                string? fullName = null;
                string? modelPath = null;
                ObjectBounds? bounds = null;
                var fields = new Dictionary<string, object?>();

                foreach (var sub in EsmSubrecordUtils.IterateSubrecords(data, dataSize, record.IsBigEndian))
                {
                    var subData = data.AsSpan(sub.DataOffset, sub.DataLength);

                    switch (sub.Signature)
                    {
                        case "EDID":
                            editorId = EsmStringUtils.ReadNullTermString(subData);
                            if (!string.IsNullOrEmpty(editorId))
                            {
                                Context.FormIdToEditorId[record.FormId] = editorId;
                            }

                            break;
                        case "FULL":
                            fullName = Context.ReadFullName(subData);
                            break;
                        case "MODL":
                            modelPath = EsmStringUtils.ReadNullTermString(subData);
                            break;
                        case "OBND" when sub.DataLength == 12:
                            bounds = RecordParserContext.ReadObjectBounds(subData, record.IsBigEndian);
                            break;
                        default:
                        {
                            // Try schema-based parsing first
                            if (SubrecordSchemaView.TryRead(sub.Signature, recordType, subData, record.IsBigEndian) is
                                { } v)
                            {
                                fields[sub.Signature] = v.Raw;
                                break;
                            }

                            // String subrecords (common patterns)
                            if (sub.Signature is "ICON" or "ICO2" or "MICO" or "DESC"
                                or "NNAM" or "TX00" or "TX01" or "TX02" or "TX03" or "TX04" or "TX05")
                            {
                                fields[sub.Signature] = EsmStringUtils.ReadNullTermString(subData);
                                break;
                            }

                            // FormID subrecords (4 bytes)
                            if (sub.DataLength == 4 && sub.Signature is "SCRI" or "SNAM"
                                    or "VNAM" or "LNAM" or "RNAM" or "WNAM" or "XNAM" or "ONAM"
                                    or "INAM" or "TNAM" or "YNAM" or "ZNAM" or "HNAM" or "DNAM"
                                    or "NAM1" or "NAM8" or "NAM9" or "NAM0")
                            {
                                var formId = RecordParserContext.ReadFormId(subData, record.IsBigEndian);
                                if (formId != 0)
                                {
                                    fields[sub.Signature] = formId;
                                }

                                break;
                            }

                            // Store raw bytes for unrecognized subrecords
                            if (sub.DataLength > 0)
                            {
                                var raw = new byte[sub.DataLength];
                                subData.CopyTo(raw);
                                fields[sub.Signature] = raw;
                            }

                            break;
                        }
                    }
                }

                records.Add(new GenericEsmRecord
                {
                    FormId = record.FormId,
                    RecordType = recordType,
                    EditorId = editorId ?? Context.GetEditorId(record.FormId),
                    FullName = fullName,
                    ModelPath = modelPath,
                    Bounds = bounds,
                    Fields = fields,
                    Offset = record.Offset,
                    IsBigEndian = record.IsBigEndian
                });
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return records;
    }

    #endregion

    #region Game Settings

    /// <summary>
    ///     Parse all Game Setting (GMST) records from the scan result.
    /// </summary>
    internal List<GameSettingRecord> ParseGameSettings()
    {
        return ParseRecordList("GMST", 512, ParseGameSettingFromAccessor,
            record => new GameSettingRecord
            {
                FormId = record.FormId,
                EditorId = Context.GetEditorId(record.FormId),
                Offset = record.Offset,
                IsBigEndian = record.IsBigEndian
            });
    }

    private GameSettingRecord? ParseGameSettingFromAccessor(DetectedMainRecord record, byte[] buffer)
    {
        var recordData = Context.ReadRecordData(record, buffer);
        if (recordData == null)
        {
            return new GameSettingRecord
            {
                FormId = record.FormId,
                EditorId = Context.GetEditorId(record.FormId),
                Offset = record.Offset,
                IsBigEndian = record.IsBigEndian
            };
        }

        var (data, dataSize) = recordData.Value;

        string? editorId = null;
        byte[]? dataValue = null;
        var rawEvidence = Context.Game == BethesdaGame.Skyrim
            ? ReadGameSettingEvidence(data.AsSpan(0, dataSize), record.IsBigEndian)
            : null;

        foreach (var sub in EsmSubrecordUtils.IterateSubrecords(data, dataSize, record.IsBigEndian))
        {
            switch (sub.Signature)
            {
                case "EDID":
                    editorId = EsmStringUtils.ReadNullTermString(data.AsSpan(sub.DataOffset, sub.DataLength));
                    if (!string.IsNullOrEmpty(editorId))
                    {
                        Context.FormIdToEditorId[record.FormId] = editorId;
                    }

                    break;
                case "DATA":
                    dataValue = new byte[sub.DataLength];
                    Array.Copy(data, sub.DataOffset, dataValue, 0, sub.DataLength);
                    break;
            }
        }

        // Determine type from first letter of EditorId
        var valueType = GameSettingType.Integer;
        float? floatValue = null;
        int? intValue = null;
        string? stringValue = null;

        if (!string.IsNullOrEmpty(editorId) && dataValue != null)
        {
            var typeChar = char.ToLowerInvariant(editorId[0]);
            switch (typeChar)
            {
                case 'f' when dataValue.Length >= 4:
                    valueType = GameSettingType.Float;
                    floatValue = record.IsBigEndian
                        ? BinaryPrimitives.ReadSingleBigEndian(dataValue)
                        : BinaryPrimitives.ReadSingleLittleEndian(dataValue);
                    break;
                case 'i' when dataValue.Length >= 4:
                    valueType = GameSettingType.Integer;
                    intValue = record.IsBigEndian
                        ? BinaryPrimitives.ReadInt32BigEndian(dataValue)
                        : BinaryPrimitives.ReadInt32LittleEndian(dataValue);
                    break;
                case 'b' when dataValue.Length >= 4:
                    valueType = GameSettingType.Boolean;
                    intValue = record.IsBigEndian
                        ? BinaryPrimitives.ReadInt32BigEndian(dataValue)
                        : BinaryPrimitives.ReadInt32LittleEndian(dataValue);
                    break;
                case 's':
                    valueType = GameSettingType.String;
                    stringValue = EsmStringUtils.ReadNullTermString(dataValue);
                    break;
            }
        }

        return new GameSettingRecord
        {
            FormId = record.FormId,
            EditorId = editorId,
            ValueType = valueType,
            FloatValue = floatValue,
            IntValue = intValue,
            StringValue = stringValue,
            Offset = record.Offset,
            IsBigEndian = record.IsBigEndian,
            RawEvidence = rawEvidence
        };
    }

    /// <summary>Inspects original Skyrim GMST framing and identities without changing permissive typed parsing.</summary>
    /// <param name="data">The complete decompressed record payload, bounded by its source record.</param>
    /// <param name="bigEndian">The source byte order, including reversed subrecord signatures.</param>
    /// <returns>Owned field evidence; malformed tails and duplicate fields remain explicit rather than selecting a prefix.</returns>
    private GameSettingRawEvidence ReadGameSettingEvidence(ReadOnlySpan<byte> data, bool bigEndian)
    {
        var identities = new List<string>();
        var diagnostics = new List<string>();
        var offset = 0;
        uint? extendedSize = null;
        var framingComplete = true;
        var validIdentities = true;
        var dataCount = 0;
        var exactDataExtent = false;
        while (offset < data.Length)
        {
            Context.CancellationToken.ThrowIfCancellationRequested();
            if (data.Length - offset < 6)
            {
                diagnostics.Add("GMST has an incomplete subrecord header.");
                framingComplete = false;
                break;
            }

            var signature = EsmSubrecordUtils.ReadSignatureAsUInt32(data[offset..], bigEndian);
            var size = bigEndian
                ? BinaryPrimitives.ReadUInt16BigEndian(data[(offset + 4)..])
                : BinaryPrimitives.ReadUInt16LittleEndian(data[(offset + 4)..]);
            offset += 6;
            if (signature == 0x58585858u) // XXXX
            {
                if (extendedSize.HasValue || size != 4 || data.Length - offset < 4)
                {
                    diagnostics.Add("GMST has an invalid extended-size marker.");
                    framingComplete = false;
                    break;
                }
                extendedSize = bigEndian
                    ? BinaryPrimitives.ReadUInt32BigEndian(data[offset..])
                    : BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
                offset += 4;
                continue;
            }

            var extent = extendedSize ?? size;
            extendedSize = null;
            if (extent > (uint)(data.Length - offset))
            {
                diagnostics.Add("GMST has a truncated declared subrecord payload.");
                framingComplete = false;
                break;
            }
            var field = data.Slice(offset, (int)extent);
            if (signature == 0x44494445u) // EDID
            {
                var identity = EsmStringUtils.ReadNullTermString(field);
                identities.Add(identity);
                if (string.IsNullOrWhiteSpace(identity) || identity.Any(char.IsControl) ||
                    field.IndexOf((byte)0) != field.Length - 1)
                {
                    validIdentities = false;
                    diagnostics.Add("GMST has an empty, unterminated or malformed EDID field.");
                }
            }
            else if (signature == 0x41544144u) // DATA
            {
                dataCount++;
                exactDataExtent = field.Length == 4;
                if (!exactDataExtent)
                {
                    diagnostics.Add("GMST DATA is not exactly four bytes for numeric admission.");
                }
            }
            offset += (int)extent;
        }
        if (extendedSize.HasValue)
        {
            framingComplete = false;
            diagnostics.Add("GMST has an extended-size marker without a following subrecord.");
        }
        if (identities.Count != 1)
        {
            diagnostics.Add("GMST requires exactly one EDID for numeric admission.");
        }
        if (dataCount != 1)
        {
            diagnostics.Add("GMST requires exactly one DATA field for numeric admission.");
        }
        var completeIdentities = framingComplete && validIdentities && identities.Count > 0;
        var exactFloatData = completeIdentities && identities.Count == 1 &&
            char.ToLowerInvariant(identities[0][0]) == 'f' && dataCount == 1 && exactDataExtent;
        Context.CancellationToken.ThrowIfCancellationRequested();
        return new GameSettingRawEvidence(identities.ToArray(), framingComplete, completeIdentities,
            exactFloatData, diagnostics.ToArray());
    }

    #endregion
}
