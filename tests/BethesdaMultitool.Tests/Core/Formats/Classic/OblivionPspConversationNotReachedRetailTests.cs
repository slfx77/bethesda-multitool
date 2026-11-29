using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the <c>NotReached</c> field of the Oblivion PSP conversation records on
///     the staged builds. Every expected value is measured by the graph script
///     (<c>TestOutput/mobile-20261111/PSP-CONV/measure/p5-graph.txt</c>, "G n" below: the T lines 140 to 144 for the
///     counts, the P lines 165 to 172 for 2007-1-31 and 175 to 185 for 2007-4-27, one line a record; the start numbers of
///     the N lines of <c>measure/p5-2007-1-31.txt</c> and <c>measure/p5-2007-4-27.txt</c>); the texts are those forms
///     written out with each line's numbers.
/// </summary>
/// <remarks>
///     Cost: each build's load reads the whole pack and the boot file once and every entry-shaped member once more (13 to
///     216 MB a build); one record list per build is shared with the other retail classes of these records
///     (<see cref="OblivionPspRetailRecords" />).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class OblivionPspConversationNotReachedRetailTests
{
    private const string LaterOutside = " A message from outside can make a State current by its number (conversation rule 12).";

    private const string LaterOne =
        " (conversation rule 2), and no line target, choice target or next leads from there to it (conversation rules 3 and 4)." +
        LaterOutside;

    private const string LaterSeveral =
        " (conversation rule 2), and no line target, choice target or next leads from there to them (conversation rules 3 and 4)." +
        LaterOutside;

    /// <summary>
    ///     2007-1-31, G 165 to 172 (F, D and start of each P line), as EditorID and text. The 2007-4-27 records of the same
    ///     names have the same F, D and start (G 175 to 185).
    /// </summary>
    private static readonly string[] January31 =
    [
        "QUEST_1_TALK|State 3: a talk opens in State 1" + LaterOne,
        "RhaltaCity3_Gashpon_1|State 2: a talk opens in State 0" + LaterOne,
        "RP1_PQ5_CV1_Zurul|States 2, 3, and 4: a talk opens in State 0" + LaterSeveral,
        "Zurul_Intro|States 0, 1, and 2: no talk opens, as the stored number is 255 (conversation rule 2)." + LaterOutside,
        "Opening_Scene|State 0: a talk opens in State 1" + LaterOne,
        "Opening_Scene__2|State 0: a talk opens in State 1" + LaterOne,
        "Trader|States 3 and 4: a talk opens in State 0" + LaterSeveral,
        "HU1_SQ2_Viska|States 6 and 7: a talk opens in State 0 (conversation rule 2), and no line target, choice target or next leads from there to them (conversation rules 3 and 4). The second State numbered 0 is never taken by number (conversation rule 2)." +
        LaterOutside
    ];

    /// <summary>2007-4-27, G 175 to 185: the eight names of 2007-1-31 and three more (G 175, 184 and 185).</summary>
    private static readonly string[] April27 =
    [
        .. January31,
        "D2_AC1_Part2_NPC_Conv|State 0: a talk opens in State 1" + LaterOne,
        "D3_AC1_GK_Conv|State 8: a talk opens in State 0" + LaterOne,
        "D3_AC1_TW_Conv|State 6: a talk opens in State 0" + LaterOne
    ];

    /// <summary>
    ///     The records that print NotReached: 0 / 0 / 8 / 0 / 11 from 2006-11-21 to 2007-4-27 (G 140 to 144,
    ///     entriesPrinted; 8 records of 2007-1-11 and 2007-2-1 have a State not reached but no read program, and none of
    ///     2006-11-21 has one under any of the three readings of a choice target, G 160). Catches the field printed for an
    ///     unread build, places counted as records, the 2006-11-21 targets read as numbers only.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="printed">The records with a NotReached field.</param>
    [Theory]
    [InlineData("2006-11-21", 0)]
    [InlineData("2007-1-11", 0)]
    [InlineData("2007-1-31", 8)]
    [InlineData("2007-2-1", 0)]
    [InlineData("2007-4-27", 11)]
    public void EachBuild_PrintsTheMeasuredCount(string build, int printed)
    {
        ArgumentNullException.ThrowIfNull(build);
        var talk = Conversations(Load(build));
        var withField = talk.Count(static record => record.Fields.ContainsKey("NotReached"));
        TestContext.Current.TestOutputHelper?.WriteLine(build + ": OPCV " + talk.Count + ", with NotReached " + withField);

        Assert.Equal(printed, withField);
    }

    /// <summary>
    ///     Every record with NotReached, by EditorID, holds exactly the measured text (G 165 to 172, G 175 to 185), and
    ///     quotes rule 12 with its build's mark (both readers in 2007-1-31, one reader in 2007-4-27). Over the records the
    ///     texts name 15 and 18 States, one of them a repeated number (HU1_SQ2_Viska's second State numbered 0), and one
    ///     record whose start names no State (Zurul_Intro; G 142 and 144). Catches a repeated number left out, a start of
    ///     255 read as a State, a census of numbers instead of States, the wrong mark.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="mark">The rule 12 mark of that build's program.</param>
    [Theory]
    [InlineData("2007-1-31", "read by both readers")]
    [InlineData("2007-4-27", "read by one reader")]
    public void EachRecord_HoldsTheMeasuredText(string build, string mark)
    {
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(mark);
        var expected = build == OblivionPspTalkRules.January31Label ? January31 : April27;
        var printed = Conversations(Load(build)).Where(static record => record.Fields.ContainsKey("NotReached"))
            .ToList();
        var actual = printed.Select(static record => record.EditorId + "|" + Field(record, "NotReached")).ToList();
        foreach (var line in actual)
        {
            TestContext.Current.TestOutputHelper?.WriteLine(line);
        }

        Assert.Equal(expected.Order(StringComparer.Ordinal), actual.Order(StringComparer.Ordinal));
        var prefix = "conversation rule 12 (" + mark + " in the " + build + " program; read for 2006-11-21, 2007-1-31 and 2007-4-27): ";
        Assert.All(printed, record => Assert.Contains(Field(record, "Rules").Split('\n'),
            line => line.StartsWith(prefix, StringComparison.Ordinal)));
    }

    /// <summary>The build's records, shared with the other retail classes, or a skip naming the build that is not staged.</summary>
    private static List<GenericEsmRecord> Load(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        return OblivionPspRetailRecords.Load(build);
    }

    private static List<GenericEsmRecord> Conversations(List<GenericEsmRecord> records)
    {
        return records.Where(static record => record.RecordType == OblivionPspRecordSource.ConversationRecordType)
            .ToList();
    }

    private static string Field(GenericEsmRecord record, string name)
    {
        Assert.True(record.Fields.ContainsKey(name), "The record " + record.EditorId + " has no field " + name + ".");
        return Assert.IsType<string>(record.Fields[name]);
    }
}
