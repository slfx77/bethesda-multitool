using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Minidump;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;

/// <summary>
///     QUEST-BROWSE: the QUST Stages section lists each log entry with its flags, log text and result script, the
///     stored source verbatim, else the decompiled text labeled a reconstruction. The section replaces the builders'
///     index-and-flags list after BuildQuest and QuestProfile ran, so both builders stay as they were.
/// </summary>
public sealed class QuestStageEntrySectionTests
{
    private const string TwoLineSource = "set x to 1\r\nset y to 2";

    private static readonly string[] ExpectedLabels = ["[10]", "[20]"];

    private static readonly string[] ExpectedStageTenItems =
    [
        "Flags|0x01",
        "Log Entry|Log A",
        "Result Script|Source (SCTX), 2 lines",
        "|" + TwoLineSource
    ];

    private static readonly string[] ExpectedStageTwentyItems =
    [
        "Log Entry|(this stage has no log entry)",
        "Result Script|None"
    ];

    private static readonly string[] ExpectedReconstructionItems =
    [
        "Flags|0x01",
        "Log Entry|Log A",
        "Result Script|No source (SCTX); Reconstruction (SCDA), 1 line",
        "|VERBOSE"
    ];

    private static readonly string[] ExpectedNumberedLabels = ["[30] Log Entry 1", "[30] Log Entry 2"];

    private static readonly string[] ExpectedBuilderItems = ["[10]|Flags 0x01", "[20]|Flags 0x00"];

    // Oblivion's QSDT is xEdit's boolean "Complete Quest" (OB-TOPIC-QUEST-SHOW); 0 reads "No".
    private static readonly string[] ExpectedOblivionItems =
    [
        "Complete Quest|No",
        "Log Entry|Kill the rat.",
        "Result Script|No source (SCTX); Reconstruction (SCDA), 1 line",
        "|PayFine"
    ];

    private static readonly string[] ExpectedDumpItems =
    [
        "Complete Quest|No",
        "Log Entry|Kill the rat.",
        "Result Script|Recovered source (dump fragment), 1 line",
        "|PayFine"
    ];

    [Fact]
    public void The_stage_list_becomes_log_text_and_script_rows()
    {
        Assert.True(RecordDetailPresenter.TryBuildForRecord(Quest(SourceEntries()), null, FormIdResolver.Empty,
            out var model));

        // Near misses: a second "Stages" section appended beside the builder's; the old "[10]" -> "Flags 0x01" item.
        var stages = Assert.Single(model!.Sections, section => section.Title == "Stages");
        Assert.Equal(ExpectedLabels, stages.Entries.Select(entry => entry.Label).ToArray());
        Assert.All(stages.Entries, entry => Assert.Equal(RecordDetailEntryKind.List, entry.Kind));
        Assert.Equal(ExpectedStageTenItems, Items(stages.Entries[0]));
        Assert.Equal(ExpectedStageTwentyItems, Items(stages.Entries[1]));
    }

    [Fact]
    public void A_decompiled_only_script_is_labeled_a_reconstruction()
    {
        var script = new DialogueResultScript
        {
            DecompiledText = "VERBOSE",
            CompiledData = [0x39, 0x01, 0x00, 0x00]
        };
        var entries = new List<QuestStageEntry> { Entry(10, 1, 0x01, "Log A", script) };

        Assert.True(RecordDetailPresenter.TryBuildForRecord(Quest(entries), null, FormIdResolver.Empty,
            out var model));

        // Near miss: the decompiled text labeled as source.
        var stages = Assert.Single(model!.Sections, section => section.Title == "Stages");
        Assert.Equal(ExpectedReconstructionItems, Items(stages.Entries[0]));
    }

    [Fact]
    public void Several_log_entries_are_numbered()
    {
        var entries = new List<QuestStageEntry>
        {
            Entry(30, 1, 0x00, "B1", null),
            Entry(30, 2, 0x02, "B2", null)
        };

        var section = QuestStageEntrySection.Build(entries, false);

        Assert.Equal(ExpectedNumberedLabels, section.Entries.Select(entry => entry.Label).ToArray());
    }

    [Fact]
    public void A_quest_without_stage_entries_keeps_the_builder_section()
    {
        Assert.True(RecordDetailPresenter.TryBuildForRecord(Quest([]), null, FormIdResolver.Empty, out var model));

        // The section RecordDetailBuilders.BuildQuest writes: one list entry, an index and its flags per stage.
        var stages = Assert.Single(model!.Sections, section => section.Title == "Stages");
        Assert.Equal(ExpectedBuilderItems, Items(Assert.Single(stages.Entries)));
    }

    [Fact]
    public void Show_lookup_uses_the_same_section()
    {
        var records = new RecordCollection
        {
            Quests = [Quest(SourceEntries())]
        };

        Assert.True(RecordDetailPresenter.TryBuildForLookup(records, FormIdResolver.Empty, 0x800, null,
            out var model));

        var stages = Assert.Single(model!.Sections, section => section.Title == "Stages");
        Assert.Equal(ExpectedLabels, stages.Entries.Select(entry => entry.Label).ToArray());
        Assert.Equal(ExpectedStageTenItems, Items(stages.Entries[0]));
    }

