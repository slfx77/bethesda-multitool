using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallQbn1995RetailTests
{
    private const string October = @"Builds\The Elder Scrolls II - Daggerfall (1995-10, PC - Demo)\ARENA2";
    private const string November = @"Builds\The Elder Scrolls II - Daggerfall (1995-11-9, PC - Demo)\Game\ARENA2";

    private static string Require(string relativePath)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = RealAssetPaths.SampleDirectory(relativePath);
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage(relativePath));
        return directory!;
    }

    [Theory]
    [InlineData(October, 5, 59, 39)]
    [InlineData(November, 2, 16, 8)]
    public void BothDemoDirectoriesDecodeEveryProgramAndPreserveItsCompanion(string relativePath,
        int fileCount, int actionCount, int namedCount)
    {
        var directory = Require(relativePath);
        var quests = DaggerfallQuestFile.EnumerateNames(directory)
            .Select(name => DaggerfallQuestFile.Load(directory, name)).ToArray();
        Assert.Equal(fileCount, quests.Length);
        var named = 0;
        var actions = 0;
        foreach (var quest in quests)
        {
            Assert.Null(quest.ProgramError);
            var program = Assert.IsType<DaggerfallQbn1995Program>(quest.Program1995);
            actions += program.Actions.Count;
            var records = program.Items.Cast<DaggerfallQbn1995NamedRecord>().Concat(program.Npcs)
                .Concat(program.Places).Concat(program.Topics).Concat(program.Clocks).Concat(program.States).ToArray();
            named += records.Length;
            Assert.All(records, record => Assert.Equal(record.Index, (int)record.StoredIndex));
            Assert.DoesNotContain(quest.Diagnostics, d => d.Kind is DaggerfallQbnDiagnosticKind.ProgramUnreadable
                or DaggerfallQbnDiagnosticKind.MessageMissing or DaggerfallQbnDiagnosticKind.MacroUnresolved);
            var (rows, lastId) = quest.Name switch
            {
                "GIVEQ" => (13, 3000),
                "SAMPLE" => (1, 1000),
                "STARTUP" => (14, 3003),
                _ => (9, 4000)
            };
            Assert.Equal(rows, quest.Text!.Records.Count);
            Assert.Equal(lastId, quest.Text.Records[^1].Id);
            var page = DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(quest), new object(), 1);
            Assert.NotNull(page.Document.Text);
            if (quest.Name.StartsWith("N000000", StringComparison.Ordinal))
            {
                Assert.Equal("Requirements", quest.Text.FindById(202)!.Text);
                Assert.Equal(202, program.Topics[1].QrcTitleId);
                Assert.All(program.Actions.Take(4), action =>
                {
                    Assert.True(action.IsAnswerShapedDayWindow);
                    Assert.Empty(action.LiveMessages);
                });
            }
        }
        Assert.Equal(actionCount, actions);
        Assert.Equal(namedCount, named);
    }

    [Fact]
    public void OctoberUsesTheStoredCountsAndOnlyHandlerReadMessages()
    {
        var directory = Require(October);
        var give = DaggerfallQuestFile.Load(directory, "GIVEQ");
        var program = Assert.IsType<DaggerfallQbn1995Program>(give.Program1995);
        Assert.Equal(97295u, program.Items[0].Key);
        var macros = give.Macros1995().ToArray();
        Assert.Equal(20, macros.Length);
        Assert.Equal(9, macros.Select(row => row.Macro.Token).Distinct(StringComparer.Ordinal).Count());
        Assert.All(macros, row => Assert.NotNull(program.FindMacroRecord(row.Macro.Section, row.Macro.Key)));
        Assert.Equal(3, program.FindMacroRecord(0, 6953));
        Assert.Equal(1, program.FindMacroRecord(4, 3108));
        Assert.Equal(0, program.FindMacroRecord(3, 576));
        Assert.False(program.Actions[21].HasDispatchCase);
        Assert.Equal(53, program.Actions[21].Opcode);
        Assert.Equal(4, program.Actions[21].StoredOperandCount);
        Assert.All(program.Actions.Skip(3).Take(4), action =>
        {
            Assert.Equal(28, action.Opcode);
            Assert.Equal(3, action.StoredOperandCount);
            Assert.Empty(action.LiveMessages);
        });
        int[] answerActions = [8, 9, 11];
        Assert.Equal([2004, 2001, 2000], answerActions
            .Select(i => Assert.Single(program.Actions[i].LiveMessages).Id));
        Assert.True(program.Actions[10].IsAnswerShapedDayWindow);
        Assert.Empty(program.Actions[10].LiveMessages);

        var startup = DaggerfallQuestFile.Load(directory, "STARTUP");
        var start = Assert.IsType<DaggerfallQbn1995Program>(startup.Program1995);
        Assert.Equal(16, start.Actions.Count);
        Assert.Equal(532, start.TrailingBytes.Length);
        Assert.Equal(44, Assert.Single(start.Clocks).Kind2Argument);
        Assert.Equal(5921u, start.Clocks[0].Key);
        Assert.Equal(start.Clocks[0].Key, start.States[2].Key);
        Assert.Contains(start.Actions[0].LiveMessages, m => m.Id == 2004 && !m.IsEngineText);
        Assert.Contains(start.Actions[3].LiveMessages, m => m.Id == 2010 && !m.IsEngineText);
        Assert.Contains(start.Actions[4].LiveMessages, m => m.Id == 2011 && !m.IsEngineText);

        string[] distinctNames = ["GIVEQ", "N0000002", "SAMPLE", "STARTUP"];
        var distinct = distinctNames
            .Select(name => DaggerfallQuestFile.Load(directory, name).Program1995!);
        var census = distinct.SelectMany(p => p.Actions)
            .GroupBy(a => (a.Opcode, a.StoredOperandCount)).OrderBy(g => g.Key.Opcode);
        var measured = string.Join(" ", census.Select(g =>
            FormattableString.Invariant($"{g.Key.Opcode}/{g.Key.StoredOperandCount}={g.Count()}")));
        Assert.Equal("0/3=3 1/3=1 3/2=3 4/5=2 5/3=1 6/1=2 7/2=1 10/2=9 11/2=1 12/2=1 15/5=3 " +
            "16/5=6 17/4=1 23/3=2 24/2=3 28/3=4 29/4=1 36/2=1 37/2=1 43/3=1 51/1=3 53/4=1", measured);
    }
}
