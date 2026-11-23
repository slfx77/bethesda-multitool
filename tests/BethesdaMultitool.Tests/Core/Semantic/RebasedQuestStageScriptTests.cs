using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic;

public sealed class RebasedQuestStageScriptTests
{
    private const uint QuestId = 0x03000B00;
    private static readonly Dictionary<string, RecordDef> NoDefinitions = new(StringComparer.Ordinal);

    [Theory]
    [InlineData(BethesdaGame.Oblivion, "PayFine", false)]
    [InlineData(BethesdaGame.Fallout3, "IsGreetingPlayer", false)]
    [InlineData(BethesdaGame.FalloutNewVegas, "IsGreetingPlayer", false)]
    [InlineData(BethesdaGame.Oblivion, "PayFine", true)]
    [InlineData(BethesdaGame.FalloutNewVegas, "IsGreetingPlayer", true)]
    public void Selected_stage_names_its_owning_plugins_references(BethesdaGame game, string function, bool identity)
    {
        // The patch lists Base, Target, Missing. The installed order puts Decoy in slot 1 and Target in slot 2.
        // Its bytecode issues the same command on Target, a missing master, and an invalid slot.
        var (record, _) = VmadTestBytes.Record("QUST", QuestId, false, NoDefinitions, "Example",
            ("INDX", [10, 0]), ("QSDT", [0]),
            ("SCDA", [0x1c, 0, 1, 0, 0x7b, 0x10, 0, 0,
                      0x1c, 0, 2, 0, 0x7b, 0x10, 0, 0,
                      0x1c, 0, 3, 0, 0x7b, 0x10, 0, 0]),
            ("SCRO", [0, 8, 0, 1]), ("SCRO", [0, 8, 0, 2]), ("SCRO", [0, 8, 0, 7]),
            ("QSDT", [0]), ("SCTX", "Decoy.Verbatim\0"u8.ToArray()));
        var collection = new RecordCollection { Game = game };
        if (game == BethesdaGame.Oblivion)
        {
            collection.GenericRecords.Add(record);
        }
        else
        {
            var entries = QuestStageEntryReader.Read(record.ReadSubrecords()!, false, game, record.EditorId,
                QuestId, _ => "WrongParseTimeName");
            collection.Quests.Add(new QuestRecord { FormId = QuestId, EditorId = record.EditorId, StageEntries = entries });
        }

        static IReadOnlyList<string> Masters(string file) => file == "Patch.esp"
            ? ["Base.esm", "Target.esm", "Missing.esm"] : [];
        var mapper = identity
            ? Tes4LoadOrderFormIdMapper.TryCreate(["Base.esm", "Target.esm", "Decoy.esm"], "Patch.esp", Masters)
            : Tes4LoadOrderFormIdMapper.TryCreate(["Base.esm", "Decoy.esm", "Target.esm", "Patch.esp"],
                mastersReader: Masters);
        var selected = mapper!.Namespaced(collection, "Patch.esp");
        var resolver = new FormIdResolver(new Dictionary<uint, string>
        {
            [0x01000800] = identity ? "Target" : "Decoy", [0x02000800] = identity ? "WrongRawName" : "Target",
            [0x03000800] = "Patch", [0x04000800] = "MissingMasterOverride", [0x07000800] = "WrongRawName"
        }, []);
        RecordDetailModel? fields;
        if (game == BethesdaGame.Oblivion)
        {
            var clone = Assert.Single(selected.GenericRecords);
            Assert.NotNull(QuestSummaryBuilder.TrySource(clone, game, resolver));
            fields = QuestStageEntrySection.AppendFor(RecordDetailHelpers.Model("QUST", QuestId, "Example", null, []),
                clone, game, resolver);
        }
        else
        {
            Assert.True(RecordDetailPresenter.TryBuildForRecord(Assert.Single(selected.Quests), selected, resolver, out fields));
        }

        var stages = Assert.Single(fields!.Sections, section => section.Title == "Stages");
        var code = stages.Entries.SelectMany(entry => entry.Items!).Where(item => item.IsCode)
            .Select(item => item.Value.Trim()).ToArray();
        Assert.Equal(2, code.Length);
        Assert.Equal(new[] { $"Target.{function}", $"0x02000800.{function}", $"0x07000800.{function}" },
            code[0].Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        Assert.Equal("Decoy.Verbatim", code[1]);
    }
}
