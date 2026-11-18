using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspQuestFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Synthetic vectors for the Oblivion PSP quest reader (<see cref="OblivionPspQuestReader" />), written by
///     <see cref="OblivionPspQuestFixtures" /> from the tables of <c>TestOutput/mobile-20261111/PSP-CONV/layout/LAYOUT.md</c>
///     sections 4, 5 and 11.3: the worked fixtures of the three families read value for value, the family choice under a
///     0x10 header, 17 desynchronised controls that must be REFUSED (one record size changed, or another family's
///     tables) and 9 silently mis-valued controls that must be READ with the written values (two neighboring fields that
///     hold different values), the item parameter split, and the findings and refusals of the walk with their near misses.
/// </summary>
public sealed class OblivionPspQuestReaderTests
{
    private static readonly byte[] TwoZeroBytes = [0x00, 0x00];
    private static readonly byte[] FourUnwrittenBytes = [0xCD, 0xCD, 0xCD, 0xCD];
    private static readonly byte[] MeasuredListBytes = [0xFF, 0x00, 0x00, 0x00, 0x00];

    /// <summary>The checks of the value findings test, in walking order.</summary>
    private static readonly string[] PatchedChecks = ["C12", "C16", "C9", "C10", "C23"];

    /// <summary>
    ///     H14, HU1_SQ1's shape: every stored value read back. The block offsets are those of 2007-4-27 Quests R10 (dump
    ///     lines 6 to 41: Quest 0x14, Stage list 0x10C, Stages 0x120 and 0x158, Objectives 0x190 and 0x1E8), and so are B
    ///     656, L 924 and 29 pairs (K3 2007-4-27 line 12). Catches a wrong field offset of any record, a type read from the
    ///     element byte, a lost string named twice, the list's Stages not counted as the Quest's, and any finding on a
    ///     resource that has none.
    /// </summary>
    [Fact]
    public void H14_Hu1Sq1Shape_ReadsEveryStoredValue()
    {
        var fixture = Write(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14));

        var resource = Read(fixture.Payload());

