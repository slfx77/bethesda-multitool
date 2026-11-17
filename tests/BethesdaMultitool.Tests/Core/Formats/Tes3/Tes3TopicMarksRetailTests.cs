using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     Morrowind rule 21 on the Steam masters merged as a Data Files folder (Morrowind, Tribunal, Bloodmoon). Every
///     number was measured by the package's own helper (TestOutput/matrix-plan-20261116/MW-CHOICE-LINKS/measure/
///     mcl_measure.py, measure.json; its literal '@'/'#' buffer control agreed on every fifth text) and agrees with
///     the second reader's (L2-MW/B-verify/VERIFY.md section 4): 24,962 texts (INFOs not Voice, not quest-name, with a
///     response), 63,347 marks, all of Regular topics, the line's own topic marked in 4,737 texts. The two lines are
///     the design's controls (design/core/out/mw_controls.txt section 3), re-measured by the helper.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Tes3TopicMarksRetailTests
{
    private static readonly string[] VivecKeywords = ["Ordinators", "Dagoth Ur", "Shal", "Dissident Priests"];

    private static readonly string[] HuleeyaKeywords =
    [
        "Temple", "Nerevarine prophecies", "Imperial law", "Nerevarine cult", "the Empire", "Ashlanders", "Ordinators"
    ];

    /// <summary>
    ///     Near misses (the second reader's counts of texts whose marks differ from the program's): longest name first
    ///     334 texts, whole words only 4,119, alphabetical order 4,866; BMT's rule before this package 4,501 (that
    ///     last one re-measured by the package's helper). The builder's lists are pinned too: the own topic listed in
    ///     4,737 texts, and 56,264 listed (text, topic) pairs, 56,279 less the 15 of "my tale", the one marked topic
    ///     with no response (rule 22; measure/noinfo.txt). Near misses: 56,279 (every mark listed), or a builder that
    ///     drops the own topic.
    /// </summary>
    [Fact]
    public async Task TheMastersHoldTheMeasuredTextsAndMarks()
    {
        var view = await MergedAsync();
        var marker = Tes3TopicMarks.Prepare(view.Topics);

        var texts = 0;
        var marks = 0;
        var ownMarked = 0;
        var otherTypes = 0;
        var noResponseMarks = 0;
        var listed = 0;
        var ownListed = 0;
        foreach (var topic in view.Topics)
        {
            foreach (var node in topic.InfoChain)
            {
                if (node.Info.Tes3 is not { } detail || !Tes3TopicMarks.IsMarked(detail) ||
                    node.Info.Responses is not [{ Text: { Length: > 0 } text }, ..])
                {
                    continue;
                }

                var found = marker.Mark(text);
                texts++;
                marks += found.Count;
                ownMarked += found.Any(mark => ReferenceEquals(mark.Topic, topic)) ? 1 : 0;
                otherTypes += found.Count(mark => mark.Topic.Topic?.Tes3DialogType != Tes3DialogType.RegularTopic);
                noResponseMarks += found.Count(mark => mark.Topic.InfoChain.Count == 0);

                // The builder's route (AddKeywords): what the Dialogue tab and the CLI list.
                listed += node.KeywordTopics.Count;
                ownListed += node.KeywordTopics.Exists(listedTopic => ReferenceEquals(listedTopic, topic)) ? 1 : 0;
            }
        }

        Assert.Equal(24_962, texts);
        Assert.Equal(63_347, marks);
        Assert.Equal(4_737, ownMarked);
        Assert.Equal(0, otherTypes);
        Assert.Equal(15, noResponseMarks);
        Assert.Equal(4_737, ownListed);
        Assert.Equal(56_264, listed);
    }

    /// <summary>
    ///     Vivec on "persecute the Dissident Priests" (INFO 6194753923986752): "Shal" is marked inside "shall", which
    ///     the whole-word rule never did. Huleeya on "persecution of the Nerevarine" (INFO 877293542484232453):
    ///     "Nerevarine cult" is marked in "Nerevarine cultists", where the old rule linked "Nerevarine". Near miss:
    ///     the old keyword lists (no Shal; Nerevarine added last).
    /// </summary>
    [Fact]
    public async Task TheControlLinesNameTheProgramsTopics()
    {
        var view = await MergedAsync();

        Assert.Equal(VivecKeywords, Keywords(view, "6194753923986752"));
        Assert.Equal(HuleeyaKeywords, Keywords(view, "877293542484232453"));
    }

    private static List<string> Keywords(Tes3DialogueView view, string id)
    {
        var node = Assert.Single(view.Topics.SelectMany(topic => topic.InfoChain),
            candidate => candidate.Info.Tes3?.Id == id);
        return node.KeywordTopics.Select(topic => topic.TopicName ?? "").ToList();
    }

    private static async Task<Tes3DialogueView> MergedAsync()
    {
        var esm = RealAssetPaths.Masters.Morrowind();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("Morrowind.esm"));

        var merged = await SemanticSourceSetBuilder.LoadMergedBaseDirectoryAsync(Path.GetDirectoryName(esm)!,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(merged);
        var view = Tes3DialogueTreeBuilder.For(merged.Records);
        Assert.Equal(2_884, view.Topics.Count);
        return view;
    }
}
