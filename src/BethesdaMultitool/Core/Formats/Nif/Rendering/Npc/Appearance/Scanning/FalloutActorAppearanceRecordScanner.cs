using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;

/// <summary>
/// Reads Fallout 4 / Fallout 76 explicit, unmodified third-person appearance declarations. World models,
/// first-person models and Skyrim's identically named texture-swap fields never become worn meshes.
/// </summary>
internal static class FalloutActorAppearanceRecordScanner
{
    /// <summary>Handles supported appearance record kinds and retains any incomplete source as an explicit issue.</summary>
    internal static bool Process(NpcAppearanceIndex index, byte[] data, bool bigEndian,
        AnalyzerRecordInfo record, LocalizedStringTables? strings, bool localized)
    {
        if (index.Game is not (BethesdaGame.Fallout4 or BethesdaGame.Fallout76) ||
            record.Signature == "CLFM" && index.Game != BethesdaGame.Fallout4 ||
            record.Signature is not ("NPC_" or "RACE" or "ARMO" or "ARMA" or "OTFT" or "TXST" or "HDPT" or "CLFM" or
                "MSWP" or "DFOB"))
        {
            return false;
        }

        index.FalloutActorIssues.Remove(record.FormId);
        if (record.Signature == "NPC_")
        {
            index.Fallout4NpcHairColorIds.Remove(record.FormId);
        }
        else if (record.Signature == "CLFM")
        {
            index.Fallout4HairColors[record.FormId] = null;
        }
        var issues = new List<string>();
        var bytes = NpcRecordDataReader.ReadRecordData(data, bigEndian, record);
        if (bytes is null)
        {
            index.FalloutActorIssues[record.FormId] = ["Fallout actor appearance record payload is unavailable."];
            return true;
        }
        var fields = EsmRecordParser.ParseSubrecords(bytes, bigEndian);
        if (!ArmorAddonRecordScanner.HasCompleteSubrecordData(bytes, fields, bigEndian))
        {
            index.FalloutActorIssues[record.FormId] = ["Fallout actor appearance record framing is incomplete."];
            return true;
        }

        switch (record.Signature)
        {
            case "NPC_":
                CheckUnique(fields, "ACBS", 20, issues, required: true);
                foreach (var signature in new[] { "RNAM", "WNAM", "DOFT", "TPLT", "VTCK", "HCLF", "BCLF" })
                {
                    CheckUnique(fields, signature, 4, issues);
                }
                var npc = NpcRecordScanner.Process(data, bigEndian, record, index.Game, strings, localized);
                // Every stored head of Fallout 76 has the palette row of its person's hair color (HCLF) in each
                // surface already, the beard's too, so only a beard color of its own is missing.
                if (index.Game == BethesdaGame.Fallout76 && npc?.IsFemale == false &&
                    Form(fields, "BCLF", bigEndian) is > 0 and var beard && beard != Form(fields, "HCLF", bigEndian))
                {
                    issues.Add("Fallout 76 beard color (BCLF) differs from the hair color and is not applied.");
                }
                if (index.Game == BethesdaGame.Fallout4 && fields.Count(field => field.Signature == "HCLF") == 1 &&
                    Form(fields, "HCLF", bigEndian) is { } hairColorId && hairColorId > 0)
                {
                    index.Fallout4NpcHairColorIds[record.FormId] = hairColorId;
                }
                if (npc is not null)
                {
                    index.Npcs[record.FormId] = npc;
                }
                break;
            case "CLFM":
                var color = ReadHairColor(record.FormId, fields, bigEndian, issues);
                if (color is not null)
                {
                    index.Fallout4HairColors[record.FormId] = color;
                }
                break;
            case "RACE":
                index.Races[record.FormId] = ReadRace(fields, bigEndian, issues);
                break;
            case "DFOB":
                // The game finds its default objects by editor ID (FemaleKeyword_DO and the rest).
                if (Text(fields, "EDID") is { Length: > 0 } name && Form(fields, "DATA", bigEndian) is { } target)
                {
                    index.FalloutDefaultObjects[name] = target;
                }
                break;
            case "HDPT":
                CheckUnique(fields, "PNAM", 4, issues, required: true);
                _ = Model(fields, "MODL", issues);
                if (fields.Any(field => field.Signature == "HNAM" && field.Data.Length != 4))
                {
                    issues.Add("Fallout 4 HDPT has an incomplete extra-part reference.");
                }
                var headPart = HeadPartRecordScanner.Process(data, bigEndian, record, index.Game);
                if (headPart is not null)
                {
                    index.HeadParts[record.FormId] = headPart;
                }
                break;
            case "ARMO":
                index.Armors[record.FormId] = ReadArmor(fields, bigEndian, issues, index.Game);
                break;
            case "ARMA":
                index.ArmorAddons[record.FormId] = ReadAddon(fields, bigEndian, issues);
                break;
            case "OTFT":
                var outfit = FormListRecordScanner.Process(data, bigEndian, record, "INAM");
                if (outfit is null)
                {
                    issues.Add("Fallout 4 outfit has an incomplete INAM item array.");
                }
                else
                {
                    index.Outfits[record.FormId] = outfit;
                }
                break;
            case "TXST":
                foreach (var signature in new[] { "MNAM", "TX00", "TX01", "TX02", "TX03", "TX04", "TX05", "TX06", "TX07", "TX08", "TX09" })
                {
                    _ = Model(fields, signature, issues);
                }
                var texture = TextureSetRecordScanner.Process(data, bigEndian, record, index.Game);
                if (texture is not null)
                {
                    index.TextureSets[record.FormId] = texture;
                }
                break;
        }
        if (record.Signature == "MSWP")
        {
            var swaps = new MaterialSwapPairReader();
            foreach (var field in fields)
            {
                swaps.Add(field.Signature, field.Data, bigEndian);
            }
            index.MaterialSwaps[record.FormId] = MaterialSwapTable.Create(swaps.Pairs);
        }
        if (issues.Count != 0)
        {
            index.FalloutActorIssues[record.FormId] = index.Game == BethesdaGame.Fallout76
                ? issues.Select(issue => issue.Replace("Fallout 4", "Fallout 76", StringComparison.Ordinal)).ToArray()
                : issues.AsReadOnly();
        }
        return true;
    }