        Assert.Equal(OblivionPspQuestFamily.H14, resource.Family);
        Assert.Equal(656, resource.Container.BlockLength);
        Assert.Equal(924, resource.Container.DeclaredLength);
        Assert.Equal(29, resource.Container.Fixups.Count);
        var quest = AssertHu1Sq1Quest(resource, 0x14, 1, 6, 36);
        var list = Assert.Single(quest.Lists);
        Assert.Equal(0x10C, list.BlockOffset);
        Assert.Equal(2, list.StageCount);
        Assert.Equal(MeasuredListBytes, list.BytesAt0C.ToArray());
        Assert.Equal(1, list.ElementNumber);
        Assert.Equal((byte?)0, list.Status);
        Assert.Equal(0, list.FirstStage);
        AssertHu1Sq1Stages(quest, 0x120, 0x190, 0x158, 0x1E8, 2, 60);
    }

    /// <summary>
    ///     H10Quest248, HU1_SQ1's shape: the block offsets of 2007-1-31 Quests R30 (dump lines 6 to 39: Quest 0x10, Stages
    ///     0x108 and 0x140, Objectives 0x178 and 0x1D0), B 632, L 876, 26 pairs (K3 2007-1-31 line 33), no Stage list, the
    ///     Stage count at +0xB8, the title at +0x4C. Catches the H14 Quest table on this family and a list invented for it.
    /// </summary>
    [Fact]
    public void H10Quest248_Hu1Sq1Shape_ReadsEveryStoredValue()
    {
        var fixture = Write(OblivionPspQuestFamily.H10Quest248, Hu1Sq1(OblivionPspQuestFamily.H10Quest248));

        var resource = Read(fixture.Payload());

        Assert.Equal(OblivionPspQuestFamily.H10Quest248, resource.Family);
        Assert.Equal(632, resource.Container.BlockLength);
        Assert.Equal(876, resource.Container.DeclaredLength);
        Assert.Equal(26, resource.Container.Fixups.Count);
        var quest = AssertHu1Sq1Quest(resource, 0x10, 2, 5, 36);
        Assert.Empty(quest.Lists);
        AssertHu1Sq1Stages(quest, 0x108, 0x178, 0x140, 0x1D0, 1, 60);
    }

    /// <summary>
    ///     H10Quest236, HU1_SQ1's shape: the 236-byte Quest (zero run of 24 bytes, status pointer at +0xE4), the 68-byte
    ///     Objective (zero run of 40, type at +0x40), zero-filled name buffers, Stages at 0xFC and 0x134 and Objectives at
    ///     0x16C and 0x1B0 (the arithmetic of LAYOUT.md 11.3 sizes from block offset 0x10). Catches the 248-byte tables on
    ///     this family.
    /// </summary>
    [Fact]
    public void H10Quest236_Hu1Sq1Shape_ReadsEveryStoredValue()
    {
        var fixture = Write(OblivionPspQuestFamily.H10Quest236, Hu1Sq1(OblivionPspQuestFamily.H10Quest236));

        var resource = Read(fixture.Payload());

        Assert.Equal(OblivionPspQuestFamily.H10Quest236, resource.Family);
        Assert.Equal(580, resource.Container.BlockLength);
        Assert.Equal(26, resource.Container.Fixups.Count);
        var quest = AssertHu1Sq1Quest(resource, 0x10, 2, 5, 24);
        Assert.Empty(quest.Lists);
        AssertHu1Sq1Stages(quest, 0xFC, 0x16C, 0x134, 0x1B0, 1, 40);
    }

    /// <summary>
    ///     A 236-byte Quest followed at once by its Stages holds a pair at block offset 0xF4 (its status pointer) AND one
    ///     at 0x100 (the first Stage's Objective pointer), as 2006-11-21 Quests R2 does (LAYOUT.md 11.3: pairs (0xF4,
    ///     0x2D6) and (0x100, 0x1A4)): it is read as H10Quest236, and the 248-byte tables on it are refused. Catches a
    ///     reader that tests 0x100 first. The near miss is H10Quest248's worked fixture, which has no pair at 0xF4.
    /// </summary>
    [Fact]
    public void H10_PairAt0xF4WinsOver0x100()
    {
        var payload = Write(OblivionPspQuestFamily.H10Quest236, Hu1Sq1(OblivionPspQuestFamily.H10Quest236)).Payload();
        var container = OblivionPspBlockResource.TryRead(payload, out var containerError);
        Assert.Null(containerError);
        Assert.NotNull(container);
        Assert.True(container.TryGetFixup(0xF4, out _));
        Assert.True(container.TryGetFixup(0x100, out _));

        Assert.Equal(OblivionPspQuestFamily.H10Quest236, Read(payload).Family);
        Assert.Null(OblivionPspQuestReader.TryRead(payload, OblivionPspQuestLayout.H10Quest248, out var error));
        Assert.NotNull(error);

        var other = Write(OblivionPspQuestFamily.H10Quest248, Hu1Sq1(OblivionPspQuestFamily.H10Quest248)).Payload();
        var otherContainer = OblivionPspBlockResource.TryRead(other, out _);
        Assert.NotNull(otherContainer);
        Assert.False(otherContainer.TryGetFixup(0xF4, out _));
    }

    /// <summary>
    ///     DESYNCHRONISED controls, 11 of 17: one record size changed (the layout study's size controls, LAYOUT.md 7 C20
    ///     and its round 2 list). The fixture writes that record at the changed size with every other byte as it was; the
    ///     reader, with the measured tables, must refuse it. The unchanged fixture reads first (the near miss).
    /// </summary>
    [Theory]
    [InlineData(OblivionPspQuestFamily.H14, QuestFixtureRecord.Objective, 84)]
    [InlineData(OblivionPspQuestFamily.H14, QuestFixtureRecord.Quest, 244)]
    [InlineData(OblivionPspQuestFamily.H14, QuestFixtureRecord.Stage, 60)]
    [InlineData(OblivionPspQuestFamily.H14, QuestFixtureRecord.StageList, 24)]
    [InlineData(OblivionPspQuestFamily.H10Quest248, QuestFixtureRecord.Objective, 84)]
    [InlineData(OblivionPspQuestFamily.H10Quest248, QuestFixtureRecord.Quest, 244)]
    [InlineData(OblivionPspQuestFamily.H10Quest248, QuestFixtureRecord.Stage, 60)]
    [InlineData(OblivionPspQuestFamily.H10Quest236, QuestFixtureRecord.Objective, 88)]
    [InlineData(OblivionPspQuestFamily.H10Quest236, QuestFixtureRecord.Objective, 64)]
    [InlineData(OblivionPspQuestFamily.H10Quest236, QuestFixtureRecord.Quest, 248)]
    [InlineData(OblivionPspQuestFamily.H10Quest236, QuestFixtureRecord.Stage, 60)]
    internal void Desynchronised_OneRecordSizeChanged_IsRefused(OblivionPspQuestFamily family,
        QuestFixtureRecord record, int size)
    {
        _ = Read(Write(family, Hu1Sq1(family)).Payload());

        var changed = Write(family, Hu1Sq1(family), record, size).Payload();

        Assert.Null(OblivionPspQuestReader.TryRead(changed, out var error));
        Assert.NotNull(error);
        TestContext.Current.TestOutputHelper?.WriteLine(error);
        AssertRefusedInTheWalk(error);
    }

    /// <summary>
    ///     DESYNCHRONISED controls, 6 of 17: each family's resource read with each other family's tables (the layout study's
    ///     C20 "the tables of" controls). Must be refused; the same bytes read with their own tables are the near miss.
    /// </summary>
    [Theory]
    [InlineData(OblivionPspQuestFamily.H14, OblivionPspQuestFamily.H10Quest248)]
    [InlineData(OblivionPspQuestFamily.H14, OblivionPspQuestFamily.H10Quest236)]
    [InlineData(OblivionPspQuestFamily.H10Quest248, OblivionPspQuestFamily.H14)]
    [InlineData(OblivionPspQuestFamily.H10Quest248, OblivionPspQuestFamily.H10Quest236)]
    [InlineData(OblivionPspQuestFamily.H10Quest236, OblivionPspQuestFamily.H14)]
    [InlineData(OblivionPspQuestFamily.H10Quest236, OblivionPspQuestFamily.H10Quest248)]
    internal void Desynchronised_AnotherFamilysTables_AreRefused(OblivionPspQuestFamily written,
        OblivionPspQuestFamily tables)
    {
        var payload = Write(written, Hu1Sq1(written)).Payload();
        Assert.NotNull(OblivionPspQuestReader.TryRead(payload, OblivionPspQuestLayout.For(written), out var ownError));
        Assert.Null(ownError);

        Assert.Null(OblivionPspQuestReader.TryRead(payload, OblivionPspQuestLayout.For(tables), out var error));
        Assert.NotNull(error);
        TestContext.Current.TestOutputHelper?.WriteLine(error);
        AssertRefusedInTheWalk(error);
    }

    /// <summary>
    ///     MIS-VALUED control 1 of 9: H14 Objective type (+0x54) against its element number (+0x55): types 4 and 0 beside
    ///     elements 3 and 4. A reader that takes the type from +0x55 reads 3 and 4.
    /// </summary>
    [Fact]
    public void MisValued_H14TypeBesideElement_ReadsTheType()
    {
        var objectives = Read(Write(OblivionPspQuestFamily.H14, TwoGoals()).Payload()).Quests[0].Stages[0].Objectives;

        Assert.Equal(4, objectives[0].Type);
        Assert.Equal(3, objectives[0].ElementNumber);
        Assert.Equal(0, objectives[1].Type);
        Assert.Equal(4, objectives[1].ElementNumber);
    }

    /// <summary>
    ///     MIS-VALUED control 2 of 9: H10Quest236 Objective type (+0x40) against its element number (+0x41): types 4 and 0
    ///     beside elements 2 and 3 (the Stage is element 1).
    /// </summary>
    [Fact]
    public void MisValued_H10Quest236TypeBesideElement_ReadsTheType()
    {
        var resource = Read(Write(OblivionPspQuestFamily.H10Quest236, TwoGoals()).Payload());
        var objectives = resource.Quests[0].Stages[0].Objectives;

        Assert.Empty(resource.Findings);
        Assert.Equal(4, objectives[0].Type);
        Assert.Equal(2, objectives[0].ElementNumber);
        Assert.Equal(0, objectives[1].Type);
        Assert.Equal(3, objectives[1].ElementNumber);
    }

    /// <summary>
    ///     MIS-VALUED control 3 of 9: the Stage's Objective count (+0x08, 2) beside its unwritten fill (+0x09, 0xCD): two
    ///     Objectives, no finding. A count taken from the fill would ask for 205.
    /// </summary>
    [Fact]
    public void MisValued_StageObjectiveCountBesideItsFill_ReadsTheCount()
    {
        var resource = Read(Write(OblivionPspQuestFamily.H14, TwoGoals()).Payload());

        Assert.Empty(resource.Findings);
        Assert.Equal(2, resource.Quests[0].Stages[0].Objectives.Count);
    }

    /// <summary>
    ///     MIS-VALUED control 4 of 9: the title key (0x1227C825, QUEST2_TITLE) beside the description key (0x2A2F26DF,
    ///     Q1_TEST_DESC), both measured keys of their id names. A reader with the two offsets swapped reads them crossed.
    /// </summary>
    [Fact]
    public void MisValued_TitleKeyBesideDescriptionKey_ReadsBoth()
    {
        var quest = Read(Write(OblivionPspQuestFamily.H14, TwoGoals()).Payload()).Quests[0];

        Assert.Equal(0x1227C825u, quest.Title.StoredHash);
        Assert.Equal("QUEST2_TITLE", quest.Title.Name);
        Assert.Equal(0x2A2F26DFu, quest.Description.StoredHash);
        Assert.Equal("Q1_TEST_DESC", quest.Description.Name);
        Assert.Equal("HAMMER", quest.Icon.Name);
    }

    /// <summary>
    ///     MIS-VALUED control 5 of 9: the four strings at +0x08 (Q2_TASK1_COMPLETED), +0x0C (MSG_ActivateTask2), +0x10
    ///     (MSG_ReachedVillage) and +0x14 (MSG_StartGuards) all differ. A reader that swaps any two of them, or reads two
    ///     from one offset, fails.
    /// </summary>
    [Fact]
    public void MisValued_TriggerBesideSentName_ReadsBoth()
    {
        var objective = Read(Write(OblivionPspQuestFamily.H14, TwoGoals()).Payload()).Quests[0].Stages[0].Objectives[1];

        Assert.Equal("Q2_TASK1_COMPLETED", objective.Trigger);
        Assert.Equal("MSG_ActivateTask2", objective.SentWhenMet);
        Assert.Equal("MSG_ReachedVillage", objective.FailTrigger);
        Assert.Equal("MSG_StartGuards", objective.SentWhenFailed);
    }

    /// <summary>
    ///     MIS-VALUED control 6 of 9: a null parameter (+0x04 of the type 0 Objective) beside a set one (ARROW, 5 on the
    ///     type 4 Objective), with its split.
    /// </summary>
    [Fact]
    public void MisValued_ParameterNullBesideSet_ReadsBoth()
    {
        var objectives = Read(Write(OblivionPspQuestFamily.H14, TwoGoals()).Payload()).Quests[0].Stages[0].Objectives;

        Assert.Equal("ARROW, 5", objectives[0].Parameter);
        Assert.Equal(new OblivionPspItemParameter("ARROW", 5), objectives[0].ItemParameter);
        Assert.Equal("MSG_AcquiredItem", objectives[0].Trigger);
        Assert.Null(objectives[1].Parameter);
        Assert.Null(objectives[1].ItemParameter);
    }

    /// <summary>
    ///     MIS-VALUED control 7 of 9: the three Quest strings at +0xC0, +0xC4 and +0xC8 hold three different texts. A reader
    ///     with any two of the three offsets swapped reads them crossed.
    /// </summary>
    [Fact]
    public void MisValued_TheThreeQuestStrings_ReadEach()
    {
        var quest = Read(Write(OblivionPspQuestFamily.H14, TwoGoals()).Payload()).Quests[0];

        Assert.Equal("HU1_SQ2_Done", quest.NameAtC0);
        Assert.Equal("Q1_FAILED", quest.NameAtC4);
        Assert.Equal("Q2_STARTED", quest.NameAtC8);
    }

    /// <summary>
    ///     MIS-VALUED control 8 of 9: the Stage's name pointer (+0x0C, Q2_TASK1) beside its key (+0x10, 0x30E3FC64) and id
    ///     name (+0x14, Q2_TASK1_DESC; 2006-11-21 Quests R2, dump lines 21 to 23).
    /// </summary>
    [Fact]
    public void MisValued_StageNamePointerBesideKey_ReadsBoth()
    {
        var stage = Read(Write(OblivionPspQuestFamily.H14, TwoGoals()).Payload()).Quests[0].Stages[0];

        Assert.Equal("Q2_TASK1", stage.Name);
        Assert.Equal(0x30E3FC64u, stage.Key);
        Assert.Equal("Q2_TASK1_DESC", stage.IdName);
    }

    /// <summary>
    ///     MIS-VALUED control 9 of 9: H14 Quest +0xB8 (one Stage list) beside the list's Stage count (+0x08, two). A reader
    ///     that takes the Quest's count for the Stages reads one Stage.
    /// </summary>
    [Fact]
    public void MisValued_H14ListCountBesideStageCount_ReadsBoth()
    {
        var quest = Read(Write(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14)).Payload()).Quests[0];

        Assert.Equal(1, quest.StageOrListCount);
        Assert.Equal(2, Assert.Single(quest.Lists).StageCount);
        Assert.Equal(2, quest.Stages.Count);
    }

    /// <summary>
    ///     The <c>NAME, n</c> split (rule 16): the name before the first comma, the digits right after the first space
    ///     that follows it. <c>QST_SIGRING, 7</c> and <c>ARROW, 5</c> are measured texts (LAYOUT.md 4.4, 11.3); a text
    ///     without a space after the comma, without digits after it, or without a comma gives none.
    /// </summary>
    [Theory]
    [InlineData("QST_SIGRING, 7", "QST_SIGRING", 7)]
    [InlineData("ARROW, 5", "ARROW", 5)]
    [InlineData("STRENGTHPOTION, 12", "STRENGTHPOTION", 12)]
    [InlineData("X,7", null, 0)]
    [InlineData("X, ", null, 0)]
    [InlineData("X", null, 0)]
    public void ItemParameter_ReadsNameAndCount(string text, string? name, int count)
    {
        var parsed = OblivionPspItemParameter.TryParse(text, out var value);

        Assert.Equal(name is not null, parsed);
        if (name is not null)
        {
            Assert.Equal(name, value.Name);
            Assert.Equal(count, value.Count);
        }
    }

    /// <summary>
    ///     Status bits per element, low bits first (LAYOUT.md 1.6): 0x40 in the first status byte is status 1 on element 3,
    ///     the first Objective; the list (1) and the Stages (2, 4) keep 0. The value is read and kept, with one C11c value
    ///     finding (every retail quest status is 0). The bit order reversed within the byte would put the 1 on element 0.
    /// </summary>
    [Fact]
    public void Status_IsReadPerElement_AndANonZeroValueIsAValueFinding()
    {
        var fixture = Write(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14));
        fixture.Block[fixture.StatusOffsets[0]] = 0x40;

        var resource = Read(fixture.Payload());

        var quest = resource.Quests[0];
        Assert.Equal((byte?)0, quest.Lists[0].Status);
        Assert.Equal((byte?)0, quest.Stages[0].Status);
        Assert.Equal((byte?)1, quest.Stages[0].Objectives[0].Status);
        Assert.Equal((byte?)0, quest.Stages[1].Status);
        Assert.Equal((byte?)0, quest.Stages[1].Objectives[0].Status);
        var finding = Assert.Single(resource.Findings);
        Assert.Equal(OblivionPspFindingClass.ValueFinding, finding.Class);
        Assert.Equal("C11c", finding.Check);
        Assert.Equal("Element 3 of the Quest at block offset 0x14 has status 1; every measured quest status is 0.",
            finding.Text);
    }

    /// <summary>
    ///     A type 5 Objective that holds a string at +0x08 is read with a CONTENT NOTE, not a value finding (C23; Measured:
    ///     2007-4-27 Quests R42's RP1_PQ4_TASK5_Achieved, K3 2007-4-27 line 128). Its string is the one the first Objective
    ///     names too.
    /// </summary>
    [Fact]
    public void TypeFiveWithAString_IsAContentNote()
    {
        var resource = Read(Write(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14, "HU1_SQ1_Achieved"))
            .Payload());

        var objective = resource.Quests[0].Stages[1].Objectives[0];
        Assert.Equal(5, objective.Type);
        Assert.Equal("HU1_SQ1_Achieved", objective.Trigger);
        Assert.Equal(resource.Quests[0].Stages[0].Objectives[0].Trigger, objective.Trigger);
        var finding = Assert.Single(resource.Findings);
        Assert.Equal(OblivionPspFindingClass.ContentNote, finding.Class);
        Assert.Equal("C23", finding.Check);
        Assert.Equal("The Objective at block offset 0x1E8 is of type 5 and holds strings at +0x08.", finding.Text);
    }

    /// <summary>
    ///     Values outside every retail domain are READ, kept as stored, and listed by check in walking order: the Quest's
    ///     name hash off by one (C12), the Stage list's +0x0C bytes (C16), a Stage fill byte (C9), a Stage element number
    ///     (C10, its status then lies past the status bytes and is null), an Objective type 7 (C23).
    /// </summary>
    [Fact]
    public void UnmeasuredValues_AreReadWithValueFindings()
    {
        var fixture = Write(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14));
        BinaryPrimitives.WriteUInt32LittleEndian(fixture.Block.AsSpan(fixture.QuestOffsets[0]), 0x7053C823);
        fixture.Block[fixture.ListOffsets[0] + 0x0C] = 0xFE;
        fixture.Block[fixture.StageOffsets[0] + 0x09] = 0x00;
        fixture.Block[fixture.StageOffsets[1] + 0x34] = 9;
        fixture.Block[fixture.ObjectiveOffsets[1] + 0x54] = 7;

        var resource = Read(fixture.Payload());

        Assert.Equal(PatchedChecks, resource.Findings.Select(static finding => finding.Check).ToArray());
        Assert.All(resource.Findings,
            static finding => Assert.Equal(OblivionPspFindingClass.ValueFinding, finding.Class));
        var quest = resource.Quests[0];
        Assert.Equal(0x7053C823u, quest.Name.StoredHash);
        Assert.Equal(0xFE, quest.Lists[0].BytesAt0C.Span[0]);
        Assert.Equal(9, quest.Stages[1].ElementNumber);
        Assert.Null(quest.Stages[1].Status);
        Assert.Equal(7, quest.Stages[1].Objectives[0].Type);
    }

    /// <summary>
    ///     C8: a null Objective pointer with a count of 1 is REFUSED (the walk cannot go on); a set pointer with a count of
    ///     0, in the type header and in a Stage, is READ with one value finding each. The near miss of the first is the
    ///     worked fixture.
    /// </summary>
    [Fact]
    public void NullPointerWithACount_IsRefused_SetPointerWithCountZero_IsAValueFinding()
    {
        var withCount = Write(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14));
        withCount.SetPairTarget(withCount.StageOffsets[1] + 0x04, NullTarget);

        Assert.Null(OblivionPspQuestReader.TryRead(withCount.Payload(), out var error));
        Assert.Equal("The Stage at block offset 0x158 has a null Objective pointer at block offset 0x15C with a count of 1.",
            error);

        var empty = Write(OblivionPspQuestFamily.H14, OneStageNoGoals());
        var stage = empty.StageOffsets[0];
        empty.SetPairTarget(0x0C, (uint)stage);
        empty.SetPairTarget(stage + 0x04, (uint)stage);

        var resource = Read(empty.Payload());

        Assert.Equal(2, resource.Findings.Count);
        Assert.All(resource.Findings, static finding => Assert.Equal("C8", finding.Check));
        Assert.Equal("The type header's Objective pointer names block offset 0x120 with a count of 0.",
            resource.Findings[0].Text);
        Assert.Equal("The Stage at block offset 0x120 points at 0x120 for its Objective records with a count of 0.",
            resource.Findings[1].Text);
        Assert.Empty(resource.Quests[0].Stages[0].Objectives);
    }

    /// <summary>
    ///     C22: a parent pointer that names another record of the parent array is READ with a value finding; one that names
    ///     no record start (one byte past the Stage) is REFUSED.
    /// </summary>
    [Fact]
    public void ParentPointers_AnotherRecordIsAFinding_NoRecordStartIsRefused()
    {
        var other = Write(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14));
        other.SetPairTarget(other.ObjectiveOffsets[1], (uint)other.StageOffsets[0]);

        var finding = Assert.Single(Read(other.Payload()).Findings);
        Assert.Equal("C22", finding.Check);
        Assert.Equal("The Objective at block offset 0x1E8 names the Stage at 0x120 as its parent; it belongs to the one at 0x158.",
            finding.Text);

        var inside = Write(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14));
        inside.SetPairTarget(inside.ObjectiveOffsets[1], (uint)inside.StageOffsets[0] + 1);

        Assert.Null(OblivionPspQuestReader.TryRead(inside.Payload(), out var error));
        Assert.Equal("The Objective at block offset 0x1E8 has a parent pointer that names no record start of the Stage array.",
            error);
    }

    /// <summary>
    ///     C7: the child runs must cover each child array; with the Stage list's count lowered from 2 to 1 the second Stage
    ///     belongs to no list and the resource is REFUSED.
    /// </summary>
    [Fact]
    public void AStageNoListNames_IsRefused()
    {
        var fixture = Write(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14));
        fixture.Block[fixture.ListOffsets[0] + 0x08] = 1;

        Assert.Null(OblivionPspQuestReader.TryRead(fixture.Payload(), out var error));
        Assert.Equal("The Stage at block offset 0x158 belongs to no Stage list.", error);
    }

    /// <summary>
    ///     Refusals before the walk: another type word (the conversation's 0x1100); a first header pointer naming 0x18, no
    ///     quest header size; a 0x10 header with neither the pair at 0xF4 nor the one at 0x100.
    /// </summary>
    [Fact]
    public void TypeWordAndFamily_AreRefusedWithTheirReasons()
    {
        var payload = Write(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14)).Payload(0x1100);
        Assert.Null(OblivionPspQuestReader.TryRead(payload, out var typeError));
        Assert.Equal("The type word is 0x1100; a quest resource holds 0x1108.", typeError);

        var header = Write(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14));
        header.SetPairTarget(0, 0x18);
        Assert.Null(OblivionPspQuestReader.TryRead(header.Payload(), out var headerError));
        Assert.Equal("The type header's first pointer names block offset 0x18; a quest type header is 0x10 or 0x14 bytes.",
            headerError);

        var neither = Write(OblivionPspQuestFamily.H10Quest248, Hu1Sq1(OblivionPspQuestFamily.H10Quest248));
        neither.RemovePair(0x100);
        Assert.Null(OblivionPspQuestReader.TryRead(neither.Payload(), out var familyError));
        Assert.Equal(
            "The type header is 0x10 bytes and no pair names block offset 0xF4 (the 236-byte Quest's status pointer) or 0x100 (the 248-byte Quest's), so no family fits.",
            familyError);
    }

    /// <summary>
    ///     A desynchronised control must be refused by the walk or the claims, not by the type word or the family choice
    ///     (the texts of <see cref="OblivionPspQuestReader" />'s refusals before the walk, which no walk or claims text
    ///     holds; these are synthetic fixtures, so no game text can hold them either).
    /// </summary>
    private static void AssertRefusedInTheWalk(string error)
    {
        Assert.DoesNotContain("type word", error, StringComparison.Ordinal);
        Assert.DoesNotContain("no family fits", error, StringComparison.Ordinal);
        Assert.DoesNotContain("a quest type header is", error, StringComparison.Ordinal);
    }

    private static OblivionPspQuestResource Read(byte[] payload)
    {
        var resource = OblivionPspQuestReader.TryRead(payload, out var error);
        Assert.Null(error);
        Assert.NotNull(resource);
        return resource;
    }

    /// <summary>The Quest of the HU1_SQ1 fixture, every Quest-level value; no finding and no container note.</summary>
    private static OblivionPspQuest AssertHu1Sq1Quest(OblivionPspQuestResource resource, int offset, int childCount,
        int elements, int zeroRun)
    {
        Assert.Empty(resource.Findings);
        Assert.Empty(resource.Container.Notes);
        var quest = Assert.Single(resource.Quests);
        Assert.Equal(0, quest.Index);
        Assert.Equal(offset, quest.BlockOffset);
        Assert.Equal(0x7053C822u, quest.Name.StoredHash);
        Assert.Equal("HU1_SQ1", quest.Name.Name);
        Assert.True(quest.Name.NameTerminated);
        Assert.Equal(32, quest.Name.Buffer.Length);
        Assert.Equal(0u, quest.SecondName.StoredHash);
        Assert.Equal(0x3EF96EC3u, quest.Title.StoredHash);
        Assert.Equal("HU1_SQ1_TITLE", quest.Title.Name);
        Assert.Equal(0u, quest.Description.StoredHash);
        Assert.Equal(string.Empty, quest.Description.Name);
        Assert.Equal(0x57913D0Cu, quest.Icon.StoredHash);
        Assert.Equal("ICON_WEYNON_PRIORY", quest.Icon.Name);
        if (zeroRun == 36)
        {
            Assert.Equal(" Been Forcibly Set", Encoding.Latin1.GetString(quest.Name.Buffer.Span.Slice(8, 18)));
            Assert.Equal("Hash Has Been Forcibly Set", quest.SecondName.Name);
        }
        else
        {
            Assert.Equal(-1, quest.Name.Buffer.Span[7..].IndexOfAnyExcept((byte)0));
            Assert.Equal(string.Empty, quest.SecondName.Name);
        }

        Assert.Equal("HU1_SQ1_Done", quest.NameAtC0);
        Assert.Null(quest.NameAtC4);
        Assert.Equal("HU1_SQ1_Start", quest.NameAtC8);
        Assert.Equal(childCount, quest.StageOrListCount);
        Assert.Equal(elements, quest.ElementCount);
        Assert.Equal(TwoZeroBytes, quest.StatusBytes.ToArray());
        Assert.Equal(2, quest.Unknown.Count);
        Assert.Equal(("Quest", 0xBC), (quest.Unknown[0].Record, quest.Unknown[0].Offset));
        Assert.Equal(FourUnwrittenBytes, quest.Unknown[0].Bytes.ToArray());
        Assert.Equal(("Quest", 0xCC), (quest.Unknown[1].Record, quest.Unknown[1].Offset));
        Assert.Equal(new byte[zeroRun], quest.Unknown[1].Bytes.ToArray());
        return quest;
    }

    /// <summary>The two Stages and two Objectives of the HU1_SQ1 fixture at the given offsets and first element number.</summary>
    private static void AssertHu1Sq1Stages(OblivionPspQuest quest, int stage0, int objective0, int stage1,
        int objective1, int firstElement, int zeroRun)
    {
        Assert.Equal(2, quest.Stages.Count);
        var first = quest.Stages[0];
        Assert.Equal(0, first.IndexInQuest);
        Assert.Equal(stage0, first.BlockOffset);
        Assert.Equal("HU1_SQ1_TASK1", first.Name);
        Assert.Equal(0x079483AFu, first.Key);
        Assert.Equal("HU1_SQ1_QL1", first.IdName);
        Assert.Equal(firstElement, first.ElementNumber);
        Assert.Equal((byte?)0, first.Status);
        var goal = Assert.Single(first.Objectives);
        Assert.Equal(0, goal.IndexInStage);
        Assert.Equal(objective0, goal.BlockOffset);
        Assert.Null(goal.Parameter);
        Assert.Equal("HU1_SQ1_Achieved", goal.Trigger);
        Assert.Equal("HU1_SQ1_Done", goal.SentWhenMet);
        Assert.Null(goal.FailTrigger);
        Assert.Null(goal.SentWhenFailed);
        Assert.Equal(0, goal.Type);
        Assert.Equal(firstElement + 1, goal.ElementNumber);
        Assert.Equal((byte?)0, goal.Status);
        Assert.Equal(new byte[zeroRun], goal.ZeroRun.ToArray());

        var second = quest.Stages[1];
        Assert.Equal(1, second.IndexInQuest);
        Assert.Equal(stage1, second.BlockOffset);
        Assert.Equal("HU1_SQ1_COMPLETELOG", second.Name);
        Assert.Equal(0x079483B0u, second.Key);
        Assert.Equal("HU1_SQ1_QL2", second.IdName);
        Assert.Equal(firstElement + 2, second.ElementNumber);
        var last = Assert.Single(second.Objectives);
        Assert.Equal(objective1, last.BlockOffset);
        Assert.Equal(5, last.Type);
        Assert.Equal(firstElement + 3, last.ElementNumber);
        Assert.Null(last.Parameter);
        Assert.Null(last.Trigger);
        Assert.Null(last.SentWhenMet);
        Assert.Null(last.FailTrigger);
        Assert.Null(last.SentWhenFailed);
    }
}
