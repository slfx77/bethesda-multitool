using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Daggerfall.DaggerfallQbnFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     The faces a quest's face actions may draw (op 55 add npc face, op 63 add foe face), on synthetic programs: every
///     candidate the game may pick at run time, narrowed only by what the program states (the NPC's sex, a kind -1
///     NPC's faction; both narrowings inferred from the record fields, not traced in FALL.EXE), from the sheets the
///     format notes read (FACE{f}{r}I0, set 2f + r; KIDS00I0 record f + 2r). Each test carries the near miss a
///     plausible wrong rule would pass.
/// </summary>
public class DaggerfallQuestFacesTests
{
    /// <summary>
    ///     A quest with one face action per case: #0 P0, a woman of FACTION.TXT faction 40; #1 P1, a man of faction
    ///     514; #2 P2, a FACTION.TXT individual of either sex; #3 P3, both sex flags set, faction 515; #4 F0, a foe; #5
    ///     slot 1 naming NPC 9, which the program lacks.
    /// </summary>
    internal static DaggerfallQuestView FacesQuest()
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Npc] =
            [
                Npc(0, 0x0201, -1, 40, Hash("healer")), Npc(1, 0x0401, -1, 514, Hash("child")),
                Npc(2, 0x0001, -8, 393, Hash("lord")), Npc(3, 0x0601, -1, 515, Hash("near"))
            ],
            [DaggerfallQbnSection.Foe] = [Foe(0, 0x8C, 1, Hash("priest"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(55, 2, -1, Reference(9, 0), Reference(3, 0)),
                ActionRecord(55, 2, -1, Reference(9, 0), Reference(3, 1)),
                ActionRecord(55, 2, -1, Reference(9, 0), Reference(3, 2)),
                ActionRecord(55, 2, -1, Reference(9, 0), Reference(3, 3)),
                ActionRecord(63, 2, -1, Reference(9, 0), Reference(7, 0)),
                ActionRecord(55, 2, -1, Reference(9, 0), Reference(3, 9))
            ]
        };
        return DaggerfallQuestView.Build(DaggerfallQuestFile.Create("TEST0055", null, Build(sections)));
    }

    private static string Sheets(DaggerfallQuestFace face)
    {
        return string.Join(" ", face.Sheets);
    }

    private static string Kids(DaggerfallQuestFace face)
    {
        return string.Join(" ", face.Candidates.Where(candidate => candidate.Sheet == "KIDS00I0.CIF")
            .Select(candidate => candidate.Record));
    }

    /// <summary>
    ///     The sheet of a sex and race byte is FACE{f}{r}I0, f the sex (1 female): set 2f + r. ⛔ Near miss: 2r + f,
    ///     which gives FACE01I0 for a woman of race byte 0.
    /// </summary>
    [Fact]
    public void FaceSheet_IsSet2FPlusR_TheSexFirst()
    {
        Assert.Equal("FACE00I0.CIF", DaggerfallQuestFaces.FaceSheet(DaggerfallQuestFaceSex.Male, 0));
        Assert.Equal("FACE01I0.CIF", DaggerfallQuestFaces.FaceSheet(DaggerfallQuestFaceSex.Male, 1));
        Assert.Equal("FACE10I0.CIF", DaggerfallQuestFaces.FaceSheet(DaggerfallQuestFaceSex.Female, 0));
        Assert.Equal("FACE11I0.CIF", DaggerfallQuestFaces.FaceSheet(DaggerfallQuestFaceSex.Female, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DaggerfallQuestFaces.FaceSheet(DaggerfallQuestFaceSex.Male, 2));
    }

    /// <summary>
    ///     The five sheets a face action draws from, ignoring case; ARENA2's other face sheets (FACE02I0..FACE17I0) and
    ///     a movie are not. ⛔ Near miss: any FACE*.CIF.
    /// </summary>
    [Fact]
    public void IsFaceSheet_KnowsTheFiveSheetsOnly()
    {
        Assert.True(DaggerfallQuestFaces.IsFaceSheet("face10i0.cif"));
        Assert.True(DaggerfallQuestFaces.IsFaceSheet("KIDS00I0.CIF"));
        Assert.False(DaggerfallQuestFaces.IsFaceSheet("FACE02I0.CIF"));
        Assert.False(DaggerfallQuestFaces.IsFaceSheet("ANIM0007.VID"));
        Assert.False(DaggerfallQuestFaces.IsFaceSheet(null));
    }

    /// <summary>
    ///     A woman of faction 40 may show any of FACE10I0's and FACE11I0's ten images, never a man's sheet or a
    ///     child's: 20 candidates, FACE10I0 0..9 then FACE11I0 0..9, labeled by her display name (P0: neither text nor
    ///     game data names her here). ⛔ Near misses: a sex-blind rule
    ///     (40 candidates, FACE00I0 first), and KIDS00I0 offered to a stated faction other than 514.
    /// </summary>
    [Fact]
    public void Of_AStatedSexAndFaction_KeepOnlyThatSexsFaceSheets()
    {
        var faces = DaggerfallQuestFaces.Of(FacesQuest());

        var healer = faces[0];
        Assert.Equal((0, 55), (healer.ActionIndex, healer.Opcode));
        Assert.Equal("P0", healer.TargetLabel);
        Assert.Equal(0, Assert.IsType<DaggerfallQbnNpc>(healer.Target).Index);
        Assert.Equal(DaggerfallQuestFaceChildren.No, healer.Children);
        Assert.Equal("FACE10I0.CIF FACE11I0.CIF", Sheets(healer));
        Assert.Equal(20, healer.Candidates.Count);
        Assert.Equal(new DaggerfallQuestFaceCandidate("FACE10I0.CIF", 0, DaggerfallQuestFaceSex.Female, 0),
            healer.Candidates[0]);
        Assert.Equal(new DaggerfallQuestFaceCandidate("FACE11I0.CIF", 9, DaggerfallQuestFaceSex.Female, 1),
            healer.Candidates[^1]);
        Assert.Equal(Enumerable.Range(0, 10), healer.Candidates.Take(10).Select(candidate => candidate.Record));

        // Both flags set: the game tests 0x200 first, so a woman; faction 515 is not the children's.
        var near = faces[3];
        Assert.Equal<DaggerfallQuestFaceSex>([DaggerfallQuestFaceSex.Female], near.Sexes);
        Assert.Equal("FACE10I0.CIF FACE11I0.CIF", Sheets(near));
    }

    /// <summary>
    ///     A man of faction 514 (Children) takes KIDS00I0 records 0 and 2 (f + 2r: f 0, r 0 or 1) and no FACE sheet.
    ///     ⛔ Near misses: records 0 and 1 (2f + r, the FACE sheets' order), and FACE sheets for a faction-blind rule.
    /// </summary>
    [Fact]
    public void Of_AChildOfFaction514_TakesKidsRecordsFPlus2R()
    {
        var child = DaggerfallQuestFaces.Of(FacesQuest())[1];

        Assert.Equal(DaggerfallQuestFaceChildren.Yes, child.Children);
        Assert.Equal("KIDS00I0.CIF", Sheets(child));
        Assert.Equal("0 2", Kids(child));
        Assert.All(child.Candidates, candidate => Assert.Equal(DaggerfallQuestFaceSex.Male, candidate.Sex));
        Assert.Equal<int>([0, 1], child.Candidates.Select(candidate => candidate.RaceByte));
    }

    /// <summary>
    ///     An individual of either sex leaves both the sex and the faction to the game: the four FACE sheets (40
    ///     images), then KIDS00I0's four records in record order, 44 in all. A slot naming no NPC of the program states
    ///     nothing either. ⛔ Near miss: an individual assumed never to be a child (40), or the sex assumed male (22).
    /// </summary>
    [Fact]
    public void Of_AnUnstatedSexAndFaction_OfferEveryFaceSheetAndKidsRecord()
    {
        var faces = DaggerfallQuestFaces.Of(FacesQuest());

        var lord = faces[2];
        Assert.Equal(DaggerfallQuestFaceChildren.Unstated, lord.Children);
        Assert.Equal("FACE00I0.CIF FACE01I0.CIF FACE10I0.CIF FACE11I0.CIF KIDS00I0.CIF", Sheets(lord));
        Assert.Equal(44, lord.Candidates.Count);
        Assert.Equal("0 1 2 3", Kids(lord));

        var missing = faces[5];
        Assert.Null(missing.Target);
        Assert.Equal(DaggerfallQuestFaceChildren.Unstated, missing.Children);
        Assert.Equal(44, missing.Candidates.Count);
    }

    /// <summary>
    ///     A foe is a Monster object, so FACE sheets only, of either sex: 40 candidates and no KIDS00I0, whether op 63
    ///     names it or op 55 does (no retail quest has the latter). ⛔ Near misses: the op 55 rule for op 63's foe, and
    ///     a rule keyed on the opcode alone, which offers KIDS00I0 to a foe op 55 names (44 candidates).
    /// </summary>
    [Fact]
    public void Of_AFoesFace_IsAFaceSheetOfEitherSex()
    {
        var foe = DaggerfallQuestFaces.Of(FacesQuest())[4];

        Assert.Equal((4, 63), (foe.ActionIndex, foe.Opcode));
        Assert.Equal("F0", foe.TargetLabel);
        Assert.Equal(DaggerfallQuestFaceChildren.No, foe.Children);
        Assert.Equal("FACE00I0.CIF FACE01I0.CIF FACE10I0.CIF FACE11I0.CIF", Sheets(foe));
        Assert.Equal(40, foe.Candidates.Count);

        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Foe] = [Foe(0, 0x8C, 1, Hash("priest"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] = [ActionRecord(55, 2, -1, Reference(9, 0), Reference(7, 0))]
        };
        var named = Assert.Single(DaggerfallQuestFaces.Of(
            DaggerfallQuestView.Build(DaggerfallQuestFile.Create("TEST0058", null, Build(sections)))));

        Assert.Equal(55, named.Opcode);
        Assert.IsType<DaggerfallQbnFoe>(named.Target);
        Assert.Equal(DaggerfallQuestFaceChildren.No, named.Children);
        Assert.Equal("FACE00I0.CIF FACE01I0.CIF FACE10I0.CIF FACE11I0.CIF", Sheets(named));
        Assert.Equal(40, named.Candidates.Count);
    }

    /// <summary>A quest without a face action has none, and a quest without a program none either.</summary>
    [Fact]
    public void Of_NoFaceAction_NoFaces()
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] = [ActionRecord(60, 2, -1, Reference(9, 0), Immediate(19))]
        };

        Assert.Empty(DaggerfallQuestFaces.Of(
            DaggerfallQuestView.Build(DaggerfallQuestFile.Create("TEST0056", null, Build(sections)))));
        Assert.Empty(DaggerfallQuestFaces.Of(
            DaggerfallQuestView.Build(DaggerfallQuestFile.Create("TEST0057", null, []))));
    }
}