    private static Fallout4HairColorSource? ReadHairColor(uint formId,
        IReadOnlyList<AnalyzerSubrecordInfo> fields, bool bigEndian, List<string> issues)
    {
        CheckUnique(fields, "CNAM", 4, issues, required: true);
        CheckUnique(fields, "FNAM", 4, issues, required: true);
        if (issues.Count != 0)
        {
            return null;
        }
        var value = Form(fields, "CNAM", bigEndian)!.Value;
        var flags = Form(fields, "FNAM", bigEndian)!.Value;
        if ((flags & ~7u) != 0)
        {
            issues.Add("Fallout 4 CLFM has unsupported color flags.");
            return null;
        }
        // FNAM bit 1 changes CNAM's storage from color bytes to Float32 palette V.
        // Original Piper uses HairColor11WarmBlack: FNAM=3, CNAM=0x3F2CCCCD (0.675f).
        float? remappingIndex = (flags & 2) != 0 ? BitConverter.UInt32BitsToSingle(value) : null;
        if (remappingIndex is { } coordinate && (!float.IsFinite(coordinate) || coordinate < 0 || coordinate > 1))
        {
            issues.Add("Fallout 4 CLFM has an invalid remapping coordinate.");
            return null;
        }
        return new Fallout4HairColorSource(formId, Text(fields, "EDID"),
            remappingIndex.HasValue ? null : value, remappingIndex, (flags & 4) != 0);
    }

