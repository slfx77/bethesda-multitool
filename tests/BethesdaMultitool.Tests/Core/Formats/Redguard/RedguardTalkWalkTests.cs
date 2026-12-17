using BethesdaMultitool.Core.Formats.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     What an answer of a Redguard conversation leads to, over short scripts (<see cref="RedguardTalkProgram" />)
///     whose outcome can be read off them: the conditions of each line, where branches meet, and how a talk ends.
/// </summary>
public sealed class RedguardTalkWalkTests
{
    /// <summary>Each way of a branch has its condition; where the two meet again there is none.</summary>
    [Fact]
    public void Branch_GivesEachWayItsCondition_UntilTheyMeet()
    {
        AssertReply("""
            if questdone = 1 -> 3
            RTX('aaaa')
            goto -> 4
            RTX('bbbb')
            RTXp('cccc')
            menuNew()
            """,
            "aaaa me when questdone = 1", "bbbb me when questdone <> 1", "cccc player", "menu 5");
    }

    /// <summary>The way a condition does not hold is written with the opposite comparison.</summary>
    [Theory]
    [InlineData("x = 1", "x <> 1")]
    [InlineData("x <> 1", "x = 1")]
    [InlineData("HaveItem(2) < 100", "HaveItem(2) >= 100")]
    [InlineData("x >= 1", "x < 1")]
    [InlineData("x > 1", "x <= 1")]
    [InlineData("x <= 1", "x > 1")]
    [InlineData("x = 1 and y = 2", "not (x = 1 and y = 2)")]
    [InlineData("x = 1 or y <> 2", "not (x = 1 or y <> 2)")]
    public void FalseSide_IsTheOppositeCondition(string condition, string opposite)
    {
        AssertReply($"""
            if {condition} -> 3
            RTX('aaaa')
            goto -> 4
            RTX('bbbb')
            menuNew()
            """,
            $"aaaa me when {condition}", $"bbbb me when {opposite}", "menu 4");
    }

    /// <summary>
    ///     A chain of comparisons of one variable is shortened to the last one where it says all the earlier ones say,
    ///     and only there: something spoken between two comparisons keeps them both.
    /// </summary>
    [Fact]
    public void Chain_IsShortenedToTheValueThatHolds()
    {
        AssertReply("""
            if part = 1 -> 3
            RTX('aaaa')
            goto -> 8
            if part = 2 -> 6
            RTX('bbbb')
            goto -> 8
            if part > 5 -> 8
            RTX('cccc')
            menuNew()
            """,
            "aaaa me when part = 1", "bbbb me when part = 2",
            "cccc me when part <> 1 / part <> 2 / part > 5", "menu 8");
        AssertReply("""
            if part = 1 -> 2
            goto -> 5
            RTX('aaaa')
            if part = 2 -> 5
            RTX('bbbb')
            menuNew()
            """,
            "aaaa me when part <> 1", "bbbb me when part <> 1 / part = 2", "menu 5");
    }

    /// <summary>
    ///     A local variable keeps its value on the way, so a later comparison is decided by the first. One that the
    ///     answer or the part that runs every frame writes is not, nor is a flag other scripts can set.
    /// </summary>
    [Theory]
    [InlineData("local1", "Wait(1)", true)]
    [InlineData("local1", "local2 = 4", true)]
    [InlineData("local1", "local1 = 2", false)]
    [InlineData("local1", "local1++", false)]
    [InlineData("guardseen", "Wait(1)", false)]
    public void SecondComparison_IsDecidedByTheFirst_OnlyForALocalNothingWrites(string name, string between,
        bool decided)
    {
        string[] undecided = decided ? [] : [$"bbbb me when {name} = 1 / {name} = 2"];
        AssertReply($"""
            if {name} = 1 -> 4
            {between}
            if {name} = 2 -> 5
            goto -> 4
            RTX('bbbb')
            menuNew()
            """,
            [.. undecided, $"bbbb me when {name} <> 1", "menu 5"]);
    }

    /// <summary>What the part that runs every frame writes can change between two comparisons.</summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(3, 3)]
    public void SecondComparison_IsNotDecided_WhenTheEveryFramePartWritesTheLocal(int start, int lines)
    {
        var walk = new RedguardTalkWalk(RedguardTalkProgram.Read("""
            gosub -> 2
            endint
            local1 = 2
            if local1 = 1 -> 6
            if local1 = 2 -> 7
            RTX('aaaa')
            RTX('bbbb')
            menuNew()
            """), start);

        Assert.Equal(lines, walk.Follow(3).Lines.Count);
    }

    /// <summary>A subroutine is followed at each call and comes back to its own caller.</summary>
    [Fact]
    public void Gosub_IsFollowedAtEachCall()
    {
        AssertReply("""
            gosub -> 5
            RTXp('aaaa')
            gosub -> 5
            menuNew()
            end -> 4
            if tone = 0 -> 7
            RTX('bbbb')
            return
            """,
            "bbbb me when tone = 0", "aaaa player", "bbbb me when tone = 0", "menu 3");
    }

    /// <summary>
    ///     <c>end</c> ends the talk once the player is free. Before that it only waits a frame, unless the script
    ///     stands at its target; a place it only comes back to after a menu is not one it stands at.
    /// </summary>
    [Theory]
    [InlineData("player.lockoutPlayer(0)", "end -> 3", "over")]
    [InlineData("lockoutPlayer(1)", "end -> 3", "menu 4")]
    [InlineData("Wait(1)", "end -> 3", "menu 4")]
    [InlineData("Wait(1)", "end -> 4", "menu 4")]
    [InlineData("Wait(1)", "end -> 5", "over")]
    [InlineData("Wait(1)", "endint", "over")]
    [InlineData("Wait(1)", "return", "over")]
    public void End_IsOverOrTheNextFrame(string before, string end, string expected)
    {
        AssertReply($"""
            RTX('aaaa')
            {before}
            {end}
            Wait(2)
            menuNew()
            if near = 1 -> 7
            if far = 1 -> 3
            end -> 5
            """,
            "aaaa me", expected);
    }

