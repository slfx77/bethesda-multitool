using System.Globalization;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the conversation and quest sets (<see cref="OblivionPspTalkResources" />)
///     on the five Oblivion PSP prototype builds that hold conversation and quest resources, against the outputs of the
///     layout study's census script, which shares no code with the product:
///     <c>TestOutput/mobile-20261111/PSP-CONV/checks/checks3-&lt;build&gt;.txt</c> (K3, <c>psp_con_checks.py</c>) and the dump
///     <c>PSP-CONV/dumps/2007-4-27/Quests-R13-rwID_CONVERSATION.txt</c>. Units: places are conversations or quests over
///     every resource read (copies included); entries are classes of name and content; key and text counts are
///     occurrences over places unless a pin says distinct. Every test writes, per build, the counts, the refusals and the
///     scan's notes to the test output before it asserts.
/// </summary>
/// <remarks>Cost: one scan and one string database load of each build's pack (39 to 216 MB), kept for the class's other cases.</remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspConversationSetRetailTests
{
    private const string UnitedStates = "English__United_States_.sdb";

    private static readonly Dictionary<string, OblivionPspTalkResources> Loads = new(StringComparer.Ordinal);
    private static readonly Lock LoadsLock = new();

    /// <summary>The census's CONV command pattern (psp_con_checks.py line 44: <c>^(CONV .+) (ON|OFF)$</c>).</summary>
    private static readonly Regex CensusConvCommand =
        new("^(CONV .+) (ON|OFF)$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>
    ///     The entries are the census's classes of name and content, and the places and names its totals (M1 lines: K3
    ///     2006-11-21 lines 353 and 354; 2007-1-11 lines 551 and 552; 2007-1-31 and 2007-2-1 lines 543 and 544; 2007-4-27
    ///     lines 565 and 566); every resource reads (the resource counts: K3 line 1 of each build). The wrong readings and
    ///     their controls: no merge gives the place counts (100, 95, 95, 95, 91 conversations; 7, 19, 19, 19, 22 quests),
    ///     a merge by name alone the name counts (60, 77, 77, 77, 84): the two differ from the classes in the four later
    ///     builds only. In 2006-11-21, and for every build's quests, names and classes are equal, so the synthetic tests
    ///     (two contents of one name) are the control there.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="conversationResources">The rwID_CONVERSATION payloads.</param>
    /// <param name="conversationPlaces">Conversations read, over every place.</param>
    /// <param name="conversationNames">Distinct conversation names.</param>
    /// <param name="conversationEntries">Conversation entries (classes).</param>
    /// <param name="namesInMoreThanOnePlace">Conversation names stored in more than one place.</param>
    /// <param name="namesWithMoreThanOneContent">Conversation names with more than one content.</param>
    /// <param name="questResources">The rwID_QUESTS payloads.</param>
    /// <param name="questPlaces">Quests read, over every place.</param>
    /// <param name="questNames">Distinct quest names.</param>
    /// <param name="questEntries">Quest entries (classes).</param>
    [Theory]
    [InlineData("2006-11-21", 18, 100, 60, 60, 24, 0, 5, 7, 6, 6)]
    [InlineData("2007-1-11", 35, 95, 77, 80, 16, 3, 17, 19, 18, 18)]
    [InlineData("2007-1-31", 35, 95, 77, 80, 16, 3, 17, 19, 18, 18)]
    [InlineData("2007-2-1", 35, 95, 77, 80, 16, 3, 17, 19, 18, 18)]
    [InlineData("2007-4-27", 30, 91, 84, 87, 6, 3, 20, 22, 22, 22)]
    public void Entries_AreTheCensusClasses(string build, int conversationResources, int conversationPlaces,
        int conversationNames, int conversationEntries, int namesInMoreThanOnePlace, int namesWithMoreThanOneContent,
        int questResources, int questPlaces, int questNames, int questEntries)
    {
        var talk = Load(build);
        var conversations = talk.Conversations;
        var quests = talk.Quests;

        Assert.Empty(conversations.Refusals);
        Assert.Empty(quests.Refusals);
        Assert.Equal(conversationResources, conversations.Resources.Count);
        Assert.Equal(questResources, quests.Resources.Count);
        Assert.Equal(conversationPlaces, conversations.PlaceCount);
        Assert.Equal(conversationPlaces, conversations.Entries.Sum(static entry => entry.Places.Count));
        Assert.Equal(conversationNames,
            conversations.Entries.Select(static entry => entry.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(conversationEntries, conversations.Entries.Count);
        Assert.Equal(namesInMoreThanOnePlace, conversations.Entries.GroupBy(static entry => entry.Name, StringComparer.Ordinal)
            .Count(static name => name.Sum(static entry => entry.Places.Count) > 1));
        Assert.Equal(namesWithMoreThanOneContent, conversations.Entries.Count(static entry => entry.Variant == 2));
        Assert.Equal(questPlaces, quests.PlaceCount);
        Assert.Equal(questPlaces, quests.Entries.Sum(static entry => entry.Places.Count));
        Assert.Equal(questNames,
            quests.Entries.Select(static entry => entry.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(questEntries, quests.Entries.Count);
    }

    /// <summary>
    ///     The three names stored with two contents, their variants numbered by position in the pack, with every place of
    ///     each (M1N lines: K3 2007-1-11 lines 555 to 557; 2007-1-31 and 2007-2-1 lines 547 to 549; 2007-4-27 lines 567 to
    ///     569). Catches a variant order by name, size or content (the first content is not the smaller one in every
    ///     case), and places grouped by name alone.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="name">The conversation name.</param>
    /// <param name="first">The places of variant 1, in the census's form.</param>
    /// <param name="second">The places of variant 2.</param>
    [Theory]
    [InlineData("2007-1-11", "Opening_Scene", "Quests/R15[1]; Quests/R16[1]", "Quests/R17[0]")]
    [InlineData("2007-1-11", "Q2_TALK1", "Quests/R7[2]", "Quests/R20[0]")]
    [InlineData("2007-1-11", "Q3_TALK1", "Quests/R7[3]", "Quests/R20[1]")]
    [InlineData("2007-1-31", "Opening_Scene", "Quests/R15[1]; Quests/R16[1]", "Quests/R17[0]")]
    [InlineData("2007-1-31", "Q2_TALK1", "Quests/R7[2]", "Quests/R20[0]")]
    [InlineData("2007-1-31", "Q3_TALK1", "Quests/R7[3]", "Quests/R20[1]")]
    [InlineData("2007-2-1", "Opening_Scene", "Quests/R15[1]; Quests/R16[1]", "Quests/R17[0]")]
    [InlineData("2007-2-1", "Q2_TALK1", "Quests/R7[2]", "Quests/R20[0]")]
    [InlineData("2007-2-1", "Q3_TALK1", "Quests/R7[3]", "Quests/R20[1]")]
    [InlineData("2007-4-27", "Opening_Scene", "Quests/R32[1]; Quests/R33[1]", "Quests/R34[0]")]
    [InlineData("2007-4-27", "Q2_TALK1", "Quests/R27[2]", "Quests/R29[0]")]
    [InlineData("2007-4-27", "Q3_TALK1", "Quests/R27[3]", "Quests/R29[1]")]
    public void Variants_AreNumberedByPackPosition(string build, string name, string first, string second)
    {
        var variants = Load(build).Conversations.VariantsOf(name);

        Assert.Equal(2, variants.Count);
        Assert.Equal((1, 2), (variants[0].Variant, variants[0].VariantCount));
        Assert.Equal((2, 2), (variants[1].Variant, variants[1].VariantCount));
        Assert.Equal(first, Labels(variants[0].Places));
        Assert.Equal(second, Labels(variants[1].Places));
    }

    /// <summary>
    ///     Copies of one content in several members are one entry with every place, in pack order (M1N lines: K3 2006-11-21
    ///     lines 372 and 379; 2007-1-11 lines 553 and 569; 2007-1-31 and 2007-2-1 lines 545 and 561; 2007-4-27 line 572).
    ///     Catches a key that holds a resource-relative value (the copies sit at other indexes and offsets) and no merge.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="kind">conversation or quest.</param>
    /// <param name="name">The name.</param>
    /// <param name="places">Its places, in the census's form.</param>
    [Theory]
    [InlineData("2006-11-21", "conversation", "Hub4_Viska_1", "Hub_4/R2[0]; Hub_7/R1[0]; Hub_8/R1[0]")]
    [InlineData("2006-11-21", "quest", "QUEST1", "GlobalStream/R4[0]; Quests/R1[0]")]
    [InlineData("2007-1-11", "conversation", "DyingMan", "Quests/R13[0]; RhaltaOb_4/R1[0]; RhaltaOb_4_Demo/R1[0]")]
    [InlineData("2007-1-11", "quest", "QUEST1", "GlobalStream/R5[0]; Quests/R1[0]")]
    [InlineData("2007-1-31", "conversation", "DyingMan", "Quests/R13[0]; RhaltaOb_4/R1[0]; RhaltaOb_4_Demo/R1[0]")]
    [InlineData("2007-1-31", "quest", "QUEST1", "GlobalStream/R5[0]; Quests/R1[0]")]
    [InlineData("2007-2-1", "conversation", "DyingMan", "Quests/R13[0]; RhaltaOb_4/R1[0]; RhaltaOb_4_Demo/R1[0]")]
    [InlineData("2007-2-1", "quest", "QUEST1", "GlobalStream/R5[0]; Quests/R1[0]")]
    [InlineData("2007-4-27", "conversation", "Zurul_Intro", "Quests/R32[0]; Quests/R33[0]")]
    public void Copies_AreOneEntryWithEveryPlace(string build, string kind, string name, string places)
    {
        var talk = Load(build);
        if (string.Equals(kind, "quest", StringComparison.Ordinal))
        {
            var quest = Assert.Single(talk.Quests.VariantsOf(name));
            Assert.Equal(1, quest.VariantCount);
            Assert.Equal(places, Labels(quest.Places));
        }
        else
        {
            var conversation = Assert.Single(talk.Conversations.VariantsOf(name));
            Assert.Equal(1, conversation.VariantCount);
            Assert.Equal(places, Labels(conversation.Places));
        }
    }

    /// <summary>
    ///     The text keys, over every place, looked up in the read United States database (C13T: K3 2006-11-21 line 45;
    ///     2007-1-11, 2007-1-31 and 2007-2-1 line 85; 2007-4-27 line 83): every Line and Choice key of every conversation
    ///     read, every quest's title and description key whose hash is not 0, every Stage key (the census's own list,
    ///     psp_con_checks.py lines 1217 to 1235). Catches a lookup by another key (the id name refolded, the key masked) or
    ///     in no database, and keys of refused or skipped resources.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="keysChecked">Key occurrences.</param>
    /// <param name="present">Occurrences the database holds.</param>
    /// <param name="absent">Occurrences it does not hold.</param>
    /// <param name="distinctAbsent">Distinct keys it does not hold.</param>
    [Theory]
    [InlineData("2006-11-21", 579, 578, 1, 1)]
    [InlineData("2007-1-11", 660, 613, 47, 19)]
    [InlineData("2007-1-31", 660, 613, 47, 19)]
    [InlineData("2007-2-1", 660, 613, 47, 19)]
    [InlineData("2007-4-27", 760, 715, 45, 17)]
    public void Keys_AreLookedUpInTheReadDatabase(string build, int keysChecked, int present, int absent,
        int distinctAbsent)
    {
        var talk = Load(build);
        var keys = TextKeys(talk);
        var states = keys.Select(key => talk.Texts.Find(key).State).ToArray();

        Assert.Equal(UnitedStates, talk.Texts.Database?.Name);
        Assert.Equal(keysChecked, keys.Length);
        Assert.Equal(present, states.Count(static state => state == OblivionPspTextState.Present));
        Assert.Equal(absent, states.Count(static state => state == OblivionPspTextState.Absent));
        Assert.Equal(distinctAbsent,
            keys.Where(key => talk.Texts.Find(key).State == OblivionPspTextState.Absent).Distinct().Count());
    }

    /// <summary>
    ///     Named keys of 2007-4-27: DyingMan's third Line (State 2) holds the key 0x577DCD96, present with its whole text
    ///     (dump Quests-R13 line 73, a text shorter than the dump's 90-character cut); the Line key 0x4A153E75
    ///     (Text_1_1_1, Quests R32, K3 2007-4-27 line 74) and the title key 0x283EC944 (RO1_PQ2_TEST_TITLE, Quests R20, line
    ///     71) are absent. Catches a lookup that answers every key, or none.
    /// </summary>
    [Fact]
    public void NamedKeys_2007_4_27()
    {
        var talk = Load("2007-4-27");
        var dyingMan = Assert.Single(talk.Conversations.VariantsOf("DyingMan"));

        Assert.Equal(0x577DCD96u, dyingMan.Conversation.States[2].Lines[0].Key);
        Assert.Equal(new OblivionPspText(OblivionPspTextState.Present, 0x577DCD96,
            "Alone you say? What is your purpose here?"), talk.Texts.Find(0x577DCD96));

        var r32 = Assert.Single(talk.Conversations.Resources, static read =>
            string.Equals(read.Payload.MemberName, "Quests", StringComparison.Ordinal)
            && read.Payload.ResourceOrdinal == 32).Resource;
        Assert.Contains(r32.Conversations.SelectMany(static conversation => conversation.States)
                .SelectMany(static state => state.Lines),
            static line => string.Equals(line.IdName, "Text_1_1_1", StringComparison.Ordinal) && line.Key == 0x4A153E75);
        Assert.Equal(OblivionPspTextState.Absent, talk.Texts.Find(0x4A153E75).State);

        var r20 = Assert.Single(talk.Quests.Resources, static read =>
            string.Equals(read.Payload.MemberName, "Quests", StringComparison.Ordinal)
            && read.Payload.ResourceOrdinal == 20).Resource;
        var title = Assert.Single(r20.Quests,
            static quest => string.Equals(quest.Title.Name, "RO1_PQ2_TEST_TITLE", StringComparison.Ordinal)).Title;
        Assert.Equal(0x283EC944u, title.StoredHash);
        Assert.Equal(OblivionPspTextState.Absent, talk.Texts.FindHashed(title).State);
    }

    /// <summary>
    ///     The equal-text census (C18T: K3 2006-11-21 line 52; 2007-1-11, 2007-1-31 and 2007-2-1 line 107; 2007-4-27 line
    ///     106), counted from <see cref="OblivionPspTextLinks" /> by the census's definitions (psp_con_checks.py lines 1934
    ///     to 2027): DISTINCT Action texts and DISTINCT Choice tags; then OCCURRENCES over places: Action texts and goal
    ///     strings at +0x0C that match <c>^(CONV .+) (ON|OFF)$</c>, those whose first group is a stored Choice tag, goal
    ///     strings at +0x08, those with an equal Action text (<see cref="OblivionPspTextLinks.EqualTexts" />) or an equal
    ///     goal string at +0x0C, quest strings at +0xC8, those with an equal Action text. Catches untrimmed buffers (no
    ///     equal text at all), a prefix match (more), texts of one place only (fewer occurrences).
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="actionTexts">Distinct Action texts.</param>
    /// <param name="choiceTags">Distinct Choice tags.</param>
    /// <param name="convCommands">CONV ON or OFF commands.</param>
    /// <param name="convCommandsWithTaggedChoice">Those whose tag is stored on a Choice.</param>
    /// <param name="objectiveTriggers">Goal strings at +0x08.</param>
    /// <param name="objectiveTriggersWithSender">Those equal to an Action text or a goal string at +0x0C.</param>
    /// <param name="questStarts">Quest strings at +0xC8.</param>
    /// <param name="questStartsWithSender">Those equal to an Action text.</param>
    [Theory]
    [InlineData("2006-11-21", 12, 0, 0, 0, 23, 3, 5, 2)]
    [InlineData("2007-1-11", 29, 0, 0, 0, 56, 7, 17, 8)]
    [InlineData("2007-1-31", 29, 0, 0, 0, 56, 7, 17, 8)]
    [InlineData("2007-2-1", 29, 0, 0, 0, 56, 7, 17, 8)]
    [InlineData("2007-4-27", 66, 24, 29, 29, 63, 13, 21, 11)]
    public void EqualTexts_GiveTheCensusCounts(string build, int actionTexts, int choiceTags, int convCommands,
        int convCommandsWithTaggedChoice, int objectiveTriggers, int objectiveTriggersWithSender, int questStarts,
        int questStartsWithSender)
    {
        var links = Load(build).Links;
        var occurrences = links.Occurrences;
        var actions = Texts(occurrences, OblivionPspTextRole.Action);
        var tags = Texts(occurrences, OblivionPspTextRole.ChoiceTag);
        var sentWhenMet = Texts(occurrences, OblivionPspTextRole.ObjectiveAt0C);
        var commands = occurrences
            .Where(static occurrence => occurrence.Role is OblivionPspTextRole.Action or OblivionPspTextRole.ObjectiveAt0C)
            .Select(occurrence => CensusConvCommand.Match(occurrence.Text))
            .Where(static match => match.Success)
            .ToArray();
        var triggers = occurrences.Where(static occurrence => occurrence.Role == OblivionPspTextRole.ObjectiveAt08)
            .ToArray();
        var starts = occurrences.Where(static occurrence => occurrence.Role == OblivionPspTextRole.QuestNameAtC8)
            .ToArray();

        Assert.Equal(actionTexts, actions.Count);
        Assert.Equal(choiceTags, tags.Count);
        Assert.Equal(convCommands, commands.Length);
        Assert.Equal(convCommandsWithTaggedChoice, commands.Count(match => tags.Contains(match.Groups[1].Value)));
        Assert.Equal(objectiveTriggers, triggers.Length);
        Assert.Equal(objectiveTriggersWithSender, triggers.Count(trigger =>
            HasEqualAction(links, trigger) || sentWhenMet.Contains(trigger.Text)));
        Assert.Equal(questStarts, starts.Length);
        Assert.Equal(questStartsWithSender, starts.Count(start => HasEqualAction(links, start)));
    }

    /// <summary>
    ///     The product's CONV links (<see cref="OblivionPspTextLinks.ConvLinks" />): the CONV Action occurrences over
    ///     places, those with at least one filed Choice tag, and the filed Choice tags summed over all of them. The three
    ///     numbers of 2007-4-27 (26, 26, 28) are Inferred, counted by hand from Measured lines: K3 2007-4-27 lines 256 to
    ///     276 are the 21 distinct Action texts that begin with CONV, whose counts sum to 26, each pairing with a stored
    ///     tag; lines 322 to 345 are the 24 tag lines, each <c>CONV</c>, one space and one word, so its filed text is the
    ///     census's group without <c>CONV </c>; the tag of <c>CONV Demo3_TW_CH6 OFF</c> (line 270, count 2) occurs twice
    ///     (line 340, count 2) and every other pairing is one tag, so 26 + 2 = 28. The other four builds have no
    ///     <c>M|CONV</c> line: 0. Controls: a prefix match gives more (<c>Demo3_TW_CH5</c> against <c>Demo3_TW_CH52</c>,
    ///     lines 338 and 339); a case-insensitive match gives no change in this data (no two tags differ in case only), so it is not ruled out
    ///     here (the synthetic CONV theory rules it out). The first real-data run confirms the three numbers: a difference
    ///     there is investigated, never repinned to what the product prints.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="links">CONV Action occurrences.</param>
    /// <param name="linksWithAChoice">Those with at least one filed Choice tag.</param>
    /// <param name="filedChoices">The filed Choice tags, summed over every link.</param>
    [Theory]
    [InlineData("2006-11-21", 0, 0, 0)]
    [InlineData("2007-1-11", 0, 0, 0)]
    [InlineData("2007-1-31", 0, 0, 0)]
    [InlineData("2007-2-1", 0, 0, 0)]
    [InlineData("2007-4-27", 26, 26, 28)]
    public void ConvLinks_AreTheStoredPairs(string build, int links, int linksWithAChoice, int filedChoices)
    {
        var convLinks = Load(build).Links.ConvLinks;

        Assert.Equal(links, convLinks.Count);
        Assert.Equal(linksWithAChoice, convLinks.Count(static link => link.FiledChoices.Count > 0));
        Assert.Equal(filedChoices, convLinks.Sum(static link => link.FiledChoices.Count));
    }

    private static bool HasEqualAction(OblivionPspTextLinks links, OblivionPspTextOccurrence occurrence)
    {
        return links.EqualTexts(occurrence).Any(static other => other.Role == OblivionPspTextRole.Action);
    }

    private static HashSet<string> Texts(IEnumerable<OblivionPspTextOccurrence> occurrences, OblivionPspTextRole role)
    {
        return occurrences.Where(occurrence => occurrence.Role == role).Select(static occurrence => occurrence.Text)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The census's text keys (psp_con_checks.py lines 1217 to 1235), over every resource read.</summary>
    private static uint[] TextKeys(OblivionPspTalkResources talk)
    {
        var keys = new List<uint>();
        foreach (var (_, resource) in talk.Conversations.Resources)
        {
            foreach (var state in resource.Conversations.SelectMany(static conversation => conversation.States))
            {
                keys.AddRange(state.Lines.Select(static line => line.Key));
                keys.AddRange(state.Groups.SelectMany(static group => group.Choices).Select(static choice => choice.Key));
            }
        }

        foreach (var (_, resource) in talk.Quests.Resources)
        {
            foreach (var quest in resource.Quests)
            {
                if (quest.Title.StoredHash != 0)
                {
                    keys.Add(quest.Title.StoredHash);
                }

                if (quest.Description.StoredHash != 0)
                {
                    keys.Add(quest.Description.StoredHash);
                }

                keys.AddRange(quest.Stages.Select(static stage => stage.Key));
            }
        }

        return [.. keys];
    }

    private static string Labels(IEnumerable<OblivionPspPlace> places)
    {
        return string.Join("; ", places.Select(static place => place.Label));
    }

    /// <summary>
    ///     The build's conversations and quests, loaded once and kept for the class's other cases; the report is written
    ///     to the test output on every call. A skip names the build that is not staged.
    /// </summary>
    private static OblivionPspTalkResources Load(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(build);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + build));
        OblivionPspTalkResources talk;
        lock (LoadsLock)
        {
            if (!Loads.TryGetValue(build, out var kept))
            {
                using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, root);
                Assert.NotNull(pack);
                var scan = OblivionPspBlockResourceScan.Scan(pack, TestContext.Current.CancellationToken);
                var strings = OblivionPspStringDatabases.Load(pack, TestContext.Current.CancellationToken);
                kept = OblivionPspTalkResources.Load(scan, strings, TestContext.Current.CancellationToken);
                Loads[build] = kept;
            }

            talk = kept;
        }

        Report(build, talk);
        return talk;
    }

    /// <summary>Writes the build's counts, refusals, scan notes and the product's CONV links to the test output.</summary>
    private static void Report(string build, OblivionPspTalkResources talk)
    {
        var output = TestContext.Current.TestOutputHelper;
        if (output is null)
        {
            return;
        }

        var conversations = talk.Conversations;
        var quests = talk.Quests;
        var database = talk.Texts.Database?.Name ?? "no database";
        var filed = talk.Links.ConvLinks.Count(static link => link.FiledChoices.Count > 0);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{build}: conversations {conversations.Resources.Count} resources, {conversations.PlaceCount} places, {conversations.Entries.Count} entries, {conversations.Refusals.Count} refused"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{build}: quests {quests.Resources.Count} resources, {quests.PlaceCount} places, {quests.Entries.Count} entries, {quests.Refusals.Count} refused"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{build}: database {database}; {talk.Links.Occurrences.Count} texts; {talk.Links.ConvLinks.Count} CONV actions, {filed} with a filed choice"));
        foreach (var entry in conversations.Entries.Where(static entry => entry.VariantCount > 1))
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{build}: conversation {entry.Name} variant {entry.Variant} of {entry.VariantCount}: {Labels(entry.Places)}"));
        }

        foreach (var refusal in conversations.Refusals.Concat(quests.Refusals))
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{build} {refusal.Payload.MemberName} R{refusal.Payload.ResourceOrdinal} refused: {refusal.Reason}"));
        }

        foreach (var note in talk.MemberNotes)
        {
            output.WriteLine(build + " " + note.MemberName + ": " + note.Reason);
        }
    }
}