    private static RaceScanEntry ReadRace(IReadOnlyList<AnalyzerSubrecordInfo> fields, bool bigEndian,
        List<string> issues)
    {
        CheckUnique(fields, "WNAM", 4, issues);
        bool? female = null, projectFemale = null;
        string? maleSkeleton = null, femaleSkeleton = null, maleProject = null, femaleProject = null, section = null;
        var (maleHead, femaleHead) = (new List<RaceHeadPartReference>(), new List<RaceHeadPartReference>());
        List<RaceHeadPartReference>? head = null;
        uint? headIndex = null;
        var inSkeleton = true;
        foreach (var field in fields)
        {
            if (field.Signature is "NAM0" or "NAM1" or "NAM3" or "NAM4")
            {
                inSkeleton = false;
                head = null;
                section = field.Signature;
                projectFemale = null;
            }
            if (section == "NAM3")
            {
                // The behavior projects: NAM3, then MNAM and FNAM each followed by its MODL, closed by NAM4.
                if (field.Signature is "MNAM" or "FNAM" && field.Data.Length == 0)
                {
                    projectFemale = field.Signature == "FNAM";
                }
                else if (field.Signature == "MODL" && projectFemale == true)
                {
                    femaleProject = ReadPath(field, issues);
                    projectFemale = null;
                }
                else if (field.Signature == "MODL" && projectFemale == false)
                {
                    maleProject = ReadPath(field, issues);
                    projectFemale = null;
                }
                continue;
            }
            if (!inSkeleton)
            {
                // The head section holds one list per sex: NAM0, MNAM or FNAM, then pairs of INDX and HEAD.
                if (field.Signature is "MNAM" or "FNAM" && field.Data.Length == 0)
                {
                    head = field.Signature == "FNAM" ? femaleHead : maleHead;
                }
                else if (field.Signature == "HEAD" && headIndex is { } index && field.Data.Length == 4)
                {
                    head?.Add(new RaceHeadPartReference(index, BinaryUtils.ReadUInt32(field.Data, 0, bigEndian)));
                }
                headIndex = field.Signature == "INDX" && field.Data.Length == 4
                    ? BinaryUtils.ReadUInt32(field.Data, 0, bigEndian)
                    : null;
                continue;
            }
            if (field.Signature is "MNAM" or "FNAM" && field.Data.Length == 0)
            {
                female = field.Signature == "FNAM";
            }
            else if (field.Signature == "ANAM")
            {
                var path = ReadPath(field, issues);
                if (!female.HasValue || (female.Value ? femaleSkeleton : maleSkeleton) is not null)
                {
                    issues.Add("Fallout 4 RACE skeleton has an ambiguous sex selector.");
                }
                else if (female.Value)
                {
                    femaleSkeleton = path;
                }
                else
                {
                    maleSkeleton = path;
                }
                female = null;
            }
        }
        var slots = fields.FirstOrDefault(static field => field.Signature == "DATA" && field.Data.Length >= 68)?.Data;
        var hair = fields.FirstOrDefault(static field => field.Signature == "HCLF" && field.Data.Length == 8)?.Data;
        var subgraphIssues = new List<string>();
        return new RaceScanEntry
        {
            MaleHairColorFormId = hair is null ? null : BinaryUtils.ReadUInt32(hair, 0, bigEndian),
            FemaleHairColorFormId = hair is null ? null : BinaryUtils.ReadUInt32(hair, 4, bigEndian),
            Fallout4HeadSlots = slots is null ? null : new Fallout4HeadSlots(
                BinaryUtils.ReadInt32(slots, 48, bigEndian), BinaryUtils.ReadInt32(slots, 52, bigEndian),
                BinaryUtils.ReadInt32(slots, 64, bigEndian)),
            FaceGenHead = slots is null ? null : (BinaryUtils.ReadUInt32(slots, 32, bigEndian) & 0x2) != 0,
            UngenderedAnimations = slots is { Length: >= 92 } && (BinaryUtils.ReadUInt32(slots, 88, bigEndian) & 0x200) != 0,
            MaleBehaviorProjectPath = maleProject,
            FemaleBehaviorProjectPath = femaleProject,
            EditorId = Text(fields, "EDID"), SkinFormId = Form(fields, "WNAM", bigEndian),
            ArmorRaceFormId = Form(fields, "RNAM", bigEndian),
            SubgraphTemplateRaceFormId = Form(fields, "SRAC", bigEndian),
            Subgraphs = FalloutSubgraphTableReader.Read(fields, bigEndian, subgraphIssues),
            SubgraphIssues = subgraphIssues,
            KeywordFormIds = FalloutSubgraphTableReader.Keywords(fields, bigEndian),
            MaleHeadParts = maleHead,
            FemaleHeadParts = femaleHead,
            MaleSkeletonModelPath = maleSkeleton, FemaleSkeletonModelPath = femaleSkeleton
        };
    }

