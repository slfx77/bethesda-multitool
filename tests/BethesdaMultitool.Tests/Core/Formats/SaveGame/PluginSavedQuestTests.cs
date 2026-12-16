using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Plugin;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>An invented quest as <c>TESQuest::SaveGame</c> writes it, and the journal it gives with a plugin.</summary>
public sealed class PluginSavedQuestTests
{
    private const uint QuestId = 0x400D62;
    private const uint EveryPart = 0xFC000007;
    private static readonly string[] Plugins = ["Skyrim.esm"];

    private static readonly RawSubrecord[] Aliases =
    [
        new("NEXT", []), new("ALST", [4, 0, 0, 0]), new("ALID", [.. "Giver\0"u8]), new("FNAM", [0, 0, 0, 0]),
        new("ALED", []), new("ALLS", [7, 0, 0, 0]), new("ALID", [.. "Town\0"u8]), new("ALED", [])
    ];

    [Fact]
    public void Quest_GivesItsStagesObjectivesAliasesAndRuns()
    {
        var quest = PluginSavedQuest.Read(new PluginSaveReader(Quest(0x801)), EveryPart);

        Assert.Equal(("running", false, false, true), (quest.State, quest.IsCompleted, quest.IsFailed, quest.IsTracked));
        Assert.Equal([new PluginSavedStage(0, true), new PluginSavedStage(20, true), new PluginSavedStage(200, false)],
            quest.Stages);
        Assert.Equal((ushort)20, quest.CurrentStage);
        Assert.Equal([(10u, true, true, false), (20u, true, false, false), (30u, false, false, true)],
            quest.Objectives.Select(objective =>
                (objective.Index, objective.IsShown, objective.IsCompleted, objective.IsFailed)));
        Assert.Equal([
            new PluginSavedAlias(0, new SaveRefId(0x401111), false),
            new PluginSavedAlias(4, new SaveRefId(0x801234), false),
            new PluginSavedAlias(7, new SaveRefId(0x402222), true)
        ], quest.Aliases);
        Assert.Equal([1u, 2u], quest.Runs.Select(run => run.Id));
        Assert.Equal((2u, (ushort)20, (byte)1),
            (quest.CurrentRun!.Id, quest.CurrentRun.JournalStage, quest.CurrentRun.JournalEntry));
        Assert.Equal(0, quest.BytesLeft);
    }

    [Theory]
    [InlineData(0x0000, "stopped", false, false)]
    [InlineData(0x0080, "stopping", false, false)]
    [InlineData(0x0081, "starting", false, false)]
    [InlineData(0x0102, "stopped", true, false)]
    [InlineData(0x0042, "stopped", true, true)]
    public void Flags_TellTheState(int flags, string state, bool isCompleted, bool isFailed)
    {
        var quest = PluginSavedQuest.Read(new PluginSaveReader(new SaveWriter().UInt16((ushort)flags).ToArray()), 2);

        Assert.Equal((state, isCompleted, isFailed), (quest.State, quest.IsCompleted, quest.IsFailed));
        Assert.Null(quest.CurrentStage);
        Assert.Null(quest.CurrentRun);
    }

    [Fact]
    public void PartsTheSaveLeavesOut_StayOpen()
    {
        var quest = PluginSavedQuest.Read(new PluginSaveReader([]), 0);

        Assert.Null(quest.State);
        Assert.Empty(quest.Stages);
        Assert.Empty(quest.Runs);
    }

    [Fact]
    public void Texts_AreFoundByStageAndEntry()
    {
        var texts = PluginQuestTexts.Read(QuestTree(), Aliases);

        Assert.Equal("First words.", texts.Journal[(20, 0)]);
        Assert.Equal("Bring <Global=TestCount> to <Alias=Giver> in <alias=Town>. <Alias.Race=Giver>",
            texts.Journal[(20, 1)]);
        Assert.Equal(2, texts.Journal.Count);
        Assert.Equal([(20, "First words."), (20, texts.Journal[(20, 1)]), (200, null)], texts.Entries);
        Assert.Equal("Talk to <Alias=Giver>", texts.Objectives[10]);
        Assert.Equal(2, texts.Objectives.Count);
        Assert.Equal(("Giver", "Town"), (texts.Aliases[4], texts.Aliases[7]));
    }

