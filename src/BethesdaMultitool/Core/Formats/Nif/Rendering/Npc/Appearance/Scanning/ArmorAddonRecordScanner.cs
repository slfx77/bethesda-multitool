using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;

/// <summary>Parses an armor add-on (ARMA) record into a scan entry of its biped-slot meshes for NPC assembly.</summary>
internal static class ArmorAddonRecordScanner
{
    internal static ArmaAddonScanEntry? Process(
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
        string? maleModel = null;
        string? femaleModel = null;
        uint bipedFlags = 0;
        uint? raceFormId = null;
        var additionalRaces = new List<uint>();
        byte malePriority = 0, femalePriority = 0, maleModelCount = 0, femaleModelCount = 0;
        var maleWeightSlider = false;
        var femaleWeightSlider = false;
        uint? maleTextureSet = null;
        uint? femaleTextureSet = null;
        var maleAlternateTextures = false;
        var femaleAlternateTextures = false;

        foreach (var subrecord in subrecords)
        {
            switch (subrecord.Signature)
            {
                case "EDID":
                    editorId = EsmRecordParser.GetSubrecordString(subrecord);
                    break;
                case "MODL" when game == BethesdaGame.Skyrim && subrecord.Data.Length == 4:
                    additionalRaces.Add(BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian));
                    break;
                case "RNAM" when game == BethesdaGame.Skyrim && subrecord.Data.Length == 4:
                    raceFormId = BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian);
                    break;
                case "DNAM" when game == BethesdaGame.Skyrim && subrecord.Data.Length >= 4:
                    malePriority = subrecord.Data[0];
                    femalePriority = subrecord.Data[1];
                    maleModelCount = subrecord.Data[2];
                    femaleModelCount = subrecord.Data[3];
                    maleWeightSlider = (subrecord.Data[2] & 2) != 0;
                    femaleWeightSlider = (subrecord.Data[3] & 2) != 0;
                    break;
                case "NAM0" when game == BethesdaGame.Skyrim && subrecord.Data.Length == 4:
                    maleTextureSet = BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian);
                    break;
                case "NAM1" when game == BethesdaGame.Skyrim && subrecord.Data.Length == 4:
                    femaleTextureSet = BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian);
                    break;
                case "MO2S" when game == BethesdaGame.Skyrim && subrecord.Data.Length >= 4:
                    maleAlternateTextures = BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian) != 0;
                    break;
                case "MO3S" when game == BethesdaGame.Skyrim && subrecord.Data.Length >= 4:
                    femaleAlternateTextures = BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian) != 0;
                    break;
                case "BODT" or "BOD2" when game == BethesdaGame.Skyrim && subrecord.Data.Length >= 4:
                    bipedFlags = BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian);
                    break;
                case "MODL" when game != BethesdaGame.Skyrim:
                    maleModel = EsmRecordParser.GetSubrecordString(subrecord);
                    break;
                case "MOD2" when game == BethesdaGame.Skyrim:
                    maleModel = EsmRecordParser.GetSubrecordString(subrecord);
                    break;
                case "MOD3" when game == BethesdaGame.Skyrim:
                    femaleModel = EsmRecordParser.GetSubrecordString(subrecord);
                    break;
                case "MOD2" when game != BethesdaGame.Skyrim:
                    femaleModel = EsmRecordParser.GetSubrecordString(subrecord);
                    break;
                case "BMDT" when subrecord.Data.Length >= 8:
                {
                    if (SubrecordSchemaView.TryRead("BMDT", null, subrecord.Data, bigEndian) is { } v)
                    {
                        bipedFlags = v.UInt32("BipedFlags");
                    }

                    break;
                }
            }
        }

        if (bipedFlags == 0 || (maleModel == null && femaleModel == null))
        {
            return null;
        }

        return new ArmaAddonScanEntry
        {
            EditorId = editorId,
            BipedFlags = bipedFlags,
            MaleModelPath = maleModel,
            FemaleModelPath = femaleModel,
            RaceFormId = raceFormId,
            AdditionalRaceFormIds = additionalRaces.AsReadOnly(),
            MalePriority = malePriority,
            FemalePriority = femalePriority,
            MaleModelCount = maleModelCount,
            FemaleModelCount = femaleModelCount,
            MaleWeightSlider = maleWeightSlider,
            FemaleWeightSlider = femaleWeightSlider,
            MaleTextureSetFormId = maleTextureSet,
            FemaleTextureSetFormId = femaleTextureSet,
            MaleAlternateTextures = maleAlternateTextures,
            FemaleAlternateTextures = femaleAlternateTextures
        };
    }
}
