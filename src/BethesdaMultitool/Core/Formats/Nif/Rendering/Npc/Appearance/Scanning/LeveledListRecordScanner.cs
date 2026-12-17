using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;

/// <summary>Parses the retail metadata and entries authored in a leveled-list (LVLI/LVLN) record.</summary>
internal static class LeveledListRecordScanner
{
    internal static LeveledListScanEntry? Process(
        byte[] esmData,
        bool bigEndian,
        AnalyzerRecordInfo record)
    {
        var recordData = NpcRecordDataReader.ReadRecordData(
            esmData,
            bigEndian,
            record);
        if (recordData == null)
        {
            return null;
        }

        var subrecords = EsmRecordParser.ParseSubrecords(recordData, bigEndian);
        string? editorId = null;
        byte chanceNone = 0;
        byte flags = 0;
        var entries = new List<LeveledEntry>();
        var sawLeveledMetadata = false;
        // Fallout 76 keeps only the item in LVLO; the entry's chance none (LVOV), quantity (LVIV) and minimum level
        // (LVLV) follow it as floats. Conditions on an entry (CTDA) are not read.
        uint? item = null;
        float? quantity = null, minimumLevel = null, entryChanceNone = null;
        var chanceNoneValue = false;

        foreach (var subrecord in subrecords)
        {
            switch (subrecord.Signature)
            {
                case "EDID":
                    editorId = EsmRecordParser.GetSubrecordString(subrecord);
                    break;
                case "LVLD" when subrecord.Data.Length >= 1:
                    chanceNone = subrecord.Data[0];
                    sawLeveledMetadata = true;
                    break;
                case "LVLF" when subrecord.Data.Length >= 1:
                    flags = subrecord.Data[0];
                    sawLeveledMetadata = true;
                    break;
                case "LVCV" when subrecord.Data.Length == 4:
                    if (Whole(BinaryUtils.ReadFloat(subrecord.Data, 0, bigEndian)) is not { } percent || percent > 100)
                    {
                        return null;
                    }
                    chanceNone = (byte)percent;
                    chanceNoneValue = true;
                    sawLeveledMetadata = true;
                    break;
                case "LVCT" or "LVLG" when chanceNoneValue && subrecord.Data.AsSpan().ContainsAnyExcept((byte)0):
                    // Fallout 76: the chance none is taken from a curve table or a global, not the value stored here.
                    return null;
                case "LVLO" when subrecord.Data.Length == 4:
                    if (!AddSeventySixEntry())
                    {
                        return null;
                    }
                    item = BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian);
                    sawLeveledMetadata = true;
                    break;
                case "LVOV" when item is not null && subrecord.Data.Length == 4:
                    entryChanceNone = BinaryUtils.ReadFloat(subrecord.Data, 0, bigEndian);
                    break;
                case "LVIV" when item is not null && subrecord.Data.Length == 4:
                    quantity = BinaryUtils.ReadFloat(subrecord.Data, 0, bigEndian);
                    break;
                case "LVLV" when item is not null && subrecord.Data.Length == 4:
                    minimumLevel = BinaryUtils.ReadFloat(subrecord.Data, 0, bigEndian);
                    break;
                case "LVOC" or "LVOT" or "LVIG" or "LVIT" or "LVOG" or "LVLT"
                    when item is not null && subrecord.Data.AsSpan().ContainsAnyExcept((byte)0):
                    // The entry's chance none, quantity or minimum level is taken from a global or a curve table.
                    return null;
                case "LVLO" when subrecord.Data.Length >= 8:
                {
                    var level = BinaryUtils.ReadUInt16(subrecord.Data, 0, bigEndian);
                    var entryFormId = BinaryUtils.ReadUInt32(subrecord.Data, 4, bigEndian);
                    var count = subrecord.Data.Length >= 10
                        ? BinaryUtils.ReadUInt16(subrecord.Data, 8, bigEndian)
                        : (ushort)1;
                    if (entryFormId != 0)
                    {
                        entries.Add(new LeveledEntry(level, entryFormId, count));
                    }

                    sawLeveledMetadata = true;
                    break;
                }
            }
        }

        if (!AddSeventySixEntry())
        {
            return null;
        }

        return sawLeveledMetadata
            ? new LeveledListScanEntry
            {
                EditorId = editorId,
                ChanceNone = chanceNone,
                Flags = flags,
                Entries = entries
            }
            : null;

        // A Fallout 76 entry is kept when its numbers are whole and it is never left out by chance; otherwise the list
        // is refused rather than read as something else.
        bool AddSeventySixEntry()
        {
            if (item is null)
            {
                return true;
            }
            if (Whole(quantity) is not { } count || Whole(minimumLevel) is not { } level || entryChanceNone is not (null or 0f))
            {
                return false;
            }
            if (item.Value != 0)
            {
                entries.Add(new LeveledEntry(level, item.Value, count));
            }
            item = null;
            quantity = minimumLevel = entryChanceNone = null;
            return true;
        }
    }

    private static ushort? Whole(float? value) =>
        value is { } number && float.IsFinite(number) && number >= 0 && number <= ushort.MaxValue && number == MathF.Floor(number)
            ? (ushort)number
            : null;
}
