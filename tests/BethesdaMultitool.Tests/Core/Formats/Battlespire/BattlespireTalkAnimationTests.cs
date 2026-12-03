using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     Which clips a conversation's talk screen plays (BS-DIALOGUE-SPRITE, BattlespireTalkAnimation): a spawn marker's
///     monster by the kind of its first STRU 0x6A record (its dword minus 1), a marker with no such record by its
///     level's four random kinds, any other talker by its prefix's letters; the conversation shows the code most
///     talkers use, a tie going to its prefix's letters (ours). Synthetic levels (Bs6TestLevelBuilder) and the dialogue
///     fixtures' two talk files, renamed to each test's prefix.
/// </summary>
public sealed class BattlespireTalkAnimationTests
{
    private static readonly string[] RandomRowThree = ["GH", "MD", "SN", "WR"];

    /// <summary>
    ///     A <c>MONSTER2.BSI</c> marker whose first 0x6A dword is 3 talks with kind 2's code, DR (the strings at
    ///     0xF1C86), though its prefix is KA1. Near misses: no decrement (SD), the last 0x6A record (5: SN), the
    ///     prefix's letters (KA, which has no clips).
    /// </summary>
    [Fact]
    public void AMarkersMonsterTalksWithItsKind()
    {
        var level = Level("L2.BS6", static builder => builder.AddFlatWithStructs(640, "MONSTER2.BSI", (0, 0, 0),
            (BattlespireTalkInstall.TalkerKind, "ka1\0"u8.ToArray()),
            (BattlespireTalkAnimation.KindRecord, Bs6TestLevelBuilder.Value(3)),
            (BattlespireTalkAnimation.KindRecord, Bs6TestLevelBuilder.Value(5))));

        var animation = Single("KA1", level);

        Assert.Equal(3, BattlespireTalkAnimation.KindRecordsOf(level)[640]);
        Assert.Equal(new BattlespireTalkAnimationCode("DR", 1, BattlespireTalkAnimationReason.Kind),
            Assert.Single(animation.Codes));
        Assert.Equal("DR", animation.Shown);
    }

    /// <summary>
    ///     A marker with no 0x6A record on L3 may be any of row 3's kinds at 0xE80A1: SN, GH, WR or MD, each counted
    ///     once; with no tie-breaking prefix letter, ordinal order shows GH. Near miss: one kind guessed.
    /// </summary>
    [Fact]
    public void AMarkerWithNoKindIsItsRowsFourKinds()
    {
        var level = Level("L3.BS6", static builder => builder.AddFlatWithStructs(640, "monster1", (0, 0, 0),
            (BattlespireTalkInstall.TalkerKind, "dg1\0"u8.ToArray())));

        var animation = Single("DG1", level);

        Assert.Equal(RandomRowThree, animation.Codes.Select(static code => code.Code));
        Assert.All(animation.Codes, static code =>
            Assert.Equal((1, BattlespireTalkAnimationReason.RandomKind), (code.Talkers, code.Reason)));
    }

    /// <summary>
    ///     A dword of 0 (the game's "Invalid monster override") and one past the table (17) give no code, never a
    ///     guess: the conversation has none.
    /// </summary>
    [Fact]
    public void ARefusedKindGivesNoCode()
    {
        var level = Level("L2.BS6", static builder => builder
            .AddFlatWithStructs(640, "monster1", (0, 0, 0), (BattlespireTalkInstall.TalkerKind, "ka2\0"u8.ToArray()),
                (BattlespireTalkAnimation.KindRecord, Bs6TestLevelBuilder.Value(0)))
            .AddFlatWithStructs(641, "monster1", (0, 0, 0), (BattlespireTalkInstall.TalkerKind, "ka2\0"u8.ToArray()),
                (BattlespireTalkAnimation.KindRecord, Bs6TestLevelBuilder.Value(17))));

        var install = BattlespireTalkInstall.Build(Texts("KA2"), [level], TestContext.Current.CancellationToken);

        Assert.Empty(BattlespireTalkAnimation.Census(install, [level]));
        Assert.Null(BattlespireTalkAnimation.None.Shown);
        Assert.Null(BattlespireTalkAnimation.None.Words(BattlespireDialogueFixtures.Strings));
    }

