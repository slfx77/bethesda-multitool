using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using static BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles.DecodedTreeReader;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;

/// <summary>
///     The QUST presentation profile — reproduces the tree-derivable sections of
///     <see cref="RecordDetailBuilders.BuildQuest" /> (Identity / Objectives / Stages) from a schema-decoded
///     tree. FNV byte-exact for those sections (proven by <c>QuestProfileParityTests</c>, which compares
///     against a BuildQuest whose enrichment is stripped); other games get the same sectioned shape.
///     <para>
///         BuildQuest's "Variables" and "Related NPCs" are NOT subrecord-local — they are cross-record
///         enrichment (Variables = the linked SCPT's locals via SCRI; Related NPCs = a dialogue-speaker
///         reverse-lookup with HashSet ordering). They're FNV/FO3-only and absent for the schema games this
///         profile serves, so the profile omits them (the QUST analogue of NPC's runtime-only fields), and
///         FNV keeps BuildQuest for its full display.
///     </para>
///     <para>
///         The decoder fragments the nested quest layout: each INDX is its own single-element "Stages" node,
///         each QOBJ its own "Objectives" node (bundling Objective Index + Description), and QSDT stage-flags
///         land as top-level raw nodes. Stages therefore require a stateful walk over the top-level nodes (in
///         stream order) that associates each QSDT with its preceding INDX and flushes on the next INDX/QOBJ —
///         mirroring the typed handler.
///     </para>
///     <para>
///         Fallout 4 and Fallout 76 take their own branch (FO4-PROFILES, 2026-10-29; Q1 to Q5 and F1 in
///         docs/formats/fallout4-record-profiles-20261029.md): priority, flags, delay and type come from the
///         12-byte DNAM TESQuest::Load reads (a legacy DATA by its own offsets; a Fallout 76 DATA, whose engine
///         is not read, as its stored bytes), flags and types are named only where the PDB names them, a stage
///         index is read through the INDX struct the Fallout 4 schema nests it in, and an objective's text is
///         its NNAM "Display Text". No other game reaches that branch.
///     </para>
///     <para>
///         Oblivion takes its own branch (OB-TOPIC-QUEST-SHOW, 2026-11-17;
///         <see cref="OblivionTopicQuestPackageFields" />): its 2-byte DATA's flags by xEdit's names and priority, the
///         script, the stages by Oblivion's "Stage index" label, the targets (QSTA) and the icon, and no Quest Delay
///         or Objectives row. No other game reaches that branch.
///     </para>
///     <para>
///         Skyrim (the original, Special Edition and Xbox 360 masters: one game value) takes the default branch and
///         reads its stages and objectives as its generated schema stores them, as Fallout 4's do: INDX is the struct
///         "Stage Index" { Stage Index u16, Flags u8, 1 byte } and an objective's text is NNAM "Display Text", an
///         lstring (SkyrimSchema.g.cs QUST). Read flat, every Skyrim quest showed no Stages section and every
///         objective "(no text)" (SKYRIM-RECORD-VIEWS; INDX and NNAM measured on DA15Return and JailQuest of all
///         three masters). Its Identity rows read the DNAM "General" struct the schema declares (Flags u16, Priority
///         u8, Form Version u8, 4 unknown bytes, Type u32), never New Vegas's DATA, which no Skyrim quest stores: read
///         as DATA, every Skyrim quest showed Priority 0, Flags 0x00 and Quest Delay 0.00 (SKYRIM-QUEST-DNAM).
///     </para>
/// </summary>
internal sealed class QuestProfile : IRecordProfile
{
    /// <summary>
    ///     Skyrim's quest types 0 to 11 by xEdit's wbQuestTypeEnum (Cited: xEdit e0e529a2, wbDefinitionsTES5.pas lines
    ///     6830 to 6844; the generated schema names the enum but does not carry it). Not read in an executable. The
    ///     three masters store types 0 to 9.
    /// </summary>
    private static readonly string[] SkyrimQuestTypeNames =
    [
        "None", "Main Quest", "Mages' Guild", "Thieves' Guild", "Dark Brotherhood", "Companion Quests",
        "Miscellaneous", "Daedric", "Side Quest", "Civil War", "DLC01 - Vampire", "DLC02 - Dragonborn"
    ];

