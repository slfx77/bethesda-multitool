using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Core.Formats.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic;

/// <summary>
///     A Morrowind load order's merged collection (<see cref="SemanticSourceSet.BuildMergedRecords" />, the path of a
///     Data Files folder) carries the dialogue merged by topic name across the plugins, not one plugin's tree.
/// </summary>
public sealed class SemanticSourceSetTes3DialogueTests
{
    private static readonly string[] BothResponses = ["From the master.", "From the expansion."];

    /// <summary>
    ///     Two plugins each define "background" with one line; the expansion's line follows the master's (its PNAM).
    ///     Near miss: the generic merge's tree, which keeps one plugin's topic and its one line.
    /// </summary>
    [Fact]
    public void TheMergedTreeHoldsBothPluginsLinesUnderOneTopic()
    {
        var master = Tes3DialogueTreeBuilder.WithTes3Dialogue(Plugin("background",
            new Tes3InfoDetail { Id = "100", Response = "From the master." }));
        var expansion = Tes3DialogueTreeBuilder.WithTes3Dialogue(Plugin("Background",
            new Tes3InfoDetail { Id = "200", PreviousId = "100", Response = "From the expansion." }));
        var set = new SemanticSourceSet([Source("Morrowind.esm", master), Source("Tribunal.esm", expansion)]);

        var merged = set.BuildMergedRecords();

        Assert.NotNull(merged);
        Assert.NotNull(merged.DialogueTree);
        var topic = Assert.Single(merged.DialogueTree.OrphanTopics);
        Assert.Equal("Background", topic.TopicName);
        Assert.Equal(BothResponses, topic.InfoChain.Select(node => node.Info.Tes3!.Response));
    }

    private static RecordCollection Plugin(string topicName, Tes3InfoDetail line)
    {
        return new RecordCollection
        {
            IsTes3 = true,
            DialogTopics = [Tes3DialogueFixtures.Topic(0x00000001, topicName)],
            Dialogues = [Tes3DialogueFixtures.Info(0x00000002, 0x00000001, line)]
        };
    }

    private static SemanticSource Source(string fileName, RecordCollection records)
    {
        return new SemanticSource
        {
            FilePath = fileName,
            FileType = AnalysisFileType.EsmFile,
            Records = records,
            Resolver = records.CreateResolver()
        };
    }
}
