using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Semantic;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3PluginBytes;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     Where an INFO lands in its topic when several Morrowind files merge (Morrowind rules 2, 3 and 4, read in
///     Morrowind.exe; <see cref="Tes3DialogueTreeBuilder" />): tiny plugins written as bytes
///     (<see cref="Tes3PluginBytes" />), each loaded through the real loader, merged as a load order merges them
///     (<see cref="SemanticSourceSet.BuildMergedRecords" />: source i is stamped i). The order matters because the game
///     says the first response that passes. Each near miss is the order a wrong rule gives; where the rule this package
///     replaced gives it, the summary says so.
/// </summary>
public sealed class Tes3DialogueMergeOrderTests
{
    private const string TopicName = "idle";

    private static readonly string[] FileNames = ["Morrowind.esm", "Tribunal.esm", "Bloodmoon.esm"];

    private static readonly string[] RedefinitionStays = ["a", "c", "b"];
    private static readonly string[] MovedNamingNothingLeads = ["c", "a", "b"];
    private static readonly string[] NewNamingNothingTrails = ["a", "b", "n"];
    private static readonly string[] MovedAfterNamed = ["e", "a", "d", "b", "c"];
    private static readonly string[] StoredOrder = ["z", "a", "b", "c"];
    private static readonly string[] PlacedByPnamBehindFileZero = ["a", "c", "b"];
    private static readonly string[] DeletedHoldsItsPlace = ["a", "d", "c"];

    /// <summary>
    ///     Plugin 0: a, b (PNAM a). Plugin 1: c (PNAM a), new, right after a: [a, c, b]. Plugin 2 redefines b with
    ///     the same PNAM a: it keeps its place (rule 4), and its definition is plugin 2's. Near miss: [a, b, c], b put
    ///     again right after its PNAM, the rule this package replaced (the masters' topic "idle", measured).
    /// </summary>
    [Fact]
    public async Task AnUnchangedPnamRedefinitionKeepsItsPlace()
    {
        var chain = await MergedAsync(
            [Dial(), Info("a", ""), Info("b", "a")],
            [Dial(), Info("c", "a")],
            [Dial(), Info("b", "a", "Redefined.")]);

        Assert.Equal(RedefinitionStays, Ids(chain));
        Assert.Equal(2u, chain[2].Info.FormId >> 24);
        Assert.Equal("Redefined.", chain[2].Info.Tes3!.Response);
    }

    /// <summary>
    ///     Plugin 0: a, b (PNAM a), c (PNAM b). Plugin 1 redefines c with the PNAM x, which no INFO of the topic has:
    ///     it moves to the front (rule 4). Near miss: [a, b, c], c at the end, the rule this package replaced.
    /// </summary>
    [Fact]
    public async Task AMovedInfoNamingNothingGoesToTheFront()
    {
        var chain = await MergedAsync(
            [Dial(), Info("a", ""), Info("b", "a"), Info("c", "b")],
            [Dial(), Info("c", "x")]);

        Assert.Equal(MovedNamingNothingLeads, Ids(chain));
        Assert.Equal(1u, chain[0].Info.FormId >> 24);
    }

    /// <summary>
    ///     Plugin 0: a, b (PNAM a). Plugin 1 adds n with the PNAM x, which no INFO of the topic has: a NEW INFO goes
    ///     to the end (rule 3). Near miss: [n, a, b], the front, the moved INFO's branch applied to a new one. The rule
    ///     this package replaced gives the expected order too: the test guards against over-correction.
    /// </summary>
    [Fact]
    public async Task ANewInfoNamingNothingGoesToTheEnd()
    {
        var chain = await MergedAsync(
            [Dial(), Info("a", ""), Info("b", "a")],
            [Dial(), Info("n", "x")]);

        Assert.Equal(NewNamingNothingTrails, Ids(chain));
    }

    /// <summary>
    ///     The three branches the masters' later files reach besides an unchanged PNAM (measured on Tribunal and
    ///     Bloodmoon: 17 moves, 613 already in place, 1,134 new INFOs with an empty PNAM). Plugin 0: a, b (PNAM a), c
    ///     (PNAM b), d (PNAM c). Plugin 1: d with the PNAM a moves right after a: [a, d, b, c]; b with the PNAM d
    ///     already follows d and stays; e, new, with an empty PNAM, goes to the front (rule 3):
    ///     [e, a, d, b, c]. Near misses: every redefinition kept in place ([e, a, b, c, d]); e at the end.
    /// </summary>
    [Fact]
    public async Task AChangedPnamMovesAfterTheInfoItNamesAndANewEmptyPnamLeads()
    {
        var chain = await MergedAsync(
            [Dial(), Info("a", ""), Info("b", "a"), Info("c", "b"), Info("d", "c")],
            [Dial(), Info("d", "a"), Info("b", "d", "Stays."), Info("e", "")]);

        Assert.Equal(MovedAfterNamed, Ids(chain));
        Assert.Equal("Stays.", chain[3].Info.Tes3!.Response);
    }

    /// <summary>
    ///     The first file keeps its stored order and only an empty PNAM puts an INFO at the front (rule 3): a, b (PNAM
    ///     a), c (PNAM a), z (empty) give [z, a, b, c]. Near miss: [z, a, c, b], c right after its PNAM, the rule this
    ///     package replaced (no master INFO has such a PNAM: measured, 0).
    /// </summary>
    [Fact]
    public async Task TheFirstFileKeepsItsStoredOrder()
    {
        var chain = await MergedAsync([Dial(), Info("a", ""), Info("b", "a"), Info("c", "a"), Info("z", "")]);

        Assert.Equal(StoredOrder, Ids(chain));
    }

    /// <summary>
    ///     The first file is stamp 0, the program's file index 0, even when it holds no INFO of the topic: behind a
    ///     plugin 0 that holds the topic but no INFO, plugin 1's a, b (PNAM a), c (PNAM a) are a later file's, each
    ///     placed by its PNAM: [a, c, b]. Near miss: [a, b, c], plugin 1 taken as the first file (the lowest stamp
    ///     present, the reading the review ruled out). The rule this package replaced gives the expected order too.
    /// </summary>
    [Fact]
    public async Task ALaterFilesInfosArePlacedByTheirPnamWhenFileZeroHoldsNone()
    {
        var chain = await MergedAsync(
            [Dial()],
            [Dial(), Info("a", ""), Info("b", "a"), Info("c", "a")]);

        Assert.Equal(PlacedByPnamBehindFileZero, Ids(chain));
    }

    /// <summary>
    ///     A deleted INFO stays in the list (a deleted INFO never passes: rule 2) and holds its place for the INFOs
    ///     placed after it. Plugin 0: a, b (PNAM a), c (PNAM b). Plugin 1 deletes b. Plugin 2 adds d with the PNAM b:
    ///     it goes right after the deleted b, and the view leaves b out: [a, d, c]. Near miss: [a, c, d], b removed at
    ///     once so d names nothing and goes to the end (the rule before this package). No master deletes an INFO
    ///     (measured: 0 of 36,954).
    /// </summary>
    [Fact]
    public async Task ADeletedInfoHoldsItsPlaceForTheInfosPlacedAfterIt()
    {
        var chain = await MergedAsync(
            [Dial(), Info("a", ""), Info("b", "a"), Info("c", "b")],
            [Dial(), Deleted("b", "a")],
            [Dial(), Info("d", "b")]);

        Assert.Equal(DeletedHoldsItsPlace, Ids(chain));
    }

    /// <summary>
    ///     The Records tab's "Replaced by" row finds the winning definition with case ignored, as the merge matches
    ///     ids (rule 3): Morrowind.esm's x7 is replaced by Tribunal.esm's X7, linked. Near miss: "a later definition
    ///     (none left in the merged view)", the ordinal match.
    /// </summary>
    [Fact]
    public async Task AnIdRedefinedInAnotherCaseNamesItsReplacement()
    {
        var merged = await MergedRecordsAsync(
            [Dial(), Info("x7", "", "Old.")],
            [Dial(), Info("X7", "", "New.")]);
        var original = merged.Dialogues.Single(info => info.Tes3 is not null && info.FormId >> 24 == 0);
        var winner = merged.Dialogues.Single(info => info.Tes3 is not null && info.FormId >> 24 == 1);

        var model = Tes3DialogueRecordViews.BuildInfo(original, Tes3DialogueContext.For(merged));

        var identity = Assert.Single(model.Sections, section => section.Title == "Identity").Entries;
        var replaced = Assert.Single(identity, entry => entry.Label == "Replaced by");
        Assert.Equal("Tribunal.esm", replaced.Value);
        Assert.Equal(winner.FormId, replaced.LinkedFormId);
    }

    private static async Task<List<InfoDialogueNode>> MergedAsync(params byte[][][] plugins)
    {
        var merged = await MergedRecordsAsync(plugins);
        var topic = Tes3DialogueTreeBuilder.For(merged).FindTopic(TopicName);
        Assert.NotNull(topic);
        return topic.InfoChain;
    }

    private static async Task<RecordCollection> MergedRecordsAsync(params byte[][][] plugins)
    {
        var sources = new List<SemanticSource>();
        for (var i = 0; i < plugins.Length; i++)
        {
            var (records, resolver) = await LoadAsync(plugins[i]);
            sources.Add(new SemanticSource
            {
                FilePath = FileNames[i],
                FileType = AnalysisFileType.EsmFile,
                Records = records,
                Resolver = resolver
            });
        }

        var merged = new SemanticSourceSet(sources).BuildMergedRecords();
        Assert.NotNull(merged);
        return merged;
    }

    private static IEnumerable<string> Ids(List<InfoDialogueNode> chain)
    {
        return chain.Select(node => node.Info.Tes3!.Id);
    }

    private static byte[] Dial()
    {
        return Record("DIAL", ("NAME", Z(TopicName)), ("DATA", new byte[1]));
    }

    /// <summary>
    ///     An INFO of INAM, PNAM (a lone NUL when empty), NNAM, a 12-byte DATA (the PC layout) and NAME.
    /// </summary>
    private static byte[] Info(string id, string previousId, string text = "Line.")
    {
        return Record("INFO",
            ("INAM", Z(id)),
            ("PNAM", Z(previousId)),
            ("NNAM", Z("")),
            ("DATA", new byte[12]),
            ("NAME", Z(text)));
    }

    /// <summary>A deleted INFO: INAM, PNAM, NNAM, a 12-byte DATA and a 4-byte DELE.</summary>
    private static byte[] Deleted(string id, string previousId)
    {
        return Record("INFO",
            ("INAM", Z(id)),
            ("PNAM", Z(previousId)),
            ("NNAM", Z("")),
            ("DATA", new byte[12]),
            ("DELE", new byte[4]));
    }
}