    public string RecordType => "QUST";

    public RecordDetailModel Build(
        uint formId, string? editorId, string? displayName,
        IReadOnlyList<DecodedNode> tree, BethesdaGame game, FormIdResolver resolver, RecordCollection? records)
    {
        if (Fallout4ProfileFields.Applies(game))
        {
            return BuildFallout4(formId, editorId, displayName, tree, game, resolver);
        }

        if (game == BethesdaGame.Oblivion)
        {
            return OblivionTopicQuestPackageFields.Quest(formId, editorId, displayName, tree, resolver);
        }

        var nested = NestsStagesAndObjectives(game);
        var general = game == BethesdaGame.Skyrim
            ? SkyrimGeneral(TopBySignature(tree, "DNAM"))
            : DataGeneral(TopBySignature(tree, "DATA"));

        var sections = new List<RecordDetailSection>
        {
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)"),
                RecordDetailHelpers.Scalar("Name", displayName ?? "(none)"),
                .. general,
                RecordDetailHelpers.Link("Script", KeepZero(TopBySignature(tree, "SCRI")), resolver)
            ]),
            RecordDetailHelpers.ListSection("Objectives", ReadObjectives(tree, nested)
                .OrderBy(o => o.Index)
                .Select(o => new RecordDetailListItem { Label = $"[{o.Index}]", Value = o.Desc ?? "(no text)" })
                .ToList()),
            RecordDetailHelpers.ListSection("Stages", ReadStages(tree, nested)
                .OrderBy(s => s.Index)
                .Select(s => new RecordDetailListItem { Label = $"[{s.Index}]", Value = $"Flags 0x{s.Flags:X2}" })
                .ToList())
        };

        return RecordDetailHelpers.Model("QUST", formId, editorId, displayName, sections);
    }

    // The default branch's games whose schema nests the stage index in the INDX struct and names the objective text
    // NNAM "Display Text": Skyrim (Starfield's schema nests both too, but it is not measured and left out). New
    // Vegas and Fallout 3 store a flat INDX "Stage Index" and NNAM
    // "Description" (their generated schemas), so they keep the flat reads.
    private static bool NestsStagesAndObjectives(BethesdaGame game)
    {
        return game == BethesdaGame.Skyrim;
    }

    // New Vegas and Fallout 3 (and the other default-branch games): DATA's Priority, Flags and Quest Delay, 0 when
    // absent, as BuildQuest shows them (ProfileParityTests, QUST).
    private static RecordDetailEntry[] DataGeneral(DecodedNode? data)
    {
        return
        [
            RecordDetailHelpers.Scalar("Priority", ((byte)(Int(ChildByLabel(data, "Priority")) ?? 0)).ToString()),
            RecordDetailHelpers.Scalar("Flags", $"0x{(byte)(Int(ChildByLabel(data, "Flags")) ?? 0):X2}"),
            RecordDetailHelpers.Scalar("Quest Delay",
                (Float(ChildByLabel(data, "Quest Delay")) ?? 0f).ToString("F2"))
        ];
    }

    // Skyrim: DNAM "General" as SkyrimSchema.g.cs QUST declares it, read by the decoder in the record's byte order (no
    // Skyrim fixed little-endian field covers it). Measured on the original, Special Edition and Xbox 360 masters (all
    // 1,811 quests of each): every quest stores a 12-byte DNAM and no DATA, the 4 unknown bytes are 0, and the Xbox 360
    // master's Flags and Type are big-endian (1,810 of 1,811 equal the PC values). Skyrim stores no delay, so there is
    // no Quest Delay row; the Form Version byte (xEdit: cpIgnore; mostly 0 or 204 on PC, 35 or 38 on the Xbox 360
    // master for the same quests) and the unknown bytes are not shown. A DNAM the decoder left raw shows its bytes.
    private static RecordDetailEntry[] SkyrimGeneral(DecodedNode? dnam)
    {
        return
        [
            RecordDetailHelpers.Scalar("Priority",
                Int(ChildByLabel(dnam, "Priority"))?.ToString(CultureInfo.InvariantCulture)),
            SkyrimFlags(ChildByLabel(dnam, "Flags")),
            SkyrimType(Int(ChildByLabel(dnam, "Type"))),
            RecordDetailHelpers.Scalar("General (stored)",
                dnam is { Children.Count: 0 } ? Fallout4ProfileFields.FormatStored(dnam) : null)
        ];
    }

    // "0x{four hex digits} ({names})" for `show`, the names being the schema's flag labels the decoder joined
    // (DecodedNode.CodeMeaning); the panel shows the names and keeps the hex under Advanced. Zero is the hex alone.
    private static RecordDetailEntry SkyrimFlags(DecodedNode? node)
    {
        if (node is null || Int(node) is not { } value)
        {
            return RecordDetailHelpers.Scalar("Flags", null);
        }

        var code = "0x" + value.ToString("X4", CultureInfo.InvariantCulture);
        return node.CodeMeaning is { Length: > 0 } names
            ? RecordDetailHelpers.Scalar("Flags", $"{code} ({names})") with { CodeMeaning = names, CodeText = code }
            : RecordDetailHelpers.Scalar("Flags", code);
    }

    // "{name} ({n})" for `show` (Fallout 4's Type text); the panel shows the name and keeps the number under Advanced.
    // A type xEdit does not name is its number.
    private static RecordDetailEntry SkyrimType(long? type)
    {
        if (type is not { } value)
        {
            return RecordDetailHelpers.Scalar("Type", null);
        }

        var number = value.ToString(CultureInfo.InvariantCulture);
        return value >= 0 && value < SkyrimQuestTypeNames.Length
            ? RecordDetailHelpers.Scalar("Type", $"{SkyrimQuestTypeNames[(int)value]} ({number})") with
            {
                CodeMeaning = SkyrimQuestTypeNames[(int)value],
                CodeText = number
            }
            : RecordDetailHelpers.Scalar("Type", number);
    }

    // Fallout 4 and Fallout 76 (R1 to R4 of FO4-PROFILES): the general data per game, flags and types named only
    // where the PDB names them, the nested stage index and the NNAM display text.
    private static RecordDetailModel BuildFallout4(
        uint formId, string? editorId, string? displayName,
        IReadOnlyList<DecodedNode> tree, BethesdaGame game, FormIdResolver resolver)
    {
        var (general, stored) = Fallout4ProfileFields.ReadQuestGeneral(tree, game);
        var flagNames = game == BethesdaGame.Fallout4 ? Fallout4ProfileFields.QuestFlagNames : null;

        var sections = new List<RecordDetailSection>
        {
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)"),
                RecordDetailHelpers.Scalar("Name", displayName ?? "(none)"),
                RecordDetailHelpers.Scalar("Priority", general?.Priority?.ToString(CultureInfo.InvariantCulture)),
                RecordDetailHelpers.Scalar("Flags", general?.Flags is { } flags
                    ? Fallout4ProfileFields.FormatFlags((ulong)flags, 4, flagNames)
                    : null),
                RecordDetailHelpers.Scalar("Delay Time", general?.Delay?.ToString("F2", CultureInfo.InvariantCulture)),
                RecordDetailHelpers.Scalar("Type", general?.Type is { } type
                    ? Fallout4ProfileFields.QuestTypeText(type, game)
                    : null),
                RecordDetailHelpers.Scalar("General (stored)", Fallout4ProfileFields.FormatStored(stored)),
                RecordDetailHelpers.Link("Script", KeepZero(TopBySignature(tree, "SCRI")), resolver)
            ]),
            RecordDetailHelpers.ListSection("Objectives", ReadObjectives(tree, true)
                .OrderBy(o => o.Index)
                .Select(o => new RecordDetailListItem { Label = $"[{o.Index}]", Value = o.Desc ?? "(no text)" })
                .ToList()),
            RecordDetailHelpers.ListSection("Stages", ReadStages(tree, true)
                .OrderBy(s => s.Index)
                .Select(s => new RecordDetailListItem { Label = $"[{s.Index}]", Value = $"Flags 0x{s.Flags:X2}" })
                .ToList())
        };

        return RecordDetailHelpers.Model("QUST", formId, editorId, displayName, sections);
    }

    // Each QOBJ + NNAM is an "Objective [n]" element bundling "Objective Index" + "Description". Consecutive
    // QOBJs (no QSTA between) group as multiple elements under one "Objectives" node, so iterate every child.
    // With displayText (Skyrim, Fallout 4 and Fallout 76) the text is NNAM "Display Text", an LString: its string when
    // the decoder holds one, else the decoder's own value (the table's text, or the string-table placeholder).
    private static List<(int Index, string? Desc)> ReadObjectives(IReadOnlyList<DecodedNode> tree, bool displayText)
    {
        var objectives = new List<(int, string?)>();
        foreach (var node in tree.Where(n => n.Label == "Objectives"))
        {
            foreach (var objStruct in node.Children)
            {
                if (Int(ChildByLabel(objStruct, "Objective Index")) is { } index)
                {
                    objectives.Add(((int)index, displayText
                        ? DisplayText(ChildByLabel(objStruct, "Display Text"))
                        : Str(ChildByLabel(objStruct, "Description"))));
                }
            }
        }

        return objectives;
    }

    // Stateful walk mirroring the typed handler: a "Stages" node (one INDX) opens a stage; following top-level
    // QSDT nodes set its flags (last wins); the next INDX or any QOBJ flushes it. With nestedIndex (Skyrim, Fallout 4
    // and Fallout 76) the INDX is a struct node "Stage Index" wrapping the u16 "Stage Index", read through it. The
    // flags shown are the log entry's QSDT (Complete Quest, Fail Quest), never the INDX struct's own Flags byte.
    private static List<(int Index, byte Flags)> ReadStages(IReadOnlyList<DecodedNode> tree, bool nestedIndex)
    {
        var stages = new List<(int, byte)>();
        int? index = null;
        byte flags = 0;

        void Flush()
        {
            if (index is { } i)
            {
                stages.Add((i, flags));
            }

            index = null;
            flags = 0;
        }

        foreach (var node in tree)
        {
            if (node.Label == "Stages")
            {
                // Consecutive INDX (a stage with no log entry) group as multiple "Stage [n]" children; each is
                // its own INDX event, flushing the previous.
                foreach (var stageStruct in node.Children)
                {
                    Flush();
                    index = StageIndex(stageStruct, nestedIndex);
                }
            }
            else if (node.Signature == "QSDT")
            {
                if (index is not null && Bytes(node) is { Length: >= 1 } b)
                {
                    flags = b[0];
                }
            }
            else if (node.Label == "Objectives")
            {
                Flush();
            }
        }

        Flush();
        return stages;
    }

    private static int? StageIndex(DecodedNode stageStruct, bool nestedIndex)
    {
        var node = ChildByLabel(stageStruct, "Stage Index");
        if (Int(node) is { } direct)
        {
            return (int)direct;
        }

        return nestedIndex && Int(ChildByLabel(node, "Stage Index")) is { } nested ? (int)nested : null;
    }

    private static string? DisplayText(DecodedNode? node)
    {
        return Str(node) ?? node?.Value;
    }

    private static uint? KeepZero(DecodedNode? node)
    {
        return node?.RawValue as uint?;
    }
}
