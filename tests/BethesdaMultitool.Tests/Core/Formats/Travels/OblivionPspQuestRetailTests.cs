using System.Globalization;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the quest reader on the five Oblivion PSP prototype builds that hold quest
///     resources, against the outputs of the layout study's script, which shares no code with the reader:
///     <c>TestOutput/mobile-20261111/PSP-CONV/checks/checks3-&lt;build&gt;.txt</c> (K3, <c>psp_con_checks.py</c>), and the
///     study's dumps <c>TestOutput/mobile-20261111/PSP-CONV/dumps/&lt;build&gt;/&lt;member&gt;-R&lt;n&gt;-rwID_QUESTS.txt</c>.
///     Every pin names its file and line. Every count is of model objects summed over every quest resource (places, the
///     byte-identical copies included), never of header bytes. Each test first writes what it read to the test output:
///     per resource its family, counts or refusal, its findings and container notes, then the build's totals and
///     censuses, so that the first run can be read whatever it shows.
/// </summary>
/// <remarks>
///     June 2006 (2006-6-9) holds no quest resource (pinned by <c>OblivionPspBlockResourceScanRetailTests</c>); it has no
///     row here. Cost: each build's scan reads every entry-shaped member of its pack once (39 to 216 MB); one read per build
///     is kept.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspQuestRetailTests
{
    private static readonly Dictionary<string, QuestPlace[]> ReadBuilds = new(StringComparer.Ordinal);
    private static readonly Lock ReadLock = new();
    private static readonly byte[] MeasuredListBytes = [0xFF, 0x00, 0x00, 0x00, 0x00];
    private static readonly byte[] TwoZeroBytes = [0x00, 0x00];

    /// <summary>
    ///     Per build: every quest resource read (none refused), each of the measured family (C3T: K3 2006-11-21 line 30,
    ///     2007-1-11, 2007-1-31 and 2007-2-1 line 59, 2007-4-27 line 57), and the T line's totals of quests, Stage lists,
    ///     Stages, Objectives and elements (the sum of the stored element counts; K3 2006-11-21 line 349, 2007-1-11 line
    ///     547, 2007-1-31 and 2007-2-1 line 539, 2007-4-27 line 562). Catches a family chosen by anything but the pairs, a
    ///     reader that drops or doubles records, and the H14 Quest table on an H10 resource.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="family">The family's name.</param>
    /// <param name="quests">Quests.</param>
    /// <param name="lists">Stage lists.</param>
    /// <param name="stages">Stages.</param>
    /// <param name="objectives">Objectives.</param>
    /// <param name="elements">The sum of the Quests' stored element counts.</param>
    [Theory]
    [InlineData("2006-11-21", "H10Quest236", 7, 0, 16, 23, 46)]
    [InlineData("2007-1-11", "H10Quest248", 19, 0, 57, 64, 140)]
    [InlineData("2007-1-31", "H10Quest248", 19, 0, 57, 64, 140)]
    [InlineData("2007-2-1", "H10Quest248", 19, 0, 57, 64, 140)]
    [InlineData("2007-4-27", "H14", 22, 22, 70, 76, 190)]
    public void EveryBuild_ReadsEveryQuestResource_WithTheMeasuredTotals(string build, string family, int quests,
        int lists, int stages, int objectives, int elements)
    {
        var places = ReadBuild(build);

        Assert.All(places, static place => Assert.True(place.Resource is not null, place.Name + ": " + place.Error));
        Assert.All(places, place => Assert.Equal(family, place.Resource?.Family.ToString()));
        var read = Quests(places);
        Assert.Equal(quests, read.Count);
        Assert.Equal(lists, read.Sum(static quest => quest.Lists.Count));
        Assert.Equal(stages, read.Sum(static quest => quest.Stages.Count));
        Assert.Equal(objectives, Objectives(read).Count);
        Assert.Equal(elements, read.Sum(static quest => quest.ElementCount));
    }

    /// <summary>
    ///     The Objective type census over every place, and no other type: the V lines of the type byte (K3 2006-11-21 line
    ///     79, +0x40: 0 x 19, 4 x 4; 2007-1-31 and 2007-2-1 line 138, +0x54: 0 x 51, 5 x 9, 4 x 4; 2007-4-27 line 150,
    ///     +0x54: 0 x 56, 5 x 14, 4 x 6). 2007-1-11 has no row: the design's pin table leaves its cell empty. Catches the
    ///     type read from the element byte (it would give the element numbers) and the 248-byte Objective's type offset on
    ///     a 68-byte record.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="type0">Objectives of type 0.</param>
    /// <param name="type4">Objectives of type 4.</param>
    /// <param name="type5">Objectives of type 5.</param>
    [Theory]
    [InlineData("2006-11-21", 19, 4, 0)]
    [InlineData("2007-1-31", 51, 4, 9)]
    [InlineData("2007-2-1", 51, 4, 9)]
    [InlineData("2007-4-27", 56, 6, 14)]
    public void ObjectiveTypes_AreTheMeasuredCensus(string build, int type0, int type4, int type5)
    {
        var goals = Objectives(Quests(ReadBuild(build)));

        Assert.Equal(type0, goals.Count(static goal => goal.Type == 0));
        Assert.Equal(type4, goals.Count(static goal => goal.Type == 4));
        Assert.Equal(type5, goals.Count(static goal => goal.Type == 5));
        Assert.Equal(type0 + type4 + type5, goals.Count);
    }

    /// <summary>
    ///     Type 5 Objectives that hold any of the five strings, counted from the model over every place: the C23T lines
    ///     (K3 2006-11-21 line 75: 0; 2007-1-11, 2007-1-31 and 2007-2-1 line 133: 1; 2007-4-27 line 127: 1).
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="count">Type 5 Objectives with a string.</param>
    [Theory]
    [InlineData("2006-11-21", 0)]
    [InlineData("2007-1-11", 1)]
    [InlineData("2007-1-31", 1)]
    [InlineData("2007-2-1", 1)]
    [InlineData("2007-4-27", 1)]
    public void TypeFiveObjectivesWithAString_AreTheMeasuredCount(string build, int count)
    {
        var goals = Objectives(Quests(ReadBuild(build)));

        Assert.Equal(count, goals.Count(static goal => goal.Type == 5 && HoldsAString(goal)));
    }

    /// <summary>
    ///     Quests whose string at +0xC0, +0xC4 and +0xC8 is set, over every place: the V lines (K3 2006-11-21 lines 85 to
    ///     87: 0, 3, 5; 2007-4-27 lines 156 to 158: 11, 4, 21). The 2007-1-x cells of the design's pin table are empty, so
    ///     those builds have no row. Catches the three pointers read crossed.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="atC0">Quests with a string at +0xC0.</param>
    /// <param name="atC4">Quests with a string at +0xC4.</param>
    /// <param name="atC8">Quests with a string at +0xC8.</param>
    [Theory]
    [InlineData("2006-11-21", 0, 3, 5)]
    [InlineData("2007-4-27", 11, 4, 21)]
    public void QuestStringsSet_AreTheMeasuredCensus(string build, int atC0, int atC4, int atC8)
    {
        var read = Quests(ReadBuild(build));

        Assert.Equal(atC0, read.Count(static quest => quest.NameAtC0 is not null));
        Assert.Equal(atC4, read.Count(static quest => quest.NameAtC4 is not null));
        Assert.Equal(atC8, read.Count(static quest => quest.NameAtC8 is not null));
    }

    /// <summary>2007-4-27: every one of the 22 Stage lists holds <c>FF 00 00 00 00</c> at +0x0C (K3 2007-4-27 line 160).</summary>
    [Fact]
    public void StageListBytesAt0C_2007_4_27_AreTheMeasuredFiveBytes()
    {
        var lists = Quests(ReadBuild("2007-4-27")).SelectMany(static quest => quest.Lists).ToList();

        Assert.Equal(22, lists.Count);
        Assert.All(lists, static list => Assert.Equal(MeasuredListBytes, list.BytesAt0C.ToArray()));
    }

    /// <summary>
    ///     HU1_SQ1, 2007-4-27 Quests R10, value for value as dumped (<c>dumps/2007-4-27/Quests-R10-rwID_QUESTS.txt</c> lines
    ///     6 to 61; LAYOUT.md 4.6): Quest at block offset 0x14 (payload 0x2C), its list at 0x10C, Stages at 0x120 and 0x158,
    ///     Objectives at 0x190 and 0x1E8, the names, keys, strings (pairs (0xD4, 0x273), (0xD8, null), (0xDC, 0x280),
    ///     (0x198, 0x240)), element numbers 1 to 5 of 6 and status <c>00 00</c>.
    /// </summary>
    [Fact]
    public void Hu1Sq1_2007_4_27_QuestsR10_ReadsAsDumped()
    {
        var resource = Place(ReadBuild("2007-4-27"), "Quests", 10);

        Assert.Equal(OblivionPspQuestFamily.H14, resource.Family);
        var quest = Assert.Single(resource.Quests);
        Assert.Equal(0x14, quest.BlockOffset);
        Assert.Equal(0x7053C822u, quest.Name.StoredHash);
        Assert.Equal("HU1_SQ1", quest.Name.Name);
        Assert.Equal(0u, quest.SecondName.StoredHash);
        Assert.Equal("Hash Has Been Forcibly Set", quest.SecondName.Name);
        Assert.Equal(0x3EF96EC3u, quest.Title.StoredHash);
        Assert.Equal("HU1_SQ1_TITLE", quest.Title.Name);
        Assert.Equal(0u, quest.Description.StoredHash);
        Assert.Equal(string.Empty, quest.Description.Name);
        Assert.Equal(0x57913D0Cu, quest.Icon.StoredHash);
        Assert.Equal("ICON_WEYNON_PRIORY", quest.Icon.Name);
        Assert.Equal("HU1_SQ1_Done", quest.NameAtC0);
        Assert.Null(quest.NameAtC4);
        Assert.Equal("HU1_SQ1_Start", quest.NameAtC8);
        Assert.Equal(1, quest.StageOrListCount);
        Assert.Equal(6, quest.ElementCount);
        Assert.Equal(TwoZeroBytes, quest.StatusBytes.ToArray());
        var list = Assert.Single(quest.Lists);
        Assert.Equal(0x10C, list.BlockOffset);
        Assert.Equal(2, list.StageCount);
        Assert.Equal(1, list.ElementNumber);
        Assert.Equal(2, quest.Stages.Count);
        AssertStage(quest.Stages[0], 0x120, "HU1_SQ1_TASK1", 0x079483AF, "HU1_SQ1_QL1", 2);
        AssertStage(quest.Stages[1], 0x158, "HU1_SQ1_COMPLETELOG", 0x079483B0, "HU1_SQ1_QL2", 4);
        var first = Assert.Single(quest.Stages[0].Objectives);
        Assert.Equal(0x190, first.BlockOffset);
        Assert.Equal(0, first.Type);
        Assert.Equal(3, first.ElementNumber);
        Assert.Null(first.Parameter);
        Assert.Equal("HU1_SQ1_Achieved", first.Trigger);
        Assert.Null(first.SentWhenMet);
        var last = Assert.Single(quest.Stages[1].Objectives);
        Assert.Equal(0x1E8, last.BlockOffset);
        Assert.Equal(5, last.Type);
        Assert.Equal(5, last.ElementNumber);
        Assert.Null(last.Trigger);
    }

    /// <summary>
    ///     QUEST2, 2006-11-21 Quests R2, as dumped (<c>dumps/2006-11-21/Quests-R2-rwID_QUESTS.txt</c> lines 6 to 69;
    ///     LAYOUT.md 11.3): the 236-byte Quest at 0x10, Stages at 0xFC, 0x134 and 0x16C (Q2_TASK1 to Q2_TASK3, keys
    ///     0x30E3FC64, 0x33392505, 0x33392505), Objectives at 0x1A4, 0x1E8 and 0x22C of types 0, 0, 4 with element numbers 2,
    ///     4, 6, the third with ARROW, 5 and MSG_AcquiredItem; +0xC8 Q2_STARTED, 7 elements. Catches the type read from
    ///     +0x41 (it gives 2, 4, 6) and the 248-byte tables.
    /// </summary>
    [Fact]
    public void Quest2_2006_11_21_QuestsR2_ReadsAsDumped()
    {
        var resource = Place(ReadBuild("2006-11-21"), "Quests", 2);

        Assert.Equal(OblivionPspQuestFamily.H10Quest236, resource.Family);
        var quest = Assert.Single(resource.Quests);
        Assert.Equal(0x10, quest.BlockOffset);
        Assert.Equal(0x431B4004u, quest.Name.StoredHash);
        Assert.Equal("QUEST2", quest.Name.Name);
        Assert.Equal(0x1227C825u, quest.Title.StoredHash);
        Assert.Equal("QUEST2_TITLE", quest.Title.Name);
        Assert.Equal(0u, quest.Description.StoredHash);
        Assert.Equal(0x2CB72FFAu, quest.Icon.StoredHash);
        Assert.Equal("HAMMER", quest.Icon.Name);
        Assert.Null(quest.NameAtC0);
        Assert.Null(quest.NameAtC4);
        Assert.Equal("Q2_STARTED", quest.NameAtC8);
        Assert.Equal(3, quest.StageOrListCount);
        Assert.Equal(7, quest.ElementCount);
        Assert.Equal(TwoZeroBytes, quest.StatusBytes.ToArray());
        Assert.Empty(quest.Lists);
        Assert.Equal(3, quest.Stages.Count);
        AssertStage(quest.Stages[0], 0xFC, "Q2_TASK1", 0x30E3FC64, "Q2_TASK1_DESC", 1);
        AssertStage(quest.Stages[1], 0x134, "Q2_TASK2", 0x33392505, "Q2_TASK2_DESC", 3);
        AssertStage(quest.Stages[2], 0x16C, "Q2_TASK3", 0x33392505, "Q2_TASK2_DESC", 5);
        var goals = quest.Stages.Select(static stage => Assert.Single(stage.Objectives)).ToList();
        Assert.Equal(0x1A4, goals[0].BlockOffset);
        Assert.Equal(0x1E8, goals[1].BlockOffset);
        Assert.Equal(0x22C, goals[2].BlockOffset);
        Assert.Equal(0, goals[0].Type);
        Assert.Equal(0, goals[1].Type);
        Assert.Equal(4, goals[2].Type);
        Assert.Equal(2, goals[0].ElementNumber);
        Assert.Equal(4, goals[1].ElementNumber);
        Assert.Equal(6, goals[2].ElementNumber);
        Assert.Equal("Q2_TASK1_COMPLETED", goals[0].Trigger);
        Assert.Equal("Q2_TASK2_COMPLETED", goals[1].Trigger);
        Assert.Equal("MSG_AcquiredItem", goals[2].Trigger);
        Assert.Null(goals[0].Parameter);
        Assert.Equal("ARROW, 5", goals[2].Parameter);
        Assert.Equal(new OblivionPspItemParameter("ARROW", 5), goals[2].ItemParameter);
        Assert.Equal(40, goals[2].ZeroRun.Length);
    }

    /// <summary>
    ///     RP1_PQ4, 2007-4-27 Quests R42: the type 5 Objective with a string (K3 2007-4-27 line 128: payload 0x494, strings
    ///     01000, RP1_PQ4_TASK5_Achieved). The dump (<c>dumps/2007-4-27/Quests-R42-rwID_QUESTS.txt</c>) holds at payload
    ///     0x494 the bytes <c>05 0D</c> (line 77: type 5, element 13) and the pair (0x428, 0x238) (line 108), so the record
    ///     starts at block offset 0x428 (Inferred: 0x494 - 0x18 - 0x54, LAYOUT.md 4.4); its +0x08 pair (0x430, 0x4DC)
    ///     (line 109) names the same string as the pair (0x3D8, 0x4DC) (line 106) of the type 0 Objective at 0x3D0 (element
    ///     11, line 71).
    /// </summary>
    [Fact]
    public void Rp1Pq4_2007_4_27_QuestsR42_HoldsTheTypeFiveObjectiveWithAString()
    {
        var resource = Place(ReadBuild("2007-4-27"), "Quests", 42);
        var goals = Objectives(resource.Quests);

        var typeFive = Assert.Single(goals, static goal => goal.BlockOffset == 0x428);
        Assert.Equal(5, typeFive.Type);
        Assert.Equal(13, typeFive.ElementNumber);
        Assert.Equal("RP1_PQ4_TASK5_Achieved", typeFive.Trigger);
        Assert.Null(typeFive.Parameter);
        Assert.Null(typeFive.SentWhenMet);
        Assert.Null(typeFive.FailTrigger);
        Assert.Null(typeFive.SentWhenFailed);
        var before = Assert.Single(goals, static goal => goal.BlockOffset == 0x3D0);
        Assert.Equal(0, before.Type);
        Assert.Equal(11, before.ElementNumber);
        Assert.Equal("RP1_PQ4_TASK5_Achieved", before.Trigger);
    }

    /// <summary>
    ///     QUEST1, 2007-4-27 Quests R37: the one Objective with strings at +0x10 and +0x14 (LAYOUT.md 4.4). The dump
    ///     (<c>dumps/2007-4-27/Quests-R37-rwID_QUESTS.txt</c>) holds the Objective at payload 0x1A8 (block 0x190; lines 30 to
    ///     35: type 0, element 3) with the pairs (0x198, 0x298), (0x19C, 0x2A8), (0x1A0, 0x2BA), (0x1A4, 0x2CD) (lines 59 to
    ///     61), naming MSG_ReachedJail, MSG_ActivateTask2, MSG_ReachedVillage and MSG_StartGuards (lines 47 to 50).
    /// </summary>
    [Fact]
    public void Quest1_2007_4_27_QuestsR37_HoldsItsStringsAt0x10And0x14()
    {
        var resource = Place(ReadBuild("2007-4-27"), "Quests", 37);
        var quest = Assert.Single(resource.Quests);
        Assert.Equal(0x431B4003u, quest.Name.StoredHash);
        Assert.Equal("QUEST1", quest.Name.Name);

        var goal = Assert.Single(Objectives(resource.Quests), static candidate => candidate.BlockOffset == 0x190);
        Assert.Equal(0, goal.Type);
        Assert.Equal(3, goal.ElementNumber);
        Assert.Null(goal.Parameter);
        Assert.Equal("MSG_ReachedJail", goal.Trigger);
        Assert.Equal("MSG_ActivateTask2", goal.SentWhenMet);
        Assert.Equal("MSG_ReachedVillage", goal.FailTrigger);
        Assert.Equal("MSG_StartGuards", goal.SentWhenFailed);
    }

    private static void AssertStage(OblivionPspQuestStage stage, int offset, string name, uint key, string idName,
        int element)
    {
        Assert.Equal(offset, stage.BlockOffset);
        Assert.Equal(name, stage.Name);
        Assert.Equal(key, stage.Key);
        Assert.Equal(idName, stage.IdName);
        Assert.Equal(element, stage.ElementNumber);
    }

    private static bool HoldsAString(OblivionPspQuestObjective goal)
    {
        return goal.Parameter is not null || goal.Trigger is not null || goal.SentWhenMet is not null
               || goal.FailTrigger is not null || goal.SentWhenFailed is not null;
    }

    private static List<OblivionPspQuest> Quests(QuestPlace[] places)
    {
        return places.Select(static place => place.Resource)
            .OfType<OblivionPspQuestResource>()
            .SelectMany(static resource => resource.Quests)
            .ToList();
    }

    private static List<OblivionPspQuestObjective> Objectives(IEnumerable<OblivionPspQuest> quests)
    {
        return quests.SelectMany(static quest => quest.Stages).SelectMany(static stage => stage.Objectives).ToList();
    }

    private static OblivionPspQuestResource Place(QuestPlace[] places, string member, int ordinal)
    {
        var place = Assert.Single(places, candidate =>
            string.Equals(candidate.Payload.MemberName, member, StringComparison.Ordinal)
            && candidate.Payload.ResourceOrdinal == ordinal);
        var resource = place.Resource;
        Assert.True(resource is not null, place.Name + ": " + place.Error);
        Assert.NotNull(resource);
        return resource;
    }

    /// <summary>The build's quest resources, each read, written to the test output; a skip names a build that is not staged.</summary>
    private static QuestPlace[] ReadBuild(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(build);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + build));
        QuestPlace[] places;
        lock (ReadLock)
        {
            if (!ReadBuilds.TryGetValue(build, out var known))
            {
                using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, root);
                Assert.NotNull(pack);
                var set = OblivionPspBlockResourceScan.Scan(pack, TestContext.Current.CancellationToken);
                known = set.Of(OblivionPspBlockResourceScan.QuestsType)
                    .Select(static payload =>
                    {
                        var resource = OblivionPspQuestReader.TryRead(payload.Payload, out var error);
                        return new QuestPlace(payload, resource, error);
                    })
                    .ToArray();
                ReadBuilds[build] = known;
            }

            places = known;
        }

        WriteBuild(build, places);
        return places;
    }

    private static void WriteBuild(string build, QuestPlace[] places)
    {
        var output = TestContext.Current.TestOutputHelper;
        if (output is null)
        {
            return;
        }

        foreach (var place in places)
        {
            if (place.Resource is not { } resource)
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{build} {place.Name}: refused: {place.Error}"));
                continue;
            }

            var quests = resource.Quests;
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{build} {place.Name}: {resource.Family}, quests {quests.Count}, lists {quests.Sum(static quest => quest.Lists.Count)}, stages {quests.Sum(static quest => quest.Stages.Count)}, objectives {Objectives(quests).Count}, findings {resource.Findings.Count}, container notes {resource.Container.Notes.Count}"));
            foreach (var finding in resource.Findings)
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{build} {place.Name} {finding.Class} {finding.Check} at 0x{finding.BlockOffset:X}: {finding.Text}"));
            }

            foreach (var note in resource.Container.Notes)
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{build} {place.Name} container: {note}"));
            }
        }

        var read = Quests(places);
        var goals = Objectives(read);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{build}: {places.Length} quest resources, {places.Count(static place => place.Resource is null)} refused; quests {read.Count}, lists {read.Sum(static quest => quest.Lists.Count)}, stages {read.Sum(static quest => quest.Stages.Count)}, objectives {goals.Count}, elements {read.Sum(static quest => quest.ElementCount)}"));
        var types = goals.GroupBy(static goal => goal.Type).OrderBy(static group => group.Key)
            .Select(static group => string.Create(CultureInfo.InvariantCulture, $"{group.Key} x {group.Count()}"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{build}: objective types {string.Join("; ", types)}; type 5 with a string {goals.Count(static goal => goal.Type == 5 && HoldsAString(goal))}"));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{build}: quest strings set +0xC0 {read.Count(static quest => quest.NameAtC0 is not null)}, +0xC4 {read.Count(static quest => quest.NameAtC4 is not null)}, +0xC8 {read.Count(static quest => quest.NameAtC8 is not null)}"));
        var listBytes = read.SelectMany(static quest => quest.Lists)
            .GroupBy(static list => OblivionPspBlockResource.HexBytes(list.BytesAt0C.Span), StringComparer.Ordinal)
            .Select(static group => string.Create(CultureInfo.InvariantCulture, $"{group.Key} x {group.Count()}"));
        output.WriteLine(build + ": stage list bytes at +0x0C " + string.Join("; ", listBytes));
    }

    /// <summary>One quest resource of a build and what the reader made of it.</summary>
    /// <param name="Payload">The scan's payload.</param>
    /// <param name="Resource">The read resource, or null.</param>
    /// <param name="Error">The refusal, or null.</param>
    private sealed record QuestPlace(OblivionPspBlockPayload Payload, OblivionPspQuestResource? Resource, string? Error)
    {
        public string Name => Payload.MemberName + " R" + Payload.ResourceOrdinal.ToString(CultureInfo.InvariantCulture);
    }
}
