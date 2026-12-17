using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;

/// <summary>
///     Parses an NPC_ record into a <see cref="NpcScanEntry" /> (race, head parts, FaceGen coefficients, inventory,
///     packages).
/// </summary>
internal static class NpcRecordScanner
{
    internal static NpcScanEntry? Process(
        byte[] esmData,
        bool bigEndian,
        AnalyzerRecordInfo record,
        BethesdaGame game = BethesdaGame.Unknown,
        LocalizedStringTables? localizedStrings = null,
        bool isLocalized = false)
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
        string? fullName = null;
        uint? raceFormId = null;
        uint? voiceTypeFormId = null;
        uint? skinFormId = null;
        uint? defaultOutfitFormId = null;
        float? weight = null;
        Vector3? bodyTint = null;
        Vector4? fallout4BodyTint = null;
        var fallout4Face = new Fallout4FaceShapeReader();
        uint? hairFormId = null;
        uint? eyesFormId = null;
        uint? hairColor = null;
        float? hairLength = null;
        var isFemale = false;
        uint acbsFlags = 0;
        var usesOppositeGenderAnimations = false;
        ushort templateFlags = 0;
        ushort level = 0;
        ushort lowestLevel = 0;
        ushort highestLevel = 0;
        uint? templateFormId = null;
        uint? combatStyleFormId = null;
        float[]? faceGenSymmetric = null;
        float[]? faceGenAsymmetric = null;
        float[]? faceGenTexture = null;
        byte[]? specialStats = null;
        byte[]? skills = null;
        uint[]? templateGroupFormIds = null;
        uint[] keywordFormIds = [];
        var headPartFormIds = new List<uint>();
        var inventoryItems = new List<InventoryItem>();
        var packageFormIds = new List<uint>();
        var abilityFormIds = new List<uint>();
        IReadOnlyList<SkyrimEffectScript>? scripts = null;