    /// <summary>A freed player stays free, through a subroutine too, until the script holds them again.</summary>
    [Theory]
    [InlineData("gosub -> 4", "over")]
    [InlineData("player.lockoutPlayer(1)", "menu 3")]
    public void Release_LastsUntilThePlayerIsHeldAgain(string between, string expected)
    {
        AssertReply($"""
            player.lockoutPlayer(0)
            {between}
            end -> 3
            menuNew()
            return
            """,
            expected);
    }

    /// <summary>Every way a script speaks a line, and who speaks it.</summary>
    [Theory]
    [InlineData("RTX('abcd')", "abcd me")]
    [InlineData("@RTX('abcd')", "abcd me")]
    [InlineData("me.RTX('abcd')", "abcd me")]
    [InlineData("rtxAnim('abcd', anim_talk1, 0, 0)", "abcd me")]
    [InlineData("RTXp('abcd')", "abcd player")]
    [InlineData("RTXpAnim('abcd', anim_talk1, 0, 0)", "abcd player")]
    [InlineData("player.RTX('abcd')", "abcd player")]
    [InlineData("\"coyle\".RTX('abcd')", "abcd coyle")]
    [InlineData("@\"tough_one\".rtxAnim('abcd', anim_talk1, 0, 0)", "abcd tough_one")]
    [InlineData("menuAddItem('abcd', local1, 0)", null)]
    public void SpokenLine_HasItsSpeaker(string instruction, string? line)
    {
        AssertReply($"""
            {instruction}
            menuNew()
            """,
            line is null ? ["menu 1"] : [line, "menu 1"]);
    }

    /// <summary>The target of a result branch is the way that result leads.</summary>
    [Theory]
    [InlineData("goto")]
    [InlineData("gosub")]
    public void ResultBranch_LeadsToItsTargetOnThatResult(string kind)
    {
        AssertReply($"""
            on err_not_found {kind} -> 3
            RTX('aaaa')
            menuNew()
            RTX('bbbb')
            {(kind == "goto" ? "goto -> 2" : "return")}
            """,
            kind == "goto"
                ? ["aaaa me when not err_not_found", "bbbb me when err_not_found", "menu 2"]
                : ["bbbb me when err_not_found", "aaaa me", "menu 2"]);
    }

    /// <summary>Two ways to end: each with the conditions that lead there, in script order.</summary>
    [Fact]
    public void Ends_AreListedWithTheirWays()
    {
        AssertReply("""
            if gold < 100 -> 4
            RTX('aaaa')
            lockoutPlayer(0)
            end -> 0
            menuNew()
            """,
            "aaaa me when gold < 100", "over when gold < 100", "menu 4 when gold >= 100");
    }

    /// <summary>
    ///     A circle, a way out of the script and a script that calls itself without end are no endings: the reply
    ///     keeps the lines found and says that it is not complete.
    /// </summary>
    [Theory]
    [InlineData("RTX('aaaa')\ngoto -> 0", 1)]
    [InlineData("RTX('aaaa')", 1)]
    [InlineData("RTX('aaaa')\ngoto -> 90", 1)]
    [InlineData("RTX('aaaa')\ngosub -> 0", 0)]
    [InlineData("RTX('aaaa')\nif x = 1 -> 0\nmenuNew()", 1)]
    public void ReplyWithoutAnEnd_IsNotComplete(string program, int lines)
    {
        ArgumentNullException.ThrowIfNull(program);
        var reply = new RedguardTalkWalk(RedguardTalkProgram.Read(program), 0).Follow(0);

        Assert.False(reply.Complete);
        Assert.Equal(lines, reply.Lines.Count);
    }

    /// <summary>A walk keeps nothing of the answer before.</summary>
    [Fact]
    public void Walk_StartsAfreshForEachAnswer()
    {
        var walk = new RedguardTalkWalk(RedguardTalkProgram.Read("""
            local1 = 1
            menuNew()
            if local1 = 1 -> 5
            if local1 = 2 -> 5
            RTX('aaaa')
            menuNew()
            """), 0);

        Assert.Equal(["menu 1"], Tell(walk.Follow(0)));
        Assert.Equal(["menu 5"], Tell(walk.Follow(2)));
        Assert.Equal(["menu 1"], Tell(walk.Follow(0)));
    }

    private static void AssertReply(string program, params string[] expected)
    {
        var reply = new RedguardTalkWalk(RedguardTalkProgram.Read(program), 0).Follow(0);

        Assert.Equal(expected, Tell(reply));
        Assert.True(reply.Complete);
    }

    private static string[] Tell(RedguardTalkReply reply)
    {
        return
        [
            .. reply.Lines.Select(static line =>
                line.Tag + " " + (line.Player ? "player" : line.Speaker ?? "me") + When(line.Conditions)),
            .. reply.Ends.Select(static end =>
                (end.MenuOffset is null ? "over" : "menu " + end.MenuOffset) + When(end.Conditions))
        ];
    }

    private static string When(IReadOnlyList<string> conditions)
    {
        return conditions.Count == 0 ? string.Empty : " when " + string.Join(" / ", conditions);
    }
}
