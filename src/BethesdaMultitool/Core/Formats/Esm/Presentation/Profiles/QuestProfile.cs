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
///         For New Vegas and Fallout 3 the decoder fragments the nested quest layout: each INDX is its own
///         single-element "Stages" node, each QOBJ its own "Objectives" node (bundling Objective Index + Description),
///         and QSDT stage-flags land as top-level raw nodes. Stages therefore require a stateful walk over the
///         top-level nodes (in stream order) that associates each QSDT with its preceding INDX and flushes on the next
///         INDX/QOBJ — mirroring the typed handler.
///     </para>
///     <para>
///         Skyrim, Fallout 4 and Fallout 76 nest each stage's log entries under it (QUEST-LOG-NESTED: the decoder walks
///         a group's unsigned arrays for these games), so a stage reads its entries' QSDT flags and CNAM log texts, an
///         lstring from the plugin's .DLSTRINGS. Each stage's row stays "[index]" with its flags, the row the Papyrus
///         fragment annotation finds, and is followed by a row per log entry that has text: "[index] Log Entry", or
///         "[index] Log Entry n" (n the entry's place among the stage's log entries) when the stage has several. The
///         flags are the last log entry's, as before, unless the stage's log entries store different flags: then each
///         entry's in stored order ("Flags 0x01, 0x00"), where the last one alone hid a stage that completes the quest
///         (DBDestroy stage 200). Measured: Skyrim.esm 771 log entry texts on 5,220 stages, 9 of them with differing
///         flags; Fallout4.esm 921 texts on 8,680 stages, 54 with differing flags; every text resolves.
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
            RecordDetailHelpers.ListSection("Stages", StageItems(ReadStages(tree, nested)))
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
            RecordDetailHelpers.ListSection("Stages", StageItems(ReadStages(tree, true)))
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

    // Stateful walk mirroring the typed handler: a "Stages" node's element (one INDX) opens a stage; following
    // top-level QSDT nodes add to its flags (the last is shown); the next INDX or any QOBJ closes it. With nestedIndex
    // (Skyrim, Fallout 4 and Fallout 76) the INDX is a struct node "Stage Index" wrapping the u16 "Stage Index", read
    // through it. The flags shown are the log entry's QSDT (Complete Quest, Fail Quest), never the INDX struct's own
    // Flags byte. A stage whose element holds "Log Entries" (the nested walk of those three games) reads each log
    // entry's QSDT and CNAM there; no top-level QSDT follows it then.
    private static List<StageRead> ReadStages(IReadOnlyList<DecodedNode> tree, bool nestedIndex)
    {
        var stages = new List<StageRead>();
        StageRead? open = null;

        foreach (var node in tree)
        {
            if (node.Label == "Stages")
            {
                // Each "Stage [n]" child is its own INDX event, closing the previous stage.
                foreach (var stageStruct in node.Children)
                {
                    open = StageIndex(stageStruct, nestedIndex) is { } index ? new StageRead(index) : null;
                    if (open is null)
                    {
                        continue;
                    }

                    stages.Add(open);
                    if (ChildByLabel(stageStruct, "Log Entries") is { } entries)
                    {
                        open.ReadLogEntries(entries);
                    }
                }
            }
            else if (node.Signature == "QSDT")
            {
                if (open is not null && Bytes(node) is { Length: >= 1 } b)
                {
                    open.Flags.Add(b[0]);
                }
            }
            else if (node.Label == "Objectives")
            {
                open = null;
            }
        }

        return stages;
    }

    // The Stages rows: each stage in index order (stored order among equal indexes) as "[index]" with its flags, then a
    // row per log entry that has text (only a nested stage has any).
    private static List<RecordDetailListItem> StageItems(List<StageRead> stages)
    {
        var items = new List<RecordDetailListItem>();
        foreach (var stage in stages.OrderBy(s => s.Index))
        {
            var index = stage.Index.ToString(CultureInfo.InvariantCulture);
            items.Add(new RecordDetailListItem
            {
                Label = $"[{index}]",
                Value = stage.FlagsText()
            });
            foreach (var (position, text) in stage.Texts)
            {
                items.Add(new RecordDetailListItem
                {
                    Label = stage.EntryCount == 1
                        ? $"[{index}] Log Entry"
                        : $"[{index}] Log Entry {position.ToString(CultureInfo.InvariantCulture)}",
                    Value = text
                });
            }
        }

        return items;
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

    // A stage read from the tree: its index, its log entries' flags (each stored QSDT byte, in order) and the text of
    // each of its log entries that has one, with the entry's 1-based place among the stage's log entries.
    private sealed class StageRead(int index)
    {
        private bool _nested;

        public int Index { get; } = index;

        public List<byte> Flags { get; } = [];

        public List<(int Position, string Text)> Texts { get; } = [];

        public int EntryCount { get; private set; }

        // The nested walk's "Log Entries" array: each "Log Entry [n]" element's QSDT ("Stage Flags", a decoded u8) and
        // CNAM ("Log Entry", an lstring: the table's text, "LOOKUP FAILED! (.DLSTRINGS 0x...)" for an id the plugin's
        // table does not hold, the "<lstring #n>" placeholder without tables). Id 0 is "" and gives no row.
        public void ReadLogEntries(DecodedNode entries)
        {
            _nested = true;
            foreach (var entry in entries.Children)
            {
                EntryCount++;
                if (Int(entry.Children.FirstOrDefault(child => child.Signature == "QSDT")) is { } flags)
                {
                    Flags.Add((byte)flags);
                }

                if (DisplayText(entry.Children.FirstOrDefault(child => child.Signature == "CNAM")) is
                    { Length: > 0 } text)
                {
                    Texts.Add((EntryCount, text));
                }
            }
        }

        // The last log entry's flags (0x00 without one), as the flat read shows them; a nested stage whose log
        // entries store different flags shows each entry's in stored order.
        public string FlagsText()
        {
            if (_nested && Flags.Distinct().Skip(1).Any())
            {
                return "Flags " + string.Join(", ", Flags.Select(flags => $"0x{flags:X2}"));
            }

            var last = Flags.Count > 0 ? Flags[^1] : (byte)0;
            return $"Flags 0x{last:X2}";
        }
    }
}
