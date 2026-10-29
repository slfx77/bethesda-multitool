using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;

/// <summary>Retains original-Skyrim ammunition models and the quiver limit without weapon ranking or inventory selection.</summary>
internal static class OriginalSkyrimAmmoRecordScanner
{
    /// <summary>Decodes one AMMO model and its complete optional alternate-texture declaration.</summary>
    /// <param name="data">Borrowed plugin or selected-record bytes; never changed or retained.</param>
    /// <param name="bigEndian">Record byte order; MODS entry fields remain little-endian.</param>
    /// <param name="record">Borrowed descriptor locating the AMMO payload in <paramref name="data"/>.</param>
    /// <returns>Owned detached metadata. Unavailable or malformed declarations retain the AMMO identity with preparation issues.</returns>
    /// <exception cref="ArgumentNullException">The bytes or descriptor are null.</exception>
    /// <remarks>Work and temporary storage are linear in the decoded record and its subrecords, using the existing
    /// decompression reader. No source lease escapes. This scanner does not interpret Fallout-style DATA fields.</remarks>
    internal static OriginalSkyrimAmmoScanEntry Process(byte[] data, bool bigEndian, AnalyzerRecordInfo record)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(record);
        var bytes = NpcRecordDataReader.ReadRecordData(data, bigEndian, record);
        if (bytes is null)
        {
            return new OriginalSkyrimAmmoScanEntry
            {
                FormId = record.FormId,
                PreparationIssues = ["Skyrim AMMO payload is unavailable."]
            };
        }

        var fields = EsmRecordParser.ParseSubrecords(bytes, bigEndian);
        if (!HasCompleteFraming(bytes, fields, bigEndian))
        {
            return new OriginalSkyrimAmmoScanEntry
            {
                FormId = record.FormId,
                PreparationIssues = ["Skyrim AMMO subrecord framing is incomplete or malformed."]
            };
        }

        var issues = new List<string>();
        string? editorId = null;
        string? model = null;
        var modelCount = 0;
        var alternateCount = 0;
        IReadOnlyList<AlternateTextureEntry> alternates = [];
        foreach (var field in fields)
        {
            switch (field.Signature)
            {
                case "EDID":
                    editorId = EsmRecordParser.GetSubrecordString(field);
                    break;
                case "MODL":
                    modelCount++;
                    model = EsmRecordParser.GetSubrecordString(field);
                    break;
                case "MODS":
                    alternateCount++;
                    if (!AlternateTextureParser.TryParseComplete(field.Data, bigEndian, out alternates))
                    {
                        issues.Add("Skyrim AMMO MODS alternate textures are incomplete or malformed.");
                    }
                    break;
            }
        }

        if (modelCount != 1 || string.IsNullOrWhiteSpace(model))
        {
            issues.Add("Skyrim AMMO requires one nonempty MODL model declaration.");
            model = null;
        }
        if (alternateCount > 1)
        {
            issues.Add("Skyrim AMMO has duplicate MODS alternate-texture declarations.");
            alternates = [];
        }