    /// <summary>
    ///     A FLAD that is no marker (<c>monster3</c>) and an OBJD talk with their prefix's letters, upper-cased: ch1
    ///     gives CH, gv1 GV. Near miss: monster3 read as a marker (no code).
    /// </summary>
    [Fact]
    public void AnyOtherTalkerUsesItsPrefix()
    {
        var level = Level("L1.BS6", static builder => builder
            .AddObjectWithStruct(450, 0, (0, 0, 0), (0, 0, 0), BattlespireTalkInstall.TalkerKind, "gv1\0"u8.ToArray())
            .AddFlatWithStructs(579, "monster3", (0, 0, 0), (BattlespireTalkInstall.TalkerKind, "ch1\0"u8.ToArray())));

        Assert.Equal("CH", Single("CH1", level).Shown);
        Assert.Equal(BattlespireTalkAnimationReason.Prefix, Single("CH1", level).Codes[0].Reason);
        Assert.Equal("GV", Single("GV1", level).Shown);
    }

    /// <summary>
    ///     The code most talkers use is shown: two ML markers and one DL under DL2 show ML (not the prefix's DL), the
    ///     other listed after it; a tie (one SR, one DS under SR3) goes to the prefix's letters, SR. Near misses: the
    ///     prefix rule (DL), ordinal order for the tie (DS).
    /// </summary>
    [Fact]
    public void TheMostUsedCodeIsShownATieGoesToThePrefix()
    {
        var mix = Level("L7.BS6", static builder => builder
            .AddFlatWithStructs(1, "monster1", (0, 0, 0), (BattlespireTalkInstall.TalkerKind, "dl2\0"u8.ToArray()),
                (BattlespireTalkAnimation.KindRecord, Bs6TestLevelBuilder.Value(15)))
            .AddFlatWithStructs(2, "monster1", (0, 0, 0), (BattlespireTalkInstall.TalkerKind, "dl2\0"u8.ToArray()),
                (BattlespireTalkAnimation.KindRecord, Bs6TestLevelBuilder.Value(16)))
            .AddFlatWithStructs(3, "monster2", (0, 0, 0), (BattlespireTalkInstall.TalkerKind, "dl2\0"u8.ToArray()),
                (BattlespireTalkAnimation.KindRecord, Bs6TestLevelBuilder.Value(15))));
        var tie = Level("L6.BS6", static builder => builder
            .AddFlatWithStructs(1, "monster1", (0, 0, 0), (BattlespireTalkInstall.TalkerKind, "sr3\0"u8.ToArray()),
                (BattlespireTalkAnimation.KindRecord, Bs6TestLevelBuilder.Value(14)))
            .AddFlatWithStructs(2, "monster1", (0, 0, 0), (BattlespireTalkInstall.TalkerKind, "sr3\0"u8.ToArray()),
                (BattlespireTalkAnimation.KindRecord, Bs6TestLevelBuilder.Value(13))));

        var mixed = Single("DL2", mix);
        var tied = Single("SR3", tie);

        Assert.Equal(("ML", 2), (mixed.Codes[0].Code, mixed.Codes[0].Talkers));
        Assert.Equal(("DL", 1), (mixed.Codes[1].Code, mixed.Codes[1].Talkers));
        Assert.Equal("SR", tied.Shown);
        Assert.Equal("SR; also DS", tied.Words(BattlespireDialogueFixtures.Strings));
    }

    /// <summary>
    ///     A conversation no placed talker opens takes its static row's code (DR4: row 4's (2, "DR4"), kind 2, DR) with
    ///     no talker. Near miss: no code.
    /// </summary>
    [Fact]
    public void AStaticRowGivesItsKindsCode()
    {
        var install = BattlespireTalkInstall.Build(Texts("DR4"), [], TestContext.Current.CancellationToken);

        var animation = Assert.Single(BattlespireTalkAnimation.Census(install, [])).Value;

        Assert.Equal(new BattlespireTalkAnimationCode("DR", 0, BattlespireTalkAnimationReason.Static),
            Assert.Single(animation.Codes));
    }

    /// <summary>The dialogue fixtures' talkcheck file and table under a prefix's names (B and T).</summary>
    private static List<(string Name, byte[] Bytes)> Texts(string prefix)
    {
        return
        [
            (prefix + "B.TXT", BattlespireTalkText.Bytes(BattlespireDialogueFixtures.Check)),
            (prefix + "T.TXT", BattlespireTalkText.Bytes(BattlespireDialogueFixtures.Table))
        ];
    }

    private static Bs6File Level(string name, Action<Bs6TestLevelBuilder> fill)
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("block");
        fill(builder);
        return Bs6File.Parse(builder.Build(), name);
    }

    /// <summary>The animation of the one conversation a prefix's two files make, over one level.</summary>
    private static BattlespireTalkAnimation Single(string prefix, Bs6File level)
    {
        var install = BattlespireTalkInstall.Build(Texts(prefix), [level], TestContext.Current.CancellationToken);
        var conversation = Assert.Single(install.Conversations);
        return BattlespireTalkAnimation.Census(install, [level])[conversation];
    }
}