    [Fact]
    public void An_Oblivion_record_is_read_through_its_tree_source()
    {
        var record = OblivionRecord();
        var model = RecordDetailHelpers.Model("QUST", 0x1234, null, null,
        [
            RecordDetailHelpers.ListSection("Stages",
            [
                new RecordDetailListItem
                {
                    Label = "[10]",
                    Value = "Flags 0x00"
                }
            ])
        ]);

        var built = QuestStageEntrySection.AppendFor(model, record, BethesdaGame.Oblivion, FormIdResolver.Empty);

        // Near miss: New Vegas's table names the same bytes IsGreetingPlayer.
        var stages = Assert.Single(built.Sections, section => section.Title == "Stages");
        var entry = Assert.Single(stages.Entries);
        Assert.Equal("[10]", entry.Label);
        Assert.Equal(ExpectedOblivionItems, Items(entry));

        // Near misses: a record without a tree source, and a game whose stage scripts are Papyrus fragments, keep
        // the profile's model as it is.
        Assert.Same(model, QuestStageEntrySection.AppendFor(model, record with { TreeSource = null },
            BethesdaGame.Oblivion, FormIdResolver.Empty));
        Assert.Same(model, QuestStageEntrySection.AppendFor(model, record, BethesdaGame.Skyrim,
            FormIdResolver.Empty));
    }

    [Fact]
    public void A_schema_record_read_from_a_memory_dump_keeps_its_dump_label()
    {
        var model = RecordDetailHelpers.Model("QUST", 0x1234, null, null,
        [
            RecordDetailHelpers.ListSection("Stages",
            [
                new RecordDetailListItem
                {
                    Label = "[10]",
                    Value = "Flags 0x00"
                }
            ])
        ]);

        var built = QuestStageEntrySection.AppendFor(model, DumpRecord(), BethesdaGame.Oblivion,
            FormIdResolver.Empty);

        // Near miss: AppendFor without the dump flag labels the dump's text "Source (SCTX), 1 line", as a plugin's.
        var stages = Assert.Single(built.Sections, section => section.Title == "Stages");
        Assert.Equal(ExpectedDumpItems, Items(Assert.Single(stages.Entries)));
    }

    private static string[] Items(RecordDetailEntry entry) =>
        (entry.Items ?? []).Select(item => $"{item.Label}|{item.Value.TrimEnd('\r', '\n')}").ToArray();

    private static QuestRecord Quest(List<QuestStageEntry> entries) => new()
    {
        FormId = 0x800,
        EditorId = "TestQuest",
        Stages =
        [
            new QuestStage
            {
                Index = 10,
                Flags = 1,
                LogEntry = "Log A"
            },
            new QuestStage
            {
                Index = 20
            }
        ],
        StageEntries = entries
    };

    private static List<QuestStageEntry> SourceEntries()
    {
        var script = new DialogueResultScript
        {
            SourceText = TwoLineSource
        };
        return
        [
            Entry(10, 1, 0x01, "Log A", script),
            new QuestStageEntry
            {
                StageIndex = 20
            }
        ];
    }

    private static QuestStageEntry Entry(int stage, int ordinal, byte flags, string logText,
        DialogueResultScript? script)
    {
        var scripts = new List<DialogueResultScript>();
        if (script is not null)
        {
            scripts.Add(script);
        }

        return new QuestStageEntry
        {
            StageIndex = stage,
            EntryOrdinal = ordinal,
            Flags = flags,
            LogText = logText,
            ResultScripts = scripts
        };
    }

    /// <summary>
    ///     An Oblivion QUST laid out as the file holds it (a 24-byte header, then signature, u16 length and data per
    ///     subrecord), served by a <see cref="DecodedTreeSource" /> as the schema parser attaches one.
    /// </summary>
    private static GenericEsmRecord OblivionRecord()
    {
        var body = new List<byte>();
        AddSubrecord(body, "INDX", [0x0A, 0x00]);
        AddSubrecord(body, "QSDT", [0x00]);
        AddSubrecord(body, "CNAM", [.. Encoding.ASCII.GetBytes("Kill the rat."), 0]);
        var header = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), 4);
        AddSubrecord(body, "SCHR", header);
        AddSubrecord(body, "SCDA", [0x7B, 0x10, 0x00, 0x00]);
        return SchemaRecord(body, null);
    }

    /// <summary>The same layout read from a memory dump: one entry whose script is stored source alone.</summary>
    private static GenericEsmRecord DumpRecord()
    {
        var body = new List<byte>();
        AddSubrecord(body, "INDX", [0x0A, 0x00]);
        AddSubrecord(body, "QSDT", [0x00]);
        AddSubrecord(body, "CNAM", [.. Encoding.ASCII.GetBytes("Kill the rat."), 0]);
        AddSubrecord(body, "SCTX", [.. Encoding.ASCII.GetBytes("PayFine"), 0]);
        var dump = new MinidumpInfo
        {
            IsValid = true
        };
        return SchemaRecord(body, dump);
    }

    private static GenericEsmRecord SchemaRecord(List<byte> body, MinidumpInfo? dump)
    {
        var file = new byte[24 + body.Count];
        body.CopyTo(file, 24);
        var context = new RecordParserContext(
            new EsmRecordScanResult(), null, new ByteArrayMemoryAccessor(file), file.Length, dump);
        var descriptor = new DetectedMainRecord("QUST", (uint)body.Count, 0, 0x1234, 0, false)
        {
            HeaderSize = 24
        };
        var source = new DecodedTreeSource(context, new Dictionary<string, RecordDef>(StringComparer.Ordinal));
        return new GenericEsmRecord
        {
            FormId = 0x1234,
            RecordType = "QUST",
            TreeSource = source,
            Descriptor = descriptor
        };
    }

    private static void AddSubrecord(List<byte> body, string signature, byte[] data)
    {
        body.AddRange(Encoding.ASCII.GetBytes(signature));
        var length = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(length, (ushort)data.Length);
        body.AddRange(length);
        body.AddRange(data);
    }
}
