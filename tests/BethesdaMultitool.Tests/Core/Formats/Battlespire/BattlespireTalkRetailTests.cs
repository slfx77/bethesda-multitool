using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     The talk of the Steam install as GAME.EXE reads it (BattlespireTalkInstall), against figures measured before the
///     code by three independent readings: the read and its verifier (TestOutput/matrix-plan-20261116/BS-TALK/read/
///     READ.md, verify/VERIFY.md) and BS-TALK-VIEW's own Python model (measure/m4_pins.py, m6_chain.py, out files beside
///     them). A figure only BS-TALK-VIEW's model gives (its walk's scope) says so.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BattlespireTalkRetailTests
{
    private static readonly string[] HangCodes = ["CF4A91", "MA3A91", "MA5A91", "MA6A91", "MA6B61"];

    private static readonly string[] NoWriter =
    [
        "CallToView", "DohtAmulet", "GatanasName", "GemReady", "ImagoAlly", "Journal", "RathineName", "TalchelmDone",
        "TalchelmMad", "WonshalaName", "ZenaideName"
    ];

    private static readonly string[] SkPartTwo = ["SK2A1A", "SK2A1B", "SK2A1C", "SK2A1D"];

    private static readonly string[] Sk1Starts =
    [
        "SK1A42", "SK1A31", "SK1A21", "SK1A61", "SK1A13", "SK1A11", "SK1A12", "SK1A22", "SK1A23", "SK1A31", "SK1A41",
        "SK1A42", "SK1A43", "SK1A61"
    ];

    /// <summary>
    ///     The talkers and files: 478 STRU 0x6C records (464 under a FLAD, 14 under an OBJD), 72 prefixes asked for, 75
    ///     conversations (distinct file pairs), ZN1B for both sexes, none for 031, CF5 and DM3 (READ 3.1 and 3.3, VERIFY
    ///     1 and 8, m4). Near misses: ZN1F or ZN1M chosen (the first match), the static table's 28 prefixes left out.
    /// </summary>
    [Fact]
    public async Task Steam_HoldsTheMeasuredTalkersAndFiles()
    {
        var install = await ReadAsync();

        Assert.Equal(478, install.Talkers.Count);
        Assert.Equal(464, install.Talkers.Count(static talker => talker.Owner == "FLAD"));
        Assert.Equal(72, install.Prefixes.Count);
        Assert.Equal(75, install.Conversations.Count);
        Assert.Equal("ZN1B.TXT", install.ConversationOf("ZN1", 'M')!.CheckName);
        Assert.Equal("ZN1B.TXT", install.ConversationOf("ZN1", 'F')!.CheckName);
        Assert.Null(install.ConversationOf("031", 'M'));
        Assert.Null(install.ConversationOf("CF5", 'M'));
        Assert.Null(install.ConversationOf("DM3", 'M'));
        Assert.Equal("Scamp Oathkin", install.ConversationOf("SK1", 'M')!.Title);
    }

    /// <summary>
    ///     The starts and steps of every conversation (each its own walk; m4): 634 starts, 428 open a conversation, 205
    ///     show a status line, 1 names a code no line holds (VM3B's 11-20 row, VM3A22: READ 5, VERIFY 6); 795 steps,
    ///     1,548 replies offered, 5 steps that hang (VERIFY 2.1's codes), 22 whose walk reads past the file. Near misses:
    ///     a missing start for a status line, a sixth hang (a walk that also stops on a line of tabs).
    /// </summary>
    [Fact]
    public async Task Steam_StartsAndStepsAsTheGameWalksThem()
    {
        var install = await ReadAsync();
        var starts = install.Conversations.SelectMany(static conversation => conversation.Starts).ToList();
        var steps = install.Conversations.SelectMany(static conversation => conversation.Steps).ToList();

        Assert.Equal(634, starts.Count);
        Assert.Equal(428, starts.Count(static start => start.Outcome == BattlespireTalkStartOutcome.Conversation));
        Assert.Equal(205, starts.Count(static start => start.Outcome == BattlespireTalkStartOutcome.StatusLine));
        var missing = Assert.Single(starts, static start => start.Outcome == BattlespireTalkStartOutcome.Missing);
        Assert.Equal(("VM3A22", "11-20"), (missing.Code, missing.Label));
        Assert.Equal(795, steps.Count);
        Assert.Equal(1548, steps.Sum(static step => step.Replies.Count));
        Assert.Equal(HangCodes, steps.Where(static step => step.End == BattlespireTalkStepEnd.Hang)
            .Select(static step => step.Code).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(22, steps.Count(static step => step.End == BattlespireTalkStepEnd.PastFile));
        Assert.Equal(Sk1Starts, install.ConversationOf("SK1", 'M')!.Starts.Select(static start => start.Code));
    }

    /// <summary>
    ///     The defects VERIFY names, as this model draws them: SK2A11 offers SK2A1A to SK2A1D only (SK2A1D's GoTo cell
    ///     holds line breaks); KA1A71 offers one misread reply, "Kill AND Drop 20_9260", going to KA1A7B; WR1A2D runs
    ///     "TRUE" from line 17; DN1A9A sets DN1A9B (the next line's first word) and runs MONSTERWANDER 120 from line 22
    ///     (VERIFY 2.3); and m6's: ZN1A8A runs TELEPORT alone (its "AND Summon VM_2" swallowed). Each step is reached by
    ///     its talker's walk (m9); DN1A91 only by the female player's (DN1F.TXT's first talkcheck line starts it, DN1M's
    ///     starts DN1A01). Near misses: the spreadsheet's rows (SK2A1E on), the stored cells' actions, DN1A91 looked for
    ///     in the male conversation.
    /// </summary>
    [Fact]
    public async Task Steam_TheDefectsReadAsTheGameReadsThem()
    {
        var install = await ReadAsync();

        Assert.Equal(SkPartTwo, Step(install, "SK2", "SK2A11").Replies.Select(static reply => reply.Replycode));
        var misread = Assert.Single(Step(install, "KA1", "KA1A71").Replies);
        Assert.Equal(("Kill AND Drop 20_9260", BattlespireTalkGoToKind.Step, "KA1A7B"),
            (misread.Text, misread.GoTo.Kind, misread.GoTo.Cell));
        var wraith = Step(install, "WR1", "WR1A21").Replies.Single(static reply => reply.Replycode == "WR1A2D");
        Assert.Equal(("TRUE", 17), (wraith.Action.Cell, wraith.Action.CellLine));
        Assert.Null(Assert.Single(wraith.Action.Calls).Verb);
        var dagon = Step(install, "DN1", "DN1A91", 'F').Replies.Single(static reply => reply.Replycode == "DN1A9A");
        Assert.Equal(("DN1A9B", 22), (dagon.Set!.Flag, dagon.Set.FlagLine));
        var wander = Assert.Single(dagon.Action.Calls);
        Assert.Equal((BattlespireTalkVerb.MonsterWander, 120, 22),
            (wander.Verb, wander.First.Value, dagon.Action.CellLine));
        Assert.DoesNotContain(install.ConversationOf("DN1", 'M')!.Steps,
            static step => string.Equals(step.Code, "DN1A91", StringComparison.OrdinalIgnoreCase));
        var zenaide = Step(install, "ZN1", "ZN1A81").Replies.Single(static reply => reply.Replycode == "ZN1A8A");
        Assert.Equal(BattlespireTalkVerb.Teleport, Assert.Single(zenaide.Action.Calls).Verb);
    }

    /// <summary>
    ///     The flag census: 136 flags tested; the 11 READ lists with no writer at all (READ 7.3, VERIFY 8); XivEnemy written
    ///     only by XM1A6B, a reply no step offers (m4); SkelServe forced to 0 by the game. Near misses: a twelfth name
    ///     (a source missed), XivEnemy counted as offered.
    /// </summary>
    [Fact]
    public async Task Steam_FlagsAreTestedAndWrittenAsMeasured()
    {
        var install = await ReadAsync();
        var tested = install.Flags.Values.Where(static flag => flag.Tested > 0).ToList();

        Assert.Equal(136, tested.Count);
        Assert.Equal(NoWriter.Order(StringComparer.OrdinalIgnoreCase),
            tested.Where(static flag => flag.Sources.Count == 0).Select(static flag => flag.Name)
                .Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
        var xiv = install.Flags[BattlespireTalkText.Hash("XivEnemy")];
        Assert.Equal(new BattlespireTalkFlagSource(BattlespireTalkFlagSourceKind.UnofferedReply, "XM1T.TXT", "XM1A6B"),
            Assert.Single(xiv.Sources));
        Assert.Contains(install.Flags[BattlespireTalkText.Hash("SkelServe")].Sources,
            static source => source.Kind == BattlespireTalkFlagSourceKind.ForcedOff);
    }

    private static BattlespireTalkStep Step(BattlespireTalkInstall install, string prefix, string code, char sex = 'M')
    {
        return install.ConversationOf(prefix, sex)!.Steps.First(step =>
            string.Equals(step.Code, code, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<BattlespireTalkInstall> ReadAsync()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("Battlespire (GAMEDATA)"));
        var cancellationToken = TestContext.Current.CancellationToken;
        return await Task.Run(() => BattlespireTalkInstall.Read(gameData!, cancellationToken), cancellationToken);
    }
}