        return new OriginalSkyrimAmmoScanEntry
        {
            FormId = record.FormId,
            EditorId = editorId,
            ModelPath = model,
            AlternateTextures = alternates,
            PreparationIssues = issues.AsReadOnly()
        };
    }

    /// <summary>Retains an authored iMaxArrowsInQuiver override without treating unreadable settings as absent.</summary>
    /// <param name="data">Borrowed plugin or selected-record bytes; never changed or retained.</param>
    /// <param name="bigEndian">Byte order of subrecord lengths and the signed integer value.</param>
    /// <param name="record">Borrowed descriptor locating a GMST payload.</param>
    /// <returns>Owned override metadata or an explicit unreadable-setting issue; null only for complete unrelated settings.</returns>
    /// <exception cref="ArgumentNullException">The bytes or descriptor are null.</exception>
    /// <remarks>Linear in decoded payload size and field count, using the existing decompression reader.
    /// Only the source-qualified value twenty is admitted; other integers retain their value and a preparation issue.</remarks>
    internal static OriginalSkyrimQuiverSettingScanEntry? ProcessQuiverSetting(
        byte[] data, bool bigEndian, AnalyzerRecordInfo record)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(record);
        var bytes = NpcRecordDataReader.ReadRecordData(data, bigEndian, record);
        var fields = bytes is null ? [] : EsmRecordParser.ParseSubrecords(bytes, bigEndian);
        if (bytes is null || !HasCompleteFraming(bytes, fields, bigEndian))
        {
            return new OriginalSkyrimQuiverSettingScanEntry
            {
                FormId = record.FormId,
                PreparationIssues = ["Skyrim GMST payload is unavailable or malformed; a quiver-limit override cannot be excluded."]
            };
        }

        var names = fields.Where(field => field.Signature == "EDID").ToArray();
        var named = names.FirstOrDefault(field => string.Equals(EsmRecordParser.GetSubrecordString(field),
            "iMaxArrowsInQuiver", StringComparison.OrdinalIgnoreCase));
        if (names.Length > 0 && named is null &&
            names.All(field => !string.IsNullOrWhiteSpace(EsmRecordParser.GetSubrecordString(field))))
        {
            return null;
        }

        var issues = new List<string>();
        var editorId = named is null ? null : EsmRecordParser.GetSubrecordString(named);
        if (names.Length != 1 || editorId is null || named!.Data.Length != editorId.Length + 1 || named.Data[^1] != 0)
        {
            issues.Add("Skyrim quiver-limit GMST requires one complete EDID declaration.");
        }
        var values = fields.Where(field => field.Signature == "DATA").ToArray();
        int? maximum = null;
        if (values.Length == 1 && values[0].Data.Length == 4)
        {
            maximum = BinaryUtils.ReadInt32(values[0].Data, 0, bigEndian);
            if (maximum != 20)
            {
                issues.Add($"Skyrim iMaxArrowsInQuiver value {maximum} is outside the qualified default twenty.");
            }
        }
        else
        {
            issues.Add("Skyrim iMaxArrowsInQuiver requires one four-byte DATA declaration.");
        }
        return new OriginalSkyrimQuiverSettingScanEntry
        {
            FormId = record.FormId, EditorId = editorId, MaximumArrows = maximum,
            PreparationIssues = issues.AsReadOnly()
        };
    }

    /// <summary>Rejects a tolerant-parser prefix unless it accounts for every original subrecord byte.</summary>
    /// <param name="bytes">Borrowed complete decoded record payload.</param>
    /// <param name="fields">Borrowed parsed fields with original header offsets.</param>
    /// <param name="bigEndian">Byte order of ordinary and extended payload lengths.</param>
    /// <returns>True only for contiguous complete framing, including valid single XXXX prefixes.</returns>
    /// <remarks>Linear in field count, with constant additional storage; malformed extents return false.</remarks>
    private static bool HasCompleteFraming(byte[] bytes, IReadOnlyList<AnalyzerSubrecordInfo> fields, bool bigEndian)
    {
        var expectedOffset = 0;
        foreach (var field in fields)
        {
            if (field.Offset < expectedOffset || field.Offset > bytes.Length - 6 || field.Signature == "XXXX" ||
                field.Signature.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_'))
            {
                return false;
            }
            if (field.Offset != expectedOffset)
            {
                if (field.Offset - expectedOffset != 10 || expectedOffset > bytes.Length - 10 ||
                    BinaryUtils.ReadUInt32(bytes, expectedOffset, bigEndian) != 0x58585858 ||
                    BinaryUtils.ReadUInt16(bytes, expectedOffset + 4, bigEndian) != 4 ||
                    BinaryUtils.ReadUInt32(bytes, expectedOffset + 6, bigEndian) != field.Data.Length)
                {
                    return false;
                }
            }
            else if (BinaryUtils.ReadUInt16(bytes, field.Offset + 4, bigEndian) != field.Data.Length)
            {
                return false;
            }
            if (field.Data.Length > bytes.Length - field.Offset - 6)
            {
                return false;
            }
            expectedOffset = field.Offset + 6 + field.Data.Length;
        }
        return expectedOffset == bytes.Length;
    }
}