    private static ArmoScanEntry ReadArmor(IReadOnlyList<AnalyzerSubrecordInfo> fields, bool bigEndian,
        List<string> issues, BethesdaGame game)
    {
        CheckUnique(fields, "BOD2", 4, issues, required: true);
        var size = game == BethesdaGame.Fallout76 ? 12 : 8;
        CheckUnique(fields, "FNAM", size, issues, required: true);
        var fnam = fields.FirstOrDefault(field => field.Signature == "FNAM" && field.Data.Length == size);
        // The selected original FO76 skin/outfit records use the zero extension of FNAM.
        // Retain a refusal for another native variant rather than treating it as FO4.
        if (game == BethesdaGame.Fallout76 && fnam is not null &&
            BinaryUtils.ReadUInt32(fnam.Data, 8, bigEndian) != 0)
        {
            issues.Add("Fallout 76 ARMO has an unsupported FNAM extension.");
        }
        var baseIndex = fnam is null ? (ushort)0 : BinaryUtils.ReadUInt16(fnam.Data, 2, bigEndian);
        ushort? addonIndex = null;
        var addons = new List<uint>();
        var indices = new List<ushort>();
        foreach (var field in fields)
        {
            if (field.Signature == "INDX")
            {
                if (addonIndex.HasValue || field.Data.Length != 2)
                {
                    issues.Add("Fallout 4 ARMO has an incomplete armature index.");
                }
                addonIndex = field.Data.Length == 2 ? BinaryUtils.ReadUInt16(field.Data, 0, bigEndian) : null;
            }
            else if (field.Signature == "MODL")
            {
                if (!addonIndex.HasValue || field.Data.Length != 4)
                {
                    issues.Add("Fallout 4 ARMO requires paired INDX/MODL armature references.");
                }
                else
                {
                    addons.Add(BinaryUtils.ReadUInt32(field.Data, 0, bigEndian));
                    indices.Add(addonIndex.Value);
                }
                addonIndex = null;
            }
        }
        if (addonIndex.HasValue || addons.Count == 0)
        {
            issues.Add("Fallout 4 ARMO has no complete armature list.");
        }
        return new ArmoScanEntry
        {
            EditorId = Text(fields, "EDID"), BipedFlags = Form(fields, "BOD2", bigEndian) ?? 0,
            AddonFormIds = addons.AsReadOnly(), AddonIndices = indices.AsReadOnly(), BaseAddonIndex = baseIndex,
            MaterialSwapFormIds = game == BethesdaGame.Fallout4
                ? Fallout4ArmorSetReader.ReadMaterialSwaps(fields, bigEndian)
                : []
        };
    }