    [Fact]
    public void Reports_WriteTheJournalWithItsNames()
    {
        using var file = new TempSave(PluginSaveContentsTests.Save("TESV_SAVEGAME", 9,
        [
            (QuestId, EveryPart, PluginSaveForm.Quest, Quest(0x1), true),
            (QuestId + 1, 2, PluginSaveForm.Quest, new SaveWriter().UInt16(0x42).ToArray(), false)
        ]));
        var contents = PluginSaveContents.Read(PluginSaveFile.TryRead(file.Path)!)!;
        var resolver = new FormIdResolver(new Dictionary<uint, string> { [0x35] = "TestCount" },
            new Dictionary<uint, string> { [0xD62] = "A Small Favor", [0x3333] = "Testus", [0x4444] = "Testheim" });
        var names = new PluginSaveNames(contents, resolver, Plugins,
            new Dictionary<uint, PluginQuestTexts> { [0xD62] = PluginQuestTexts.Read(QuestTree(), Aliases) });

        var reports = PluginSaveReport.Generate(contents, names);

        Assert.Equal([
            "0x00000D62,Skyrim.esm,A Small Favor,running,,,20,0 20," +
            "\"10 completed, shown; 20 shown; 30 failed\",20,1,2",
            "0x00000D63,Skyrim.esm,,stopped,failed,,,,,,,0"
        ], Lines(reports["quests.csv"]).Skip(1));
        Assert.Equal("0x00000D62,Skyrim.esm,A Small Favor,7,Town,location,0x00002222,Skyrim.esm,",
            Lines(reports["quest_aliases.csv"])[^1]);
        Assert.Equal([
            "A Small Favor", "", "First words.", "",
            "A Small Favor", "", "Bring 3 to Testus in Testheim. <Alias.Race=Giver>", "",
            "* Talk to Testus (completed)", "* 20", "", ""
        ], reports["journal.txt"].ReplaceLineEndings("\n").Split('\n'));
    }

    [Fact]
    public void WithoutAPlugin_ThereIsNoJournal()
    {
        using var file = new TempSave(PluginSaveContentsTests.Save("FO4_SAVEGAME", 15,
            [(QuestId, EveryPart, PluginSaveForm.Quest, Quest(0x1), false)]));
        var contents = PluginSaveContents.Read(PluginSaveFile.TryRead(file.Path)!)!;

        var reports = PluginSaveReport.Generate(contents, new PluginSaveNames(contents));

        Assert.False(reports.ContainsKey("journal.txt"));
        Assert.Equal(2, Lines(reports["quests.csv"]).Length);
        Assert.Equal(4, Lines(reports["quest_aliases.csv"]).Length);
    }

    private static string[] Lines(string report) => report.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');

    private static byte[] Quest(ushort flags) => new SaveWriter()
        .Bytes(1, 2, 3, 4, 5, 6).UInt16(flags).Single(5)
        .Counted(3).UInt16(0).Byte(1).UInt16(20).Byte(1).UInt16(200).Byte(0)
        .Counted(3).UInt32(10).UInt32(3).UInt32(20).UInt32(1).UInt32(30).UInt32(4)
        .Byte(0)
        .UInt32(2).UInt32(0).Byte(0).Record(0x401111)
        .UInt32(4).Byte(1).Record(0x801234).Record(0x403333).Record(0).Record(0).Record(0) // a temporary one
        .UInt32(1).UInt32(7).Record(0x402222)
        .Byte(1).UInt32(44).UInt32(9).UInt32(3).UInt32(0).Record(0x401111).UInt32(3).UInt32(77).UInt32(2).Record(0)
        .UInt32(2).Counted(2)
        .UInt32(1).Counted(0).Counted(0).UInt16(20).Byte(0)
        .UInt32(2).Counted(2).UInt32(4).Record(0x403333).UInt32(7).Record(0x404444)
        .Counted(1).Record(0x400035).Single(3).UInt16(20).Byte(1)
        .Byte(1).ToArray();

    /// <summary>
    ///     A quest as the schema decoder gives it: the stage index one level deeper, texts as values, no aliases.
    /// </summary>
    private static DecodedNode[] QuestTree() =>
    [
        Group("Stages",
            Group("Stage", Stage(20), Group("Log Entries",
                Group("Log Entry", Node("QSDT", 0L), Text("CNAM", "First words.")),
                Group("Log Entry", Node("QSDT", 0L),
                    Text("CNAM", "Bring <Global=TestCount> to <Alias=Giver> in <alias=Town>. <Alias.Race=Giver>")))),
            Group("Stage", Stage(200), Group("Log Entries",
                Group("Log Entry", Node("QSDT", 1L), Text("CNAM", "LOOKUP FAILED! (.DLSTRINGS 0x1)"))))),
        Group("Objectives",
            Group("Objective", Node("QOBJ", 10L), Text("NNAM", "Talk to <Alias=Giver>")),
            Group("Objective", Node("QOBJ", 30L), Text("NNAM", "Never shown"))),
        Text("NNAM", "A note behind the aliases")
    ];

    private static DecodedNode Stage(long index) => new()
    {
        Label = "Stage Index",
        Signature = "INDX",
        Children = [new DecodedNode { Label = "Stage Index", RawValue = index }]
    };

    private static DecodedNode Group(string label, params DecodedNode[] children) =>
        new() { Label = label, Children = children };

    private static DecodedNode Node(string signature, long value) =>
        new() { Label = signature, Signature = signature, RawValue = value };

    /// <summary>A text from the plugin's tables: the raw value is its number there.</summary>
    private static DecodedNode Text(string signature, string value) =>
        new() { Label = signature, Signature = signature, RawValue = 12u, Value = value };

    private sealed class TempSave : IDisposable
    {
        public TempSave(byte[] bytes)
        {
            Path = System.IO.Path.GetTempFileName();
            File.WriteAllBytes(Path, bytes);
        }

        public string Path { get; }

        public void Dispose() => File.Delete(Path);
    }
}
