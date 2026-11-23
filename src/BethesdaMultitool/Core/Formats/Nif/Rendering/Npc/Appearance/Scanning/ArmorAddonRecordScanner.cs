using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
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
        var weaponAdjustment = game == BethesdaGame.Skyrim
            ? ReadWeaponAdjustment(recordData, subrecords, bigEndian)
            : (Value: (float?)null, Issues: (IReadOnlyList<string>)[]);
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
        var completeFraming = game != BethesdaGame.Skyrim || HasCompleteSubrecordData(recordData, subrecords, bigEndian);
        // Skyrim: MO2S (male) / MO3S (female). Fallout 3 and New Vegas: MODS on MODL (male) / MO3S on MOD3
        // (female); their world-model lists (MO2S, MO4S) never reach a worn model. Every other game reads no list.
        var maleAlternateTextures = game switch
        {
            BethesdaGame.Skyrim => ReadAlternateTextures(subrecords, "MO2S", bigEndian, completeFraming),
            BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas =>
                FalloutBipedAlternateTextureReader.Read(subrecords, "MODS", bigEndian),
            _ => (Entries: (IReadOnlyList<AlternateTextureEntry>)[], Issues: (IReadOnlyList<string>)[])
        };
        var femaleAlternateTextures = game switch
        {
            BethesdaGame.Skyrim => ReadAlternateTextures(subrecords, "MO3S", bigEndian, completeFraming),
            BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas =>
                FalloutBipedAlternateTextureReader.Read(subrecords, "MO3S", bigEndian),
            _ => (Entries: (IReadOnlyList<AlternateTextureEntry>)[], Issues: (IReadOnlyList<string>)[])
        };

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
                // Fallout 3 / New Vegas: MOD3 is the female biped model; MOD2 is the male world model (the "GO"
                // ground object) and is never worn. Every other non-Skyrim game keeps the old MOD2 read.
                case "MOD2" when game is not (BethesdaGame.Skyrim or BethesdaGame.Fallout3 or
                    BethesdaGame.FalloutNewVegas):
                    femaleModel = EsmRecordParser.GetSubrecordString(subrecord);
                    break;
                case "MOD3" when game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas:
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
            WeaponAdjustment = weaponAdjustment.Value,
            WeaponAdjustmentIssues = weaponAdjustment.Issues,
            MaleTextureSetFormId = maleTextureSet,
            FemaleTextureSetFormId = femaleTextureSet,
            MaleAlternateTextures = maleAlternateTextures.Entries,
            FemaleAlternateTextures = femaleAlternateTextures.Entries,
            MaleAlternateTextureIssues = maleAlternateTextures.Issues,
            FemaleAlternateTextureIssues = femaleAlternateTextures.Issues
        };
    }

    /// <summary>Retains one complete sex-specific model texture list without admitting a decoded prefix.</summary>
    /// <param name="subrecords">Detached subrecords from this original armor addon.</param>
    /// <param name="signature">MO2S or MO3S for the model whose texture declarations are requested.</param>
    /// <param name="bigEndian">Byte order of the count; entry fields retain their own little-endian wire order.</param>
    /// <param name="completeFraming">Whether the parser consumed every complete subrecord in the original record.</param>
    /// <returns>Owned complete entries or explicit issues for duplicate or malformed declarations.</returns>
    /// <remarks>Linear in the record's subrecord count and selected payload size; retains no archive or input span.</remarks>
    private static (IReadOnlyList<AlternateTextureEntry> Entries, IReadOnlyList<string> Issues) ReadAlternateTextures(
        IReadOnlyList<AnalyzerSubrecordInfo> subrecords, string signature, bool bigEndian, bool completeFraming)
    {
        if (!completeFraming)
        {
            return ([], [$"Skyrim ARMA subrecord framing is incomplete or malformed; {signature} alternate textures cannot be established."]);
        }
        var fields = subrecords.Where(field => field.Signature == signature).ToArray();
        if (fields.Length == 0) return ([], []);
        if (fields.Length != 1) return ([], [$"Duplicate {signature} alternate texture declarations."]);
        return AlternateTextureParser.TryParseComplete(fields[0].Data, bigEndian, out var entries)
            ? (entries, []) : ([], [$"Incomplete or malformed {signature} alternate texture declarations."]);
    }

    /// <summary>Retains the exact original-TESV ARMA field without guessing a value from incomplete or repeated data.</summary>
    private static (float? Value, IReadOnlyList<string> Issues) ReadWeaponAdjustment(
        byte[] recordData, IReadOnlyList<AnalyzerSubrecordInfo> subrecords, bool bigEndian)
    {
        // TESV ARMA::Load (004E4AF2) reads 12 bytes into +2C; QWeaponAdjust (00EED650) reads +34.
        float? value = null;
        var count = 0;
        var issues = new List<string>();
        if (!HasCompleteSubrecordData(recordData, subrecords, bigEndian))
        {
            issues.Add("Skyrim ARMA subrecord framing is incomplete or malformed; weapon adjustment cannot establish a unique DNAM.");
        }
        foreach (var subrecord in subrecords)
        {
            if (subrecord.Signature != "DNAM")
            {
                continue;
            }

            count++;
            if (subrecord.Data.Length != 12)
            {
                issues.Add($"Skyrim ARMA DNAM occurrence {count} has {subrecord.Data.Length} bytes; weapon adjustment requires exactly 12.");
                continue;
            }

            var candidate = BinaryUtils.ReadFloat(subrecord.Data, 8, bigEndian);
            if (!float.IsFinite(candidate))
            {
                var bits = BinaryUtils.ReadUInt32(subrecord.Data, 8, bigEndian);
                issues.Add($"Skyrim ARMA DNAM occurrence {count} has nonfinite weapon adjustment bits 0x{bits:X8}.");
                continue;
            }

            value = candidate;
        }

        if (count == 0)
        {
            issues.Add("Skyrim ARMA has no DNAM weapon-adjustment field.");
        }
        else if (count != 1)
        {
            issues.Add($"Skyrim ARMA has duplicate DNAM weapon-adjustment fields ({count} occurrences); no value is selected.");
        }

        return issues.Count == 0 ? (value, issues.AsReadOnly()) : (null, issues.AsReadOnly());
    }

    /// <summary>Proves that the existing parser covered the complete record, including each extended-size prefix.</summary>
    internal static bool HasCompleteSubrecordData(byte[] recordData,
        IReadOnlyList<AnalyzerSubrecordInfo> subrecords, bool bigEndian)
    {
        var expectedOffset = 0;
        foreach (var subrecord in subrecords)
        {
            if (subrecord.Offset < expectedOffset || subrecord.Offset > recordData.Length - 6 ||
                subrecord.Signature == "XXXX" || subrecord.Signature.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_'))
            {
                return false;
            }
            if (subrecord.Offset != expectedOffset)
            {
                if (subrecord.Offset - expectedOffset != 10 || expectedOffset > recordData.Length - 10 ||
                    BinaryUtils.ReadUInt32(recordData, expectedOffset, bigEndian) != 0x58585858 ||
                    BinaryUtils.ReadUInt16(recordData, expectedOffset + 4, bigEndian) != 4 ||
                    BinaryUtils.ReadUInt32(recordData, expectedOffset + 6, bigEndian) != subrecord.Data.Length)
                {
                    return false;
                }
            }
            else if (BinaryUtils.ReadUInt16(recordData, subrecord.Offset + 4, bigEndian) != subrecord.Data.Length)
            {
                return false;
            }
            if (subrecord.Data.Length > recordData.Length - subrecord.Offset - 6)
            {
                return false;
            }
            expectedOffset = subrecord.Offset + 6 + subrecord.Data.Length;
        }

        return expectedOffset == recordData.Length;
    }
}
