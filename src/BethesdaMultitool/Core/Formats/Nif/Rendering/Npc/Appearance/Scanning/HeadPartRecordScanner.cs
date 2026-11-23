using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;

/// <summary>Parses a head-part (HDPT) record into a scan entry of its mesh and extra-parts references.</summary>
internal static class HeadPartRecordScanner
{
    internal static HdptScanEntry? Process(
        byte[] esmData,
        bool bigEndian,
        AnalyzerRecordInfo record,
        BethesdaGame game = BethesdaGame.Unknown)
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
        var nonAsciiEditorId = false;
        string? modelPath = null;
        SkyrimHeadPartType? partType = null;
        var extraParts = new List<uint>();
        var morphs = new List<HeadPartMorphReference>();
        uint? pendingMorphType = null;
        var malformedMorphs = false;

        foreach (var subrecord in subrecords)
        {
            if (pendingMorphType.HasValue && subrecord.Signature is not ("NAM0" or "NAM1"))
            {
                malformedMorphs = true;
                pendingMorphType = null;
            }

            switch (subrecord.Signature)
            {
                case "EDID":
                    nonAsciiEditorId = subrecord.Data.TakeWhile(value => value != 0).Any(value => value > 0x7F);
                    editorId = EsmRecordParser.GetSubrecordString(subrecord);
                    break;
                case "MODL":
                    modelPath = EsmRecordParser.GetSubrecordString(subrecord);
                    break;
                case "PNAM" when game is BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76 && subrecord.Data.Length == 4:
                    partType = (SkyrimHeadPartType)BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian);
                    break;
                case "HNAM" when game is BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76 && subrecord.Data.Length == 4:
                    extraParts.Add(BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian));
                    break;
                case "NAM0" when game is BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76:
                    malformedMorphs |= pendingMorphType.HasValue || subrecord.Data.Length != 4;
                    pendingMorphType = subrecord.Data.Length == 4
                        ? BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian)
                        : null;
                    break;
                case "NAM1" when game is BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76:
                    var path = EsmRecordParser.GetSubrecordString(subrecord);
                    if (pendingMorphType is { } morphType && !string.IsNullOrWhiteSpace(path))
                    {
                        morphs.Add(new HeadPartMorphReference(morphType, path));
                    }
                    else
                    {
                        malformedMorphs = true;
                    }

                    pendingMorphType = null;
                    break;
            }
        }

        return new HdptScanEntry
        {
            EditorId = editorId,
            HasNonAsciiEditorId = nonAsciiEditorId,
            ModelPath = modelPath,
            PartType = partType,
            ExtraPartFormIds = extraParts.AsReadOnly(),
            Morphs = morphs.AsReadOnly(),
            HasMalformedMorphReferences = malformedMorphs || pendingMorphType.HasValue
        };
    }
}
