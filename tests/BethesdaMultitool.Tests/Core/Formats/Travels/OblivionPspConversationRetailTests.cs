using System.Globalization;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the conversation reader on every <c>rwID_CONVERSATION</c> payload of the
///     five Oblivion PSP prototype builds that hold them, against the outputs of the layout study's script, which shares
///     no code with the reader: <c>TestOutput/mobile-20261111/PSP-CONV/checks/checks3-&lt;build&gt;.txt</c> (K3,
///     <c>psp_con_checks.py</c>), the dumps under <c>PSP-CONV/dumps/&lt;build&gt;/</c> and
///     <c>PSP-CONV/design/MEASURE-ANSWERS.md</c> (MA). Every count is of MODEL objects summed over every resource (places,
///     copies included), never of header bytes. Every test writes, per build, the family, the totals, every refusal and
///     every finding to the test output before it asserts, so a first run can be read whatever it shows.
/// </summary>
/// <remarks>Cost: one scan of each build's pack (39 to 216 MB), kept for the class's other cases.</remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspConversationRetailTests
{
    private const string NumberTwicePrefix = "A State number stored more than once";
    private const string Start255Prefix = "A stored start of 255";
    private const string Target255Prefix = "A choice target of 255";

    /// <summary>The H28 rule 5 note; its count in 2006-11-21 is open (DESIGN-R2 SR-1), so it is written out, never asserted.</summary>
    private const string IndexNumberPrefix = "A choice target whose State holds another number";

    private static readonly Dictionary<string, IReadOnlyList<ReadPayload>> Reads = new(StringComparer.Ordinal);
    private static readonly Lock ReadsLock = new();

    // dumps/2007-4-27/Quests-R13-rwID_CONVERSATION.txt line 51; LAYOUT.md 3.2.
    private static readonly byte[] DyingManStatus = [0x04, 0x14, 0x00, 0x50, 0x00];

    // LAYOUT.md 3.3: HU1_SQ1_CV1_Serullo, status at Quests R8 +0xB34.
    private static readonly byte[] SerulloStatus = [0x04, 0x14, 0x00, 0x00, 0x00];

    private static readonly byte[] Numbers0To3 = [0, 1, 2, 3];
    private static readonly byte[] DyingManNexts = [255, 1, 255, 3];
    private static readonly byte[] DyingManTargets = [1, 2, 3, 3];
    private static readonly byte?[] DyingManStateStatuses = [1, 0, 0, 0];
    private static readonly byte?[] DyingManChoiceStatuses = [1, 1, 1, 1];
    private static readonly uint[] DyingManWords = [1, 0, 0, 0];

    // K3 2007-4-27 line 86.
    private static readonly byte[] ViskaNumbers = [0, 1, 2, 3, 4, 5, 6, 0, 7];
    private static readonly int[] ViskaZeroes = [0, 7];

    // LAYOUT.md 3.4, the eight Choices of State 3 of D3_AC1_GK_Conv (Quests R50 +0x1F04, 80 bytes apart).
    private static readonly string[] GkChoiceNames =
    [
        "Demo3_AC1_GK_CH2", "Demo3_AC1_GK_CH3", "Demo3_AC1_GK_CH2", "Demo3_AC1_GK_CH3", "Demo3_AC1_GK_CH4",
        "Demo3_AC1_GK2_CH1", "Demo3_AC1_GK3_CH1", "Demo3_AC1_GK4_CH1"
    ];

    private static readonly uint[] GkChoiceKeys =
        [0x03944B19, 0x03944B1A, 0x03944B19, 0x03944B1A, 0x03944B1B, 0x72FEA7EA, 0x7310C06B, 0x7322D8EC];

    private static readonly string[] GkChoiceTags =
    [
        "CONV Demo3_GK_CH2", "CONV Demo3_GK_CH3", "CONV Demo3_CRYAKAT", "CONV Demo3_CRYAKAT", "CONV Demo3_GK_CH4",
        "CONV Demo3_GK2_CH1", "CONV Demo3_TW_CH6", "CONV Demo3_GK4_CH1"
    ];

    private static readonly string[] GkFiledTags =
    [
        "Demo3_GK_CH2", "Demo3_GK_CH3", "Demo3_CRYAKAT", "Demo3_CRYAKAT", "Demo3_GK_CH4", "Demo3_GK2_CH1",
        "Demo3_TW_CH6", "Demo3_GK4_CH1"
    ];

    private static readonly byte[] GkChoiceTargets = [0x04, 0x05, 0x10, 0x11, 0x06, 0x09, 0x0B, 0x0F];
    private static readonly byte?[] GkChoiceStatuses = [1, 1, 0, 0, 0, 0, 0, 0];
    private static readonly byte?[] GkChoiceElements = [0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10, 0x11, 0x12];

    /// <summary>
    ///     Per build: every conversation payload reads, in one family, with the study's record totals, no value finding,
    ///     and the content notes of C14T. Sources: the family C3T (K3 2006-11-21 line 29; 2007-1-11, 2007-1-31, 2007-2-1
    ///     line 58; 2007-4-27 line 56); the totals T (K3 2006-11-21 line 350; 2007-1-11 line 548; 2007-1-31 and 2007-2-1
    ///     line 540; 2007-4-27 line 561); the Actions: 12 and 37 inline (MA M5), 79 records (K3 2007-4-27 line 561);
    ///     the content notes C14T (K3 2006-11-21 line 47; 2007-1-11, 2007-1-31, 2007-2-1 line 87; 2007-4-27 line 85:
    ///     duplicateStateNumber, initialStateFF, choiceTargetFF). No refusal and no value finding: Inferred from the
    ///     study's S lines (0 desynchronised, 0 silently mis-valued; K3 2006-11-21 lines 77 and 78, 2007-4-27 lines 130 and
    ///     131 and the same lines 136 and 137 of the three others); the counts are the READER's own, quoted beside the
    ///     study's and never in their place. Catches a family by date, an array dropped, Lines of every Block not
    ///     gathered, inline Actions miscounted, an element count read from the wrong byte.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="family">The family of every resource.</param>
    /// <param name="conversations">Conversations.</param>
    /// <param name="states">States.</param>
    /// <param name="blocks">Blocks.</param>
    /// <param name="lines">Lines.</param>
    /// <param name="groups">Choice groups.</param>
    /// <param name="choices">Choices.</param>
    /// <param name="actions">Actions (inline in H28 and H1C, records in H24).</param>
    /// <param name="elements">The sum of the element counts.</param>
    /// <param name="numberTwice">Content notes: a State number stored more than once.</param>
    /// <param name="start255">Content notes: a stored start of 255.</param>
    /// <param name="target255">Content notes: a Choice target of 255.</param>
    [Theory]
    [InlineData("2006-11-21", "H28", 100, 212, 0, 381, 93, 170, 12, 0, 0, 0, 0)]
    [InlineData("2007-1-11", "H1C", 95, 236, 0, 400, 76, 177, 37, 984, 1, 2, 1)]
    [InlineData("2007-1-31", "H1C", 95, 236, 0, 400, 76, 177, 37, 984, 1, 2, 1)]
    [InlineData("2007-2-1", "H1C", 95, 236, 0, 400, 76, 177, 37, 984, 1, 2, 1)]
    [InlineData("2007-4-27", "H24", 91, 275, 261, 448, 84, 215, 79, 1374, 1, 2, 1)]
    public void EveryBuild_ReadsEveryConversationResource_WithTheStudysTotals(string build, string family,
        int conversations, int states, int blocks, int lines, int groups, int choices, int actions, int elements,
        int numberTwice, int start255, int target255)
    {
        var read = ReadBuild(build);
        var resources = Resources(read);
        var all = AllConversations(resources).ToArray();
        var allStates = all.SelectMany(static conversation => conversation.States).ToArray();
        var allChoices = allStates.SelectMany(static state => state.Groups).SelectMany(static group => group.Choices)
            .ToArray();
        var allLines = allStates.SelectMany(static state => state.Lines).ToArray();
        var allActions = allLines.SelectMany(static line => line.Actions)
            .Concat(allChoices.SelectMany(static choice => choice.Actions)).ToArray();
        var findings = resources.SelectMany(static resource => resource.Findings).ToArray();

        Assert.All(read, static payload => Assert.True(payload.Resource is not null,
            payload.Payload.MemberName + " R" + payload.Payload.ResourceOrdinal.ToString(CultureInfo.InvariantCulture)
            + ": " + payload.Error));
        Assert.All(resources, resource => Assert.Equal(family, resource.Family.ToString()));
        Assert.Equal(conversations, all.Length);
        Assert.Equal(states, allStates.Length);
        Assert.Equal(blocks, allStates.Sum(static state => state.Blocks.Count));
        Assert.Equal(lines, allLines.Length);
        Assert.Equal(groups, allStates.Sum(static state => state.Groups.Count));
        Assert.Equal(choices, allChoices.Length);
        Assert.Equal(actions, allActions.Length);
        Assert.All(allActions, action => Assert.Equal(family != "H24", action.Inline));
        Assert.Equal(elements, all.Sum(static conversation => conversation.ElementCount ?? 0));
        Assert.DoesNotContain(findings, static finding => finding.Class == OblivionPspFindingClass.ValueFinding);
        Assert.Equal(numberTwice, CountNotes(findings, NumberTwicePrefix));
        Assert.Equal(start255, CountNotes(findings, Start255Prefix));
        Assert.Equal(target255, CountNotes(findings, Target255Prefix));
    }

    /// <summary>
    ///     The State word (H28 and H1C +0x0C, H24 +0x10) is 1 on 100 of 212 States (K3 2006-11-21 line 97), 93 of 236
    ///     (K3 2007-1-31 and 2007-2-1 line 156) and 90 of 275 (K3 2007-4-27 line 140). 2007-1-11 is not asserted (the
    ///     design's table leaves its cell empty). Catches the word read at another offset.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="ones">States whose word is 1.</param>
    /// <param name="total">States.</param>
    [Theory]
    [InlineData("2006-11-21", 100, 212)]
    [InlineData("2007-1-31", 93, 236)]
    [InlineData("2007-2-1", 93, 236)]
    [InlineData("2007-4-27", 90, 275)]
    public void StateWord_IsOneWhereTheCensusCountsIt(string build, int ones, int total)
    {
        var states = AllConversations(Resources(ReadBuild(build))).SelectMany(static conversation => conversation.States)
            .ToArray();

        Assert.Equal(total, states.Length);
        Assert.Equal(ones, states.Count(static state => state.StoredWord == 1));
        Assert.Equal(total - ones, states.Count(static state => state.StoredWord == 0));
    }

    /// <summary>
    ///     The stored start histogram (Conversation +0x28 over every conversation place): K3 2006-11-21 line 92, 2007-1-31
    ///     and 2007-2-1 line 151, 2007-4-27 line 134 (2007-1-11 not asserted: an empty cell of the design's table).
    ///     Catches +0x28 read as +0x29 (the State count) and a 255 replaced by 0.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="histogram">Value:count pairs in ascending value.</param>
    [Theory]
    [InlineData("2006-11-21", "0:98 10:1 12:1")]
    [InlineData("2007-1-31", "0:84 1:6 3:1 10:1 12:1 255:2")]
    [InlineData("2007-2-1", "0:84 1:6 3:1 10:1 12:1 255:2")]
    [InlineData("2007-4-27", "0:79 1:7 3:1 10:1 12:1 255:2")]
    public void StoredStart_HasTheCensusHistogram(string build, string histogram)
    {
        var starts = AllConversations(Resources(ReadBuild(build)))
            .GroupBy(static conversation => conversation.StoredStart)
            .OrderBy(static group => group.Key)
            .Select(static group => string.Create(CultureInfo.InvariantCulture, $"{group.Key}:{group.Count()}"));

        Assert.Equal(histogram, string.Join(" ", starts));
    }

    /// <summary>
    ///     2007-4-27 Choice status by tag (K3 2007-4-27 line 132): untagged with 1 x 187, tagged with 0 x 21, tagged with 1
    ///     x 7. Catches the status packing reversed and the tag read at another offset.
    /// </summary>
    [Fact]
    public void H24_ChoiceStatus_ByTag()
    {
        var choices = AllChoices("2007-4-27");

        Assert.Equal(215, choices.Length);
        Assert.Equal(187, choices.Count(static choice => choice.Tag is { Length: 0 } && choice.Status == 1));
        Assert.Equal(21, choices.Count(static choice => choice.Tag is { Length: > 0 } && choice.Status == 0));
        Assert.Equal(7, choices.Count(static choice => choice.Tag is { Length: > 0 } && choice.Status == 1));
    }

    /// <summary>The H1C Choice status is 0 on all 177 Choices (K3 2007-1-31 and 2007-2-1 line 163; 2007-1-11 not asserted).</summary>
    /// <param name="build">The build's date.</param>
    [Theory]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    public void H1C_ChoiceStatus_IsZero(string build)
    {
        var choices = AllChoices(build);

        Assert.Equal(177, choices.Length);
        Assert.All(choices, static choice => Assert.Equal((byte?)0, choice.Status));
    }

    /// <summary>
    ///     DyingMan in 2007-4-27 Quests R13 (dump lines 7 to 51; LAYOUT.md 3.2): hash 0x20B143F7, start 0, numbers 0 to 3,
    ///     next 255, 1, 255, 3, Choice targets 1, 2, 3, 3, 0x13 elements, status <c>04 14 00 50 00</c> (the State bits 1, 0,
    ///     0, 0, every Choice 1), State words 1, 0, 0, 0. Catches number and next swapped (the totals stay the same), the
    ///     status packing reversed.
    /// </summary>
    [Fact]
    public void DyingMan_2007_4_27_QuestsR13()
    {
        var conversation = Assert.Single(At("2007-4-27", "Quests", 13).Conversations);

        Assert.Equal("DyingMan", conversation.Name);
        Assert.Equal(0x20B143F7u, conversation.StoredHash);
        Assert.Equal(0, conversation.StoredStart);
        Assert.Equal((byte?)0x13, conversation.ElementCount);
        Assert.Equal(DyingManStatus, conversation.StatusBytes?.ToArray());
        Assert.Equal(Numbers0To3, conversation.States.Select(static state => state.Number));
        Assert.Equal(DyingManNexts, conversation.States.Select(static state => state.Next));
        Assert.Equal(DyingManWords, conversation.States.Select(static state => state.StoredWord));
        Assert.Equal(DyingManStateStatuses, conversation.States.Select(static state => state.Status));
        var choices = conversation.States.SelectMany(static state => state.Groups)
            .SelectMany(static group => group.Choices).ToArray();
        Assert.Equal(DyingManTargets, choices.Select(static choice => choice.Target));
        Assert.Equal(DyingManChoiceStatuses, choices.Select(static choice => choice.Status));
    }

    /// <summary>
    ///     HU1_SQ2_Viska in 2007-4-27 Quests R9 (K3 2007-4-27 lines 86 and 87): numbers 0, 1, 2, 3, 4, 5, 6, 0, 7; number
    ///     0 names indexes 0 and 7 and is used at index 0; number 7 is index 8; the Choice HU1_SQ2_CV2_Viska_C0_S1_C1 has
    ///     target 255. Catches a lookup by index (it passes DyingMan, whose numbers are its indexes).
    /// </summary>
    [Fact]
    public void HuSq2Viska_2007_4_27_QuestsR9()
    {
        var conversation = Named(At("2007-4-27", "Quests", 9), "HU1_SQ2_Viska");

        Assert.Equal(ViskaNumbers, conversation.States.Select(static state => state.Number));
        Assert.Equal(ViskaZeroes, conversation.StateIndexesWithNumber(0));
        Assert.Equal(0, conversation.FirstStateIndexWithNumber(0));
        Assert.Equal(8, conversation.FirstStateIndexWithNumber(7));
        var choice = Assert.Single(conversation.States.SelectMany(static state => state.Groups)
            .SelectMany(static group => group.Choices),
            static choice => string.Equals(choice.IdName, "HU1_SQ2_CV2_Viska_C0_S1_C1", StringComparison.Ordinal));
        Assert.Equal(255, choice.Target);
    }

    /// <summary>Zurul_Intro stores 255 at +0x28 in 2007-4-27 Quests R32 and R33 (K3 2007-4-27 lines 88 and 89); 255 names no State.</summary>
    /// <param name="ordinal">The resource ordinal in Quests.</param>
    [Theory]
    [InlineData(32)]
    [InlineData(33)]
    public void ZurulIntro_2007_4_27_StoresTheStart255(int ordinal)
    {
        var conversation = Named(At("2007-4-27", "Quests", ordinal), "Zurul_Intro");

        Assert.Equal(255, conversation.StoredStart);
        Assert.Equal(-1, conversation.FirstStateIndexWithNumber(conversation.StoredStart));
    }

    /// <summary>
    ///     HU1_SQ1_CV1_Serullo, conversation 6 of 2007-4-27 Quests R8 (LAYOUT.md 3.3): hash 0x1D4A2990, start 0, 4 States,
    ///     0x12 elements, status <c>04 14 00 00 00</c>; the last Line of State 1 holds the one Action HU1_SQ1_Start and the
    ///     target 3. Catches the H24 Line target read from the Action count and an Action taken from another run.
    /// </summary>
    [Fact]
    public void Serullo_2007_4_27_QuestsR8()
    {
        var resource = At("2007-4-27", "Quests", 8);
        var conversation = resource.Conversations[6];

        Assert.Equal("HU1_SQ1_CV1_Serullo", conversation.Name);
        Assert.Equal(0x1D4A2990u, conversation.StoredHash);
        Assert.Equal(0, conversation.StoredStart);
        Assert.Equal(4, conversation.StateCount);
        Assert.Equal((byte?)0x12, conversation.ElementCount);
        Assert.Equal(SerulloStatus, conversation.StatusBytes?.ToArray());
        var state = conversation.States[conversation.FirstStateIndexWithNumber(1)];
        var last = state.Lines[^1];
        Assert.Equal((byte?)3, last.Target);
        Assert.Equal("HU1_SQ1_Start", Assert.Single(last.Actions).Text);
        Assert.Equal(conversation.FirstStateIndexWithNumber(3), resource.StateUsedByLine(conversation, last));
    }

    /// <summary>
    ///     2007-4-27 Quests R50 (LAYOUT.md 1.5 and 3.4): 36 Action records, the largest Action count of a Line 7, held by
    ///     two Lines (V line of K3 2007-4-27 143: 7 x 2 over the build); D3_AC1_GK_Conv's eight Choices of State 3 with
    ///     their keys, tags, filed texts, targets, statuses and elements. Catches tags read at another offset, the
    ///     filed text keeping the CONV word, statuses by another packing.
    /// </summary>
    [Fact]
    public void D3Ac1GkConv_2007_4_27_QuestsR50()
    {
        var resource = At("2007-4-27", "Quests", 50);
        var lines = resource.Conversations.SelectMany(static conversation => conversation.States)
            .SelectMany(static state => state.Lines).ToArray();
        var conversation = resource.Conversations[0];

        Assert.Equal(36, lines.Sum(static line => line.Actions.Count)
            + resource.Conversations.SelectMany(static c => c.States).SelectMany(static state => state.Groups)
                .SelectMany(static group => group.Choices).Sum(static choice => choice.Actions.Count));
        Assert.Equal(7, lines.Max(static line => line.Actions.Count));
        Assert.Equal(2, lines.Count(static line => line.Actions.Count == 7));
        Assert.Equal("D3_AC1_GK_Conv", conversation.Name);
        Assert.Equal(0x2A12F911u, conversation.StoredHash);
        Assert.Equal(15, conversation.StateCount);
        Assert.Equal((byte?)0x43, conversation.ElementCount);
        var choices = Assert.Single(conversation.States[conversation.FirstStateIndexWithNumber(3)].Groups).Choices;
        Assert.Equal(GkChoiceNames, choices.Select(static choice => choice.IdName));
        Assert.Equal(GkChoiceKeys, choices.Select(static choice => choice.Key));
        Assert.Equal(GkChoiceTags, choices.Select(static choice => choice.Tag));
        Assert.Equal(GkFiledTags, choices.Select(static choice => choice.FiledTag));
        Assert.Equal(GkChoiceTargets, choices.Select(static choice => choice.Target));
        Assert.Equal(GkChoiceStatuses, choices.Select(static choice => choice.Status));
        Assert.Equal(GkChoiceElements, choices.Select(static choice => choice.ElementNumber));
    }

    /// <summary>
    ///     DyingMan in 2006-11-21 RhaltaOb_4 R1 (LAYOUT.md 11.2; dump lines 4 to 97): H28, the same numbers, nexts and
    ///     targets as 2007-4-27, State words 1, 0, 0, 0, the word at +0x90 1 on every Choice, no element numbers. Catches
    ///     the H28 number and next read at the H1C offsets.
    /// </summary>
    [Fact]
    public void DyingMan_2006_11_21_RhaltaOb4R1()
    {
        var resource = At("2006-11-21", "RhaltaOb_4", 1);
        var conversation = Assert.Single(resource.Conversations);

        Assert.Equal(OblivionPspConversationFamily.H28, resource.Family);
        Assert.Equal("DyingMan", conversation.Name);
        Assert.Equal(0x20B143F7u, conversation.StoredHash);
        Assert.Null(conversation.ElementCount);
        Assert.Equal(Numbers0To3, conversation.States.Select(static state => state.Number));
        Assert.Equal(DyingManNexts, conversation.States.Select(static state => state.Next));
        Assert.Equal(DyingManWords, conversation.States.Select(static state => state.StoredWord));
        var choices = conversation.States.SelectMany(static state => state.Groups)
            .SelectMany(static group => group.Choices).ToArray();
        Assert.Equal(DyingManTargets, choices.Select(static choice => choice.Target));
        Assert.All(choices, static choice => Assert.Equal((uint?)1, choice.WordAt90));
        Assert.All(choices, choice => Assert.Equal(choice.Target, resource.StateUsedByChoice(conversation, choice)));
    }

    /// <summary>
    ///     RO5_q1 in 2006-11-21 RhaltaOb_5 R2 (LAYOUT.md 11.2; K3 2006-11-21 lines 19 and 211): one State, ten Lines, the
    ///     inline action <c>EndConv_1</c> on its last Line and on no other. Catches an inline Action made from an empty
    ///     text, or the text read from +0x68.
    /// </summary>
    [Fact]
    public void Ro5Q1_2006_11_21_RhaltaOb5R2()
    {
        var conversation = Named(At("2006-11-21", "RhaltaOb_5", 2), "RO5_q1");

        var state = Assert.Single(conversation.States);
        Assert.Equal(10, state.Lines.Count);
        var action = Assert.Single(state.Lines[^1].Actions);
        Assert.Equal(("EndConv_1", true), (action.Text, action.Inline));
        Assert.All(state.Lines.Take(9), static line => Assert.Empty(line.Actions));
    }

    /// <summary>
    ///     Q2_TALK1's first content stores the start 10 in every build (K3 2006-11-21 line 199, rhalta_1 R4; 2007-1-11,
    ///     2007-1-31, 2007-2-1 line 175, Quests R7; 2007-4-27 line 236, Quests R27). Catches +0x28 read from another byte
    ///     on a value that is no index.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="member">The member.</param>
    /// <param name="ordinal">The resource ordinal.</param>
    [Theory]
    [InlineData("2006-11-21", "rhalta_1", 4)]
    [InlineData("2007-1-11", "Quests", 7)]
    [InlineData("2007-1-31", "Quests", 7)]
    [InlineData("2007-2-1", "Quests", 7)]
    [InlineData("2007-4-27", "Quests", 27)]
    public void Q2Talk1_StoresTheStart10(string build, string member, int ordinal)
    {
        Assert.Equal(10, Named(At(build, member, ordinal), "Q2_TALK1").StoredStart);
    }

    private static int CountNotes(IEnumerable<OblivionPspFinding> findings, string prefix)
    {
        return findings.Count(finding => finding.Class == OblivionPspFindingClass.ContentNote
            && finding.Text.StartsWith(prefix, StringComparison.Ordinal));
    }

    private static OblivionPspConversationResource[] Resources(IReadOnlyList<ReadPayload> read)
    {
        return read.Where(static payload => payload.Resource is not null).Select(static payload => payload.Resource!)
            .ToArray();
    }

    private static IEnumerable<OblivionPspConversation> AllConversations(
        IEnumerable<OblivionPspConversationResource> resources)
    {
        return resources.SelectMany(static resource => resource.Conversations);
    }

    private static OblivionPspConversationChoice[] AllChoices(string build)
    {
        return AllConversations(Resources(ReadBuild(build))).SelectMany(static conversation => conversation.States)
            .SelectMany(static state => state.Groups).SelectMany(static group => group.Choices).ToArray();
    }

    /// <summary>The resource at a place, read; a refusal fails with its reason.</summary>
    private static OblivionPspConversationResource At(string build, string member, int ordinal)
    {
        var payload = Assert.Single(ReadBuild(build), payload =>
            string.Equals(payload.Payload.MemberName, member, StringComparison.Ordinal)
            && payload.Payload.ResourceOrdinal == ordinal);
        if (payload.Resource is null)
        {
            Assert.Fail(build + " " + member + " R" + ordinal.ToString(CultureInfo.InvariantCulture) + " was refused: "
                + payload.Error);
        }

        return payload.Resource;
    }

    private static OblivionPspConversation Named(OblivionPspConversationResource resource, string name)
    {
        return Assert.Single(resource.Conversations,
            conversation => string.Equals(conversation.Name, name, StringComparison.Ordinal));
    }

    /// <summary>
    ///     The build's conversation payloads, each read, kept for the class's other cases; the report is written to the
    ///     test output on every call. A skip names the build that is not staged.
    /// </summary>
    private static IReadOnlyList<ReadPayload> ReadBuild(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(build);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + build));
        IReadOnlyList<ReadPayload> read;
        lock (ReadsLock)
        {
            if (!Reads.TryGetValue(build, out var kept))
            {
                using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, root);
                Assert.NotNull(pack);
                var set = OblivionPspBlockResourceScan.Scan(pack, TestContext.Current.CancellationToken);
                var list = new List<ReadPayload>();
                foreach (var payload in set.Of(OblivionPspBlockResourceScan.ConversationType))
                {
                    var resource = OblivionPspConversationReader.TryRead(payload.Payload, out var error);
                    list.Add(new ReadPayload(payload, resource, error));
                }

                kept = list.AsReadOnly();
                Reads[build] = kept;
            }

            read = kept;
        }

        Report(build, read);
        return read;
    }

    /// <summary>Writes the build's families, totals, refusals and findings to the test output.</summary>
    private static void Report(string build, IReadOnlyList<ReadPayload> read)
    {
        var output = TestContext.Current.TestOutputHelper;
        if (output is null)
        {
            return;
        }

        var resources = Resources(read);
        var conversations = AllConversations(resources).ToArray();
        var states = conversations.SelectMany(static conversation => conversation.States).ToArray();
        var groups = states.SelectMany(static state => state.Groups).ToArray();
        var lines = states.SelectMany(static state => state.Lines).ToArray();
        var choices = groups.SelectMany(static group => group.Choices).ToArray();
        var actions = lines.Sum(static line => line.Actions.Count) + choices.Sum(static choice => choice.Actions.Count);
        var families = string.Join(", ", resources.Select(static resource => resource.Family.ToString()).Distinct());
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{build}: {read.Count} conversation payloads, {resources.Length} read; families {families}"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{build}: conversations {conversations.Length}, states {states.Length}, blocks {states.Sum(static state => state.Blocks.Count)}, lines {lines.Length}, groups {groups.Length}, choices {choices.Length}, actions {actions}, elements {conversations.Sum(static conversation => conversation.ElementCount ?? 0)}"));
        var findings = resources.SelectMany(static resource => resource.Findings).ToArray();
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{build}: value findings {findings.Count(static finding => finding.Class == OblivionPspFindingClass.ValueFinding)}, content notes {findings.Count(static finding => finding.Class == OblivionPspFindingClass.ContentNote)} (stored more than once {CountNotes(findings, NumberTwicePrefix)}, start 255 {CountNotes(findings, Start255Prefix)}, choice target 255 {CountNotes(findings, Target255Prefix)}, index whose State holds another number {CountNotes(findings, IndexNumberPrefix)})"));
        foreach (var payload in read)
        {
            var place = string.Create(CultureInfo.InvariantCulture,
                $"{build} {payload.Payload.MemberName} R{payload.Payload.ResourceOrdinal}");
            if (payload.Resource is null)
            {
                output.WriteLine(place + " refused: " + payload.Error);
                continue;
            }

            foreach (var finding in payload.Resource.Findings)
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{place} {finding.Class} {finding.Check} at 0x{finding.BlockOffset:X}: {finding.Text}"));
            }
        }
    }

    /// <summary>One conversation payload of the scan and what the reader made of it.</summary>
    /// <param name="Payload">The scanned payload.</param>
    /// <param name="Resource">The resource, or null when refused.</param>
    /// <param name="Error">The refusal, or null.</param>
    private sealed record ReadPayload(
        OblivionPspBlockPayload Payload,
        OblivionPspConversationResource? Resource,
        string? Error);
}
