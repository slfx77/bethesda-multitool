using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Esm.Parsing.Fallout4ScenePluginBytes;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     F4-SCENE-READ tests 1 to 5: the SCEN layout read from synthetic subrecords (Fallout 4 rules 3, 5, 6, 7, 8). Each
///     fails on today's code, which reads no SCEN into a model (no <c>Fallout4SceneReader</c> exists), and each names
///     the near miss it rules out.
/// </summary>
public sealed class Fallout4SceneReaderTests
{
    // Static fields, not array literals at the call sites (CA1861).
    private static readonly byte[] OneByteFlags = [0x05];
    private static readonly byte[] TwoByteFlags = [0x05, 0x00];
    private static readonly byte[] FourByteFlags = [0x05, 0x00, 0x00, 0x00];

    /// <summary>
    ///     Test 1. Three speaking actions stored for phases 2, 0, 0 (INAM 7, 3, 5): phases come in index order and each
    ///     action keeps its stored position, its StartPhase and its INAM. Near miss: actions renumbered by phase, which
    ///     would put an INAM 3 action first and lose the stored order.
    /// </summary>
    [Fact]
    public void Phases_ReadInIndexOrder_AndActionsKeepStoredOrderAndIndex()
    {
        var scene = Read(
            [.. Phase("First"), .. Phase("Second"), .. Phase("Third")],
            [
                .. Action(0, 7, 2, 2, U32("DATA", 0x100)),
                .. Action(3, 3, 0, 0),
                .. Action(5, 5, 0, 0)
            ]);

        Assert.Equal([0, 1, 2], scene.Phases.Select(phase => phase.Index));
        Assert.Equal(["First", "Second", "Third"], scene.Phases.Select(phase => phase.Name));
        Assert.Equal([0, 1, 2], scene.Actions.Select(action => action.Index));
        Assert.Equal([7u, 3u, 5u], scene.Actions.Select(action => action.StoredIndex!.Value));
        Assert.Equal([2u, 0u, 0u], scene.Actions.Select(action => action.StartPhase!.Value));
        Assert.Equal(
            [SceneActionType.Dialogue, SceneActionType.PlayerDialogue, SceneActionType.NpcResponse],
            scene.Actions.Select(action => action.Type));
        Assert.Equal(0x100u, scene.Actions[0].TopicFormId);
    }

    /// <summary>
    ///     Test 2. The closing ANAM ends an action: three opening and three closing ANAMs read as three actions, each
    ///     with its own fields. Near miss: six actions, every ANAM taken as a new one.
    /// </summary>
    [Fact]
    public void ClosingAnam_EndsTheAction()
    {
        var scene = Read([.. Phase("Only")],
        [
            .. Action(0, 1, 0, 0, U32("DATA", 0x201)),
            .. Action(0, 2, 0, 0, U32("DATA", 0x202)),
            .. Action(1, 3, 0, 0)
        ]);

        Assert.Equal(3, scene.Actions.Count);
        Assert.Equal([0x201u, 0x202u], scene.Actions.Take(2).Select(action => action.TopicFormId!.Value));
        Assert.Equal(SceneActionType.Package, scene.Actions[2].Type);
        Assert.Null(scene.Actions[2].TopicFormId);
    }

    /// <summary>
    ///     Test 3. The slot order is the 4CCs' (rule 8): PTOP, NTOP, NETO, QTOP to slots 0 to 3 and NPOT, NNGT, NNUT,
    ///     NQUT to 0 to 3, whatever order they are stored in. Near miss: NETO (neutral) read as the negative slot.
    /// </summary>
    [Fact]
    public void SlotTopics_FollowTheirFourCcs()
    {
        var scene = Read([.. Phase("Choice")],
        [
            .. Action(3, 1, 0, 0,
                U32("QTOP", 0x13), U32("NETO", 0x12), U32("PTOP", 0x10), U32("NTOP", 0x11),
                U32("NQUT", 0x23), U32("NPOT", 0x20), U32("NNUT", 0x22), U32("NNGT", 0x21))
        ]);

        var action = Assert.Single(scene.Actions);
        Assert.Equal([0x10u, 0x11u, 0x12u, 0x13u], action.PlayerTopicFormIds);
        Assert.Equal([0x20u, 0x21u, 0x22u, 0x23u], action.NpcTopicFormIds);
    }

    /// <summary>
    ///     Test 4. A phase FNAM of 0x05 reads 5 and walk-away at every stored width: two bytes (u16), as the master
    ///     stores all 217 phase FNAMs (phase 10 of 000A183C among them; the review's probe), and one and four bytes.
    ///     Near miss: a four-byte-only read, which returns nothing for the master's two bytes (the designer's Revision
    ///     1 helper's own defect, fixed before its counts).
    /// </summary>
    [Fact]
    public void PhaseFlags_ReadWalkAway_AtEveryStoredWidth()
    {
        var scene = Read(
            [
                .. Phase("Talk"), .. Phase("Stored", TwoByteFlags), .. Phase("Away", OneByteFlags),
                .. Phase("Wide", FourByteFlags)
            ],
            []);

        Assert.False(scene.Phases[0].IsWalkAway);
        Assert.Equal(0u, scene.Phases[0].Flags);
        Assert.Equal(5u, scene.Phases[1].Flags);
        Assert.True(scene.Phases[1].IsWalkAway);
        Assert.Equal(5u, scene.Phases[2].Flags);
        Assert.True(scene.Phases[2].IsWalkAway);
        Assert.Equal(5u, scene.Phases[3].Flags);
    }

    /// <summary>
    ///     Test 5. A phase's conditions before its first NEXT are its start conditions (rule 5), those after it its
    ///     completion conditions (rule 6). Near miss: every condition taken as a start condition.
    /// </summary>
    [Fact]
    public void Conditions_SplitAtTheFirstNext()
    {
        var scene = Read(
            [
                .. Phase("Gated",
                    start: [Ctda(58, 1, 0x700)],
                    completion: [Ctda(544, 1), Ctda(72, 1, 0x14)])
            ],
            []);

        var phase = Assert.Single(scene.Phases);
        Assert.Equal([(ushort)58], phase.StartConditions.Select(condition => condition.FunctionIndex));
        Assert.Equal([(ushort)544, (ushort)72],
            phase.CompletionConditions.Select(condition => condition.FunctionIndex));
    }

    /// <summary>The scene FNAM, then the phases, then the actions, then PNAM, as the record stores them.</summary>
    private static SceneRecord Read(IEnumerable<RawSubrecord> phases, IEnumerable<RawSubrecord> actions)
    {
        List<RawSubrecord> subrecords =
        [
            Z("EDID", "TestScene"),
            U32("FNAM", 0x20),
            .. phases,
            .. actions,
            U32("PNAM", 0x700)
        ];
        var scene = Fallout4SceneReader.Read(0x800, "TestScene", subrecords, false);
        Assert.Equal(0x20u, scene.Flags);
        Assert.Equal(0x700u, scene.QuestFormId);
        return scene;
    }
}
