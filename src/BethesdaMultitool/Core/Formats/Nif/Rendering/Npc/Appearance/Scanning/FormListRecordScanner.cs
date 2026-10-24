using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;

/// <summary>Parses a form-list (FLST) record into its ordered list of member FormIDs.</summary>
internal static class FormListRecordScanner
{
    internal static List<uint>? Process(
        byte[] esmData,
        bool bigEndian,
        AnalyzerRecordInfo record,
        string memberSignature = "LNAM")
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
        var formIds = new List<uint>();

        foreach (var subrecord in subrecords)
        {
            if (memberSignature == "INAM" && subrecord.Signature == "INAM" && subrecord.Data.Length % 4 != 0)
            {
                return null;
            }

            if (subrecord.Signature != memberSignature || subrecord.Data.Length % 4 != 0 ||
                (memberSignature == "LNAM" && subrecord.Data.Length != 4))
            {
                continue;
            }

            for (var offset = 0; offset < subrecord.Data.Length; offset += 4)
            {
                var formId = BinaryUtils.ReadUInt32(subrecord.Data, offset, bigEndian);
                if (formId != 0)
                {
                    formIds.Add(formId);
                }
            }
        }

        return formIds.Count > 0 || memberSignature == "INAM" ? formIds : null;
    }
}