    private static ArmaAddonScanEntry ReadAddon(IReadOnlyList<AnalyzerSubrecordInfo> fields, bool bigEndian,
        List<string> issues)
    {
        foreach (var signature in new[] { "BOD2", "RNAM" })
        {
            CheckUnique(fields, signature, 4, issues, required: true);
        }
        CheckUnique(fields, "DNAM", 12, issues, required: true);
        foreach (var signature in new[] { "NAM0", "NAM1", "NAM2", "NAM3", "MO2S", "MO3S", "MO2C", "MO3C" })
        {
            CheckUnique(fields, signature, 4, issues);
        }
        foreach (var signature in new[] { "NAM2", "NAM3" })
        {
            if (Form(fields, signature, bigEndian) is > 0)
            {
                issues.Add($"Fallout 4 ARMA {signature} requires an unresolved skin swap list.");
            }
        }
        var additionalRaces = new List<uint>();
        foreach (var field in fields.Where(field => field.Signature == "MODL"))
        {
            if (field.Data.Length != 4)
            {
                issues.Add("Fallout 4 ARMA has a malformed additional-race reference.");
            }
            else
            {
                additionalRaces.Add(BinaryUtils.ReadUInt32(field.Data, 0, bigEndian));
            }
        }
        var dnam = fields.FirstOrDefault(field => field.Signature == "DNAM" && field.Data.Length == 12);
        return new ArmaAddonScanEntry
        {
            EditorId = Text(fields, "EDID"), BipedFlags = Form(fields, "BOD2", bigEndian) ?? 0,
            RaceFormId = Form(fields, "RNAM", bigEndian), AdditionalRaceFormIds = additionalRaces.AsReadOnly(),
            MaleModelPath = Model(fields, "MOD2", issues), FemaleModelPath = Model(fields, "MOD3", issues),
            MalePriority = dnam?.Data[0] ?? 0, FemalePriority = dnam?.Data[1] ?? 0,
            MaleTextureSetFormId = Form(fields, "NAM0", bigEndian), FemaleTextureSetFormId = Form(fields, "NAM1", bigEndian),
            // Material swap records here, where Skyrim stores alternate texture arrays under the same names.
            MaleMaterialSwapFormId = Form(fields, "MO2S", bigEndian),
            FemaleMaterialSwapFormId = Form(fields, "MO3S", bigEndian),
            MaleColorRemappingIndex = PaletteRow(fields, "MO2C", bigEndian),
            FemaleColorRemappingIndex = PaletteRow(fields, "MO3C", bigEndian)
        };
    }

    private static void CheckUnique(IReadOnlyList<AnalyzerSubrecordInfo> fields, string signature, int size,
        List<string> issues, bool required = false)
    {
        var found = fields.Where(field => field.Signature == signature).ToArray();
        if (found.Length > 1 || found.Any(field => field.Data.Length != size) || required && found.Length == 0)
        {
            issues.Add($"Fallout 4 {signature} must be one complete {size}-byte field.");
        }
    }

    private static uint? Form(IReadOnlyList<AnalyzerSubrecordInfo> fields, string signature, bool bigEndian)
    {
        var field = fields.FirstOrDefault(field => field.Signature == signature && field.Data.Length == 4);
        return field is null ? null : BinaryUtils.ReadUInt32(field.Data, 0, bigEndian);
    }

    /// <summary>A model's palette row; the game takes the largest float for none (<c>BGSModelMaterialSwap::Apply</c>).</summary>
    private static float? PaletteRow(IReadOnlyList<AnalyzerSubrecordInfo> fields, string signature, bool bigEndian)
    {
        var row = Form(fields, signature, bigEndian) is { } bits ? BitConverter.UInt32BitsToSingle(bits) : float.MaxValue;
        return float.IsFinite(row) && row < float.MaxValue ? row : null;
    }

    private static string? Text(IReadOnlyList<AnalyzerSubrecordInfo> fields, string signature) =>
        fields.FirstOrDefault(field => field.Signature == signature) is { } field
            ? EsmRecordParser.GetSubrecordString(field) : null;

    private static string? Model(IReadOnlyList<AnalyzerSubrecordInfo> fields, string signature, List<string> issues)
    {
        var found = fields.Where(field => field.Signature == signature).ToArray();
        if (found.Length > 1)
        {
            issues.Add($"Fallout 4 ARMA has duplicate {signature} models.");
        }
        return found.Length == 1 ? ReadPath(found[0], issues) : null;
    }

    private static string? ReadPath(AnalyzerSubrecordInfo field, List<string> issues)
    {
        if (field.Data.Length == 0 || field.Data[^1] != 0 || field.Data.AsSpan(0, field.Data.Length - 1).Contains((byte)0))
        {
            issues.Add($"Fallout 4 {field.Signature} model path is incomplete.");
            return null;
        }
        return EsmRecordParser.GetSubrecordString(field);
    }
}
