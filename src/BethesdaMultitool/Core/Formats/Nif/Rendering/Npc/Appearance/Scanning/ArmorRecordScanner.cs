using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;

/// <summary>Parses an armor or clothing record into a scan entry of its model references and biped slots.</summary>
internal static class ArmorRecordScanner
{
    private const int OblivionArmorDataSize = 14;

    internal static ArmoScanEntry? Process(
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
        // Fallout 3 / New Vegas only: the biped models' alternate-texture lists (MODS with MODL, MO3S with MOD3).
        // The world-model lists (MO2S, MO4S) never reach a worn model; every other game reads no list.
        var classicFallout = game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas;
        var maleLists = classicFallout
            ? FalloutBipedAlternateTextureReader.Read(subrecords, "MODS", bigEndian)
            : (Entries: (IReadOnlyList<AlternateTextureEntry>)[], Issues: (IReadOnlyList<string>)[]);
        var femaleLists = classicFallout
            ? FalloutBipedAlternateTextureReader.Read(subrecords, "MO3S", bigEndian)
            : (Entries: (IReadOnlyList<AlternateTextureEntry>)[], Issues: (IReadOnlyList<string>)[]);
        string? editorId = null;
        string? maleBipedModel = null;
        string? femaleBipedModel = null;
        uint bipedFlags = 0;
        byte generalFlags = 0;
        ushort baseArmorRating = 0;
        uint baseValue = 0;
        var damageThreshold = 0f;
        var health = 0;
        uint? bipedModelListFormId = null;
        var addonFormIds = new List<uint>();
        uint? templateArmorFormId = null;
        var isClothing = record.Signature == "CLOT";

        foreach (var subrecord in subrecords)
        {
            switch (subrecord.Signature)
            {
                case "EDID":
                    editorId = EsmRecordParser.GetSubrecordString(subrecord);
                    break;
                case "MODL" when game == BethesdaGame.Skyrim && subrecord.Data.Length == 4:
                    addonFormIds.Add(BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian));
                    break;
                case "TNAM" when game == BethesdaGame.Skyrim && subrecord.Data.Length == 4:
                    templateArmorFormId = BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian);
                    break;
                case "BODT" or "BOD2" when game == BethesdaGame.Skyrim && subrecord.Data.Length >= 4:
                    bipedFlags = BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian);
                    break;
                case "MODL" when game != BethesdaGame.Skyrim:
                    maleBipedModel = EsmRecordParser.GetSubrecordString(subrecord);
                    break;
                case "MOD3" when game != BethesdaGame.Skyrim:
                    femaleBipedModel = EsmRecordParser.GetSubrecordString(subrecord);
                    break;
                case "BMDT" when game == BethesdaGame.Oblivion && subrecord.Data.Length >= 3:
                    // TES4's four-byte BMDT is uint16 slots + uint8 general flags + padding.
                    // Reading it as Fallout's uint32 slot mask blends Heavy/Hide flags into the
                    // slot value (Mazoga's shield became 0x00802000 instead of 0x2000).
                    bipedFlags = BinaryUtils.ReadUInt16(
                        subrecord.Data,
                        0,
                        bigEndian);
                    generalFlags = subrecord.Data[2];
                    break;
                case "BMDT" when subrecord.Data.Length >= 4:
                    bipedFlags = BinaryUtils.ReadUInt32(
                        subrecord.Data,
                        0,
                        bigEndian);
                    if (subrecord.Data.Length >= 5)
                    {
                        generalFlags = subrecord.Data[4];
                    }

                    break;
                case "BIPL" when subrecord.Data.Length == 4:
                    bipedModelListFormId = BinaryUtils.ReadUInt32(
                        subrecord.Data,
                        0,
                        bigEndian);
                    break;
                case "DATA" when game == BethesdaGame.Oblivion && !isClothing &&
                                 subrecord.Data.Length >= OblivionArmorDataSize:
                    baseArmorRating = BinaryUtils.ReadUInt16(
                        subrecord.Data,
                        0,
                        bigEndian);
                    baseValue = BinaryUtils.ReadUInt32(
                        subrecord.Data,
                        2,
                        bigEndian);
                    break;
                case "DATA" when game == BethesdaGame.Oblivion && isClothing &&
                                 subrecord.Data.Length >= 8:
                    baseValue = BinaryUtils.ReadUInt32(
                        subrecord.Data,
                        0,
                        bigEndian);
                    break;
                // Fallout 3 / New Vegas DNAM: the rating in hundredths (the engine reads it as 16 unsigned bits),
                // flags, then New Vegas's damage threshold. Fallout 3 and a few New Vegas records stop at four bytes.
                case "DNAM" when classicFallout && subrecord.Data.Length >= 2:
                    baseArmorRating = BinaryUtils.ReadUInt16(subrecord.Data, 0, bigEndian);
                    damageThreshold = subrecord.Data.Length >= 8
                        ? BinaryUtils.ReadFloat(subrecord.Data, 4, bigEndian)
                        : 0f;
                    break;
                // Fallout 3 / New Vegas DATA: value, health, weight.
                case "DATA" when classicFallout && subrecord.Data.Length >= 8:
                    health = BinaryUtils.ReadInt32(subrecord.Data, 4, bigEndian);
                    break;
            }
        }

        // A Skyrim template supplies the child's biped and armature components during InitItem.
        // Keep that reference even when the child has no local appearance to display.
        if (!(game == BethesdaGame.Skyrim && templateArmorFormId is > 0) && (bipedFlags == 0 ||
            (maleBipedModel == null && femaleBipedModel == null && !bipedModelListFormId.HasValue &&
             addonFormIds.Count == 0 && !templateArmorFormId.HasValue)))
        {
            return null;
        }

        return new ArmoScanEntry
        {
            EditorId = editorId,
            IsClothing = isClothing,
            BaseArmorRating = baseArmorRating,
            BaseValue = baseValue,
            DamageThreshold = damageThreshold,
            Health = health,
            BipedFlags = bipedFlags,
            GeneralFlags = generalFlags,
            MaleBipedModelPath = maleBipedModel,
            FemaleBipedModelPath = femaleBipedModel,
            BipedModelListFormId = bipedModelListFormId,
            AddonFormIds = addonFormIds.AsReadOnly(),
            TemplateArmorFormId = templateArmorFormId,
            EquipmentType = game == BethesdaGame.Skyrim
                ? OriginalSkyrimEquipmentSourceScanner.ReadArmor(recordData, subrecords, bigEndian) : null,
            MaleBipedAlternateTextures = maleLists.Entries,
            FemaleBipedAlternateTextures = femaleLists.Entries,
            MaleBipedAlternateTextureIssues = maleLists.Issues,
            FemaleBipedAlternateTextureIssues = femaleLists.Issues
        };
    }
}