        foreach (var subrecord in subrecords)
        {
            switch (subrecord.Signature)
            {
                case "FMRI" or "FMRS" or "FMIN" when game is BethesdaGame.Fallout4 or BethesdaGame.Fallout76:
                    fallout4Face.Add(subrecord.Signature, subrecord.Data, bigEndian);
                    break;
                case "EDID":
                    editorId = EsmRecordParser.GetSubrecordString(subrecord);
                    break;
                case "FULL":
                    // Localization is a plugin-header property, never inferred from the length
                    // of FULL: a four-byte inline name is valid in a non-localized plugin.
                    fullName = isLocalized
                        ? subrecord.Data.Length == 4 && localizedStrings is not null
                            ? localizedStrings.Resolve(localizedStrings.ReadStringId(subrecord.Data), LStringKind.Strings)
                            : null
                        : EsmRecordParser.GetSubrecordString(subrecord);
                    if (string.IsNullOrEmpty(fullName)) fullName = null;
                    break;
                case "RNAM" when subrecord.Data.Length == 4:
                    raceFormId = BinaryUtils.ReadUInt32(
                        subrecord.Data,
                        0,
                        bigEndian);
                    break;
                case "VTCK" when game is BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76 && subrecord.Data.Length == 4:
                    voiceTypeFormId = BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian);
                    break;
                case "WNAM" when game is BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76 && subrecord.Data.Length == 4:
                    skinFormId = BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian);
                    break;
                case "DOFT" when game is BethesdaGame.Skyrim or BethesdaGame.Fallout4 or BethesdaGame.Fallout76 && subrecord.Data.Length == 4:
                    defaultOutfitFormId = BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian);
                    break;
                case "NAM7" when game == BethesdaGame.Skyrim && subrecord.Data.Length == 4:
                    weight = BinaryUtils.ReadFloat(subrecord.Data, 0, bigEndian);
                    break;
                case "QNAM" when game == BethesdaGame.Skyrim && subrecord.Data.Length == 12:
                    bodyTint = new Vector3(BinaryUtils.ReadFloat(subrecord.Data, 0, bigEndian),
                        BinaryUtils.ReadFloat(subrecord.Data, 4, bigEndian),
                        BinaryUtils.ReadFloat(subrecord.Data, 8, bigEndian));
                    break;
                case "QNAM" when game is BethesdaGame.Fallout4 or BethesdaGame.Fallout76 && subrecord.Data.Length == 16:
                    fallout4BodyTint = Fallout4ActorSkinTint.FromRecord(new Vector4(
                        BinaryUtils.ReadFloat(subrecord.Data, 0, bigEndian),
                        BinaryUtils.ReadFloat(subrecord.Data, 4, bigEndian),
                        BinaryUtils.ReadFloat(subrecord.Data, 8, bigEndian),
                        BinaryUtils.ReadFloat(subrecord.Data, 12, bigEndian)));
                    break;
                case "HNAM" when subrecord.Data.Length == 4:
                    hairFormId = BinaryUtils.ReadUInt32(
                        subrecord.Data,
                        0,
                        bigEndian);
                    break;
                case "ENAM" when subrecord.Data.Length == 4:
                    eyesFormId = BinaryUtils.ReadUInt32(
                        subrecord.Data,
                        0,
                        bigEndian);
                    break;
                case "PNAM" when subrecord.Data.Length == 4:
                    headPartFormIds.Add(
                        BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian));
                    break;
                case "HCLR" when subrecord.Data.Length == 4:
                    hairColor = BinaryUtils.ReadUInt32(
                        subrecord.Data,
                        0,
                        bigEndian);
                    break;
                case "LNAM" when subrecord.Data.Length == 4:
                    hairLength = BinaryUtils.ReadFloat(subrecord.Data, 0, bigEndian);
                    break;
                case "ACBS" when game is BethesdaGame.Fallout4 or BethesdaGame.Fallout76 && subrecord.Data.Length == 20:
                    // The flags, the experience offset, the level and its lowest and highest values, as
                    // TESActorBaseData::GetLevel reads them (Fallout 4 1.10.155).
                    acbsFlags = BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian);
                    isFemale = (acbsFlags & 1) != 0;
                    usesOppositeGenderAnimations = (acbsFlags & 0x80000) != 0;
                    level = BinaryUtils.ReadUInt16(subrecord.Data, 6, bigEndian);
                    lowestLevel = BinaryUtils.ReadUInt16(subrecord.Data, 8, bigEndian);
                    highestLevel = BinaryUtils.ReadUInt16(subrecord.Data, 10, bigEndian);
                    templateFlags = BinaryUtils.ReadUInt16(subrecord.Data, 14, bigEndian);
                    break;
                case "ACBS" when game == BethesdaGame.Skyrim && subrecord.Data.Length >= 24:
                    // Skyrim puts the template flags before the health offset and the bleedout value; offset 22,
                    // where Fallout 3 keeps them, is the bleedout value here.
                    acbsFlags = BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian);
                    isFemale = (acbsFlags & 1) != 0;
                    usesOppositeGenderAnimations = (acbsFlags & 0x80000) != 0;
                    level = BinaryUtils.ReadUInt16(subrecord.Data, 8, bigEndian);
                    lowestLevel = BinaryUtils.ReadUInt16(subrecord.Data, 10, bigEndian);
                    highestLevel = BinaryUtils.ReadUInt16(subrecord.Data, 12, bigEndian);
                    templateFlags = BinaryUtils.ReadUInt16(subrecord.Data, 18, bigEndian);
                    break;
                case "ACBS" when subrecord.Data.Length >= 24:
                {
                    var flags = BinaryUtils.ReadUInt32(
                        subrecord.Data,
                        0,
                        bigEndian);
                    acbsFlags = flags;
                    isFemale = (flags & 1) != 0;
                    templateFlags = BinaryUtils.ReadUInt16(
                        subrecord.Data,
                        22,
                        bigEndian);
                    break;
                }
                case "ACBS" when subrecord.Data.Length >= 4:
                {
                    var flags = BinaryUtils.ReadUInt32(
                        subrecord.Data,
                        0,
                        bigEndian);
                    acbsFlags = flags;
                    isFemale = (flags & 1) != 0;
                    usesOppositeGenderAnimations = game == BethesdaGame.Skyrim && (flags & 0x80000) != 0;
                    break;
                }
                case "CNTO" when subrecord.Data.Length >= 8:
                {
                    inventoryItems.Add(new InventoryItem(
                        BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian),
                        BinaryUtils.ReadInt32(subrecord.Data, 4, bigEndian)));
                    break;
                }
                case "PKID" when subrecord.Data.Length == 4:
                    packageFormIds.Add(
                        BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian));
                    break;
                case "VMAD" when game == BethesdaGame.Skyrim:
                    scripts = SkyrimAbilityRecordScanner.Scripts(subrecord.Data, "NPC_", bigEndian);
                    break;
                case "SPLO" when game == BethesdaGame.Skyrim && subrecord.Data.Length == 4:
                    abilityFormIds.Add(BinaryUtils.ReadUInt32(subrecord.Data, 0, bigEndian));
                    break;
                case "TPLT" when subrecord.Data.Length == 4:
                    templateFormId = BinaryUtils.ReadUInt32(
                        subrecord.Data,
                        0,
                        bigEndian);
                    break;
                case "TPTA" when game is BethesdaGame.Fallout4 or BethesdaGame.Fallout76 && subrecord.Data.Length % 4 == 0:
                    templateGroupFormIds = new uint[subrecord.Data.Length / 4];
                    for (var group = 0; group < templateGroupFormIds.Length; group++)
                    {
                        templateGroupFormIds[group] = BinaryUtils.ReadUInt32(subrecord.Data, group * 4, bigEndian);
                    }
                    break;
                case "KWDA" when game is BethesdaGame.Fallout4 or BethesdaGame.Fallout76 && subrecord.Data.Length % 4 == 0:
                    keywordFormIds = new uint[subrecord.Data.Length / 4];
                    for (var keyword = 0; keyword < keywordFormIds.Length; keyword++)
                    {
                        keywordFormIds[keyword] = BinaryUtils.ReadUInt32(subrecord.Data, keyword * 4, bigEndian);
                    }
                    break;
                case "ZNAM" when subrecord.Data.Length == 4:
                    combatStyleFormId = BinaryUtils.ReadUInt32(
                        subrecord.Data,
                        0,
                        bigEndian);
                    break;
                case "FGGS" when subrecord.Data.Length >= 4:
                    faceGenSymmetric = NpcRecordDataReader.ReadFloatArray(
                        subrecord.Data,
                        bigEndian);
                    break;
                case "FGGA" when subrecord.Data.Length >= 4:
                    faceGenAsymmetric = NpcRecordDataReader.ReadFloatArray(
                        subrecord.Data,
                        bigEndian);
                    break;
                case "FGTS" when subrecord.Data.Length >= 4:
                    faceGenTexture = NpcRecordDataReader.ReadFloatArray(
                        subrecord.Data,
                        bigEndian);
                    break;
                case "DATA" when subrecord.Data.Length == 11:
                    specialStats =
                    [
                        subrecord.Data[4],
                        subrecord.Data[5],
                        subrecord.Data[6],
                        subrecord.Data[7],
                        subrecord.Data[8],
                        subrecord.Data[9],
                        subrecord.Data[10]
                    ];
                    break;
                case "DNAM" when subrecord.Data.Length == 28:
                {
                    // FNV NPC_ DNAM: 14 skill base values (bytes 0..13)
                    // followed by 14 skill offset values (bytes 14..27).
                    skills = new byte[14];
                    Array.Copy(subrecord.Data, 0, skills, 0, 14);
                    break;
                }
            }
        }

        return new NpcScanEntry
        {
            EditorId = editorId,
            FullName = fullName,
            RaceFormId = raceFormId,
            VoiceTypeFormId = voiceTypeFormId,
            SkinFormId = skinFormId,
            DefaultOutfitFormId = defaultOutfitFormId,
            Weight = weight,
            BodyTint = bodyTint,
            Fallout4BodyTint = fallout4BodyTint,
            Fallout4Face = fallout4Face.Shape,
            HairFormId = hairFormId,
            EyesFormId = eyesFormId,
            IsFemale = isFemale,
            AcbsFlags = acbsFlags,
            UsesOppositeGenderAnimations = usesOppositeGenderAnimations,
            FaceGenSymmetric = faceGenSymmetric,
            FaceGenAsymmetric = faceGenAsymmetric,
            FaceGenTexture = faceGenTexture,
            SpecialStats = specialStats,
            Skills = skills,
            HeadPartFormIds = headPartFormIds.Count > 0 ? headPartFormIds : null,
            HairColor = hairColor,
            HairLength = hairLength,
            InventoryItems = inventoryItems.Count > 0 ? inventoryItems : null,
            PackageFormIds = packageFormIds.Count > 0 ? packageFormIds : null,
            AbilityFormIds = abilityFormIds,
            Scripts = scripts ?? [],
            TemplateFormId = templateFormId,
            TemplateFlags = templateFlags,
            Level = level,
            LowestLevel = lowestLevel,
            HighestLevel = highestLevel,
            TemplateGroupFormIds = templateGroupFormIds,
            KeywordFormIds = keywordFormIds,
            CombatStyleFormId = combatStyleFormId
        };
    }
}
