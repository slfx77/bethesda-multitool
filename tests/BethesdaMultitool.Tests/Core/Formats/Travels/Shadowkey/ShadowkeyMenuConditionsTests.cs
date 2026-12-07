using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     BMT's short reading of stored heads (<see cref="ShadowkeyMenuConditions" />, rules C0 to C5), over scripts parsed
///     and cut by the script records' own build (<see cref="ShadowkeyScriptRecords" /> with a list), and its printing in
///     the menu records' Lines and Conditions. Every fixture is a hand-written literal with invented names and ids (no
///     retail script, nor its shape, is here); every expected value is worked out by hand from the rules. A reading is
///     listed as the block's kind and its text, "-" for none, for every block that has a keyword, in block order.
/// </summary>
public sealed class ShadowkeyMenuConditionsTests
{
    /// <summary>The Talk fixture: two methods, nested if and else blocks, items and an assignment (28 lines, LF).</summary>
    private static readonly string[] TalkLines =
    [
        "{",
        " Talk[ (p)",
        " {",
        "  if(Level.saved_Gate = 2)",
        "  {",
        "   AddStaticItem(40);",
        "   AddMenuItem(41, \"Leave\");",
        "  }",
        "  else",
        "  {",
        "   if(GetPlayer().QuestSolved(9))",
        "   {",
        "    ClearMenu();",
        "    AddStaticItem(42);",
        "    AddMenuItem(45, \"Quit\");",
        "   }",
        "   else",
        "   {",
        "    ClearMenu();",
        "    AddStaticItem(43);",
        "    AddMenuItem(44, \"Leave\");",
        "    GetPlayer().SetQuestSolved(9);",
        "    n = 1;",
        "   }",
        "  }",
        " } ]",
        " Leave[ () { Quit(); } ]",
        "}"
    ];

    private static readonly string[] TalkHeaders =
    [
        "  1, line 5: when level saved_Gate = 2; no ClearMenu before",
        "  2, line 12: when level saved_Gate != 2 and quest 9 solved",
        "  3, line 18: when level saved_Gate != 2 and quest 9 not solved"
    ];

    private static readonly string[] TalkConditions =
    [
        "Talk.1, line 5: if (Level.saved_Gate = 2) [line 4] => when level saved_Gate = 2",
        "Talk.2, line 12: else of if (Level.saved_Gate = 2) [line 9]; if (GetPlayer().QuestSolved(9)) [line 11] => when level saved_Gate != 2 and quest 9 solved",
        "Talk.3, line 18: else of if (Level.saved_Gate = 2) [line 9]; else of if (GetPlayer().QuestSolved(9)) [line 17] => when level saved_Gate != 2 and quest 9 not solved"
    ];

    private static readonly string[] QuestReadings =
    [
        "If quest 2 solved",
        "Else quest 2 not solved",
        "If quest 2 not solved",
        "Else quest 2 solved",
        "If quest 3 completed",
        "If quest 4 assigned",
        "If -",
        "If -"
    ];

    private static readonly string[] OwnerReadings =
    [
        "If player saved_EndGame = 1",
        "If level saved_X != 0",
        "If opener saved_WeTalked = 0",
        "If -",
        "If player level >= 5",
        "If player gold < 100",
        "If player has no item \"key\"",
        "Else player has item \"key\"",
        "If has an opener",
        "Else has no opener"
    ];

    private static readonly string[] AdjacencyReadings =
    [
        "If a (a bare name) >= 1",
        "If -",
        "If a (a bare name) = 1",
        "If a (a bare name) <= 2",
        "If -",
        "If -"
    ];

    private static readonly string[] JoinReadings =
    [
        "If quest 1 solved and level x = 1",
        "If -",
        "If -",
        "If quest 1 solved or quest 2 solved",
        "Else not (quest 1 solved or quest 2 solved)",
        "If (a (a bare name) = 1 or b (a bare name) = 2) and quest 3 solved"
    ];

    private static readonly string[] NotReadings =
    [
        "If -",
        "If not (quest 1 solved)",
        "Else not (not (quest 1 solved))",
        "If not (level x = 2)"
    ];

    private static readonly string[] PathReadings =
    [
        "Switch -",
        "Case x = 1 (roll receiver unknown)",
        "If -",
        "If x (a bare name) = 3",
        "If \"door\" = \"door\"",
        "If x (a bare name) = 3"
    ];

    private static readonly string[] LoopReadings =
    [
        "While Item (a bare name) != null",
        "While i (a bare name) > 0",
        "While 2 > 0",
        "While -",
        "If k (a bare name) = 1",
        "While -",
        "If 1 = 1",
        "While -",
        "If 1 = 1",
        "While -",
        "If o (a bare name) = 1"
    ];

    private static readonly string[] CaseReadings =
    [
        "Switch -",
        "Case parameter Who = 10",
        "If parameter Who > 3",
        "Switch -",
        "Case player saved_Mode = 2",
        "Case player saved_Mode = \"x\"",
        "Switch -",
        "Case -"
    ];

    private static readonly string[] UnreadIfReadings = ["If -", "Else not (a.b(c))", "Else -"];

    private static readonly string[] BoundReadings = ["If a (a bare name) = 1", "If -"];

    private static readonly string[] SpacedPair = [">", "="];

    private static readonly string[] JoinedPair = [">="];

    private static readonly string[] LoneBang = ["!", "="];

    private static readonly string[] Ampersands = ["=", "&&", "="];

    private static readonly string[] Words = ["!=", "and", "not", "or", "<="];

    private static readonly Dictionary<string, List<ShadowkeyScriptZoneRows>> NoRows = new(StringComparer.Ordinal);

    /// <summary>
    ///     A quest call alone, compared with true or false (true and false without case), and the else of each: quest N
    ///     assigned, solved or completed, or not. A quest compared with a number, or with a name for N, has none.
    ///     Catches: the negation lost; = false read as the call alone; a non-digit N read.
    /// </summary>
    [Fact]
    public void QuestAtoms()
    {
        var readings = Readings(
            "{ M[ () { if(GetPlayer().QuestSolved(2)) { } else { } if(GetPlayer().QuestSolved(2) = false) { } else { } if(GetPlayer().QuestCompleted(3) != false) { } if(GetPlayer().QuestAssigned(4) = TRUE) { } if(GetPlayer().QuestSolved(2) = 1) { } if(GetPlayer().QuestSolved(n)) { } } ] }");

        Assert.Equal(QuestReadings, readings);
    }

    /// <summary>
    ///     The player's, the level's and the opener's fields keep their names as written (saved_ included); the
    ///     player's level, gold and inventory and the opener itself read in words, and their elses flip. A call of
    ///     the opener compared with a number has none. Catches: the prefix dropped for two owners only; a call read as a
    ///     field; has and has no swapped.
    /// </summary>
    [Fact]
    public void OwnersKeepTheNameAsWritten()
    {
        var readings = Readings(
            "{ M[ () { if(GetPlayer().saved_EndGame = 1) { } if(Level.saved_X != 0) { } if(GetOpener().saved_WeTalked = 0) { } if(GetOpener().GetTemplate() != 306) { } if(GetPlayer().GetLevel() >= 5) { } if(GetPlayer().GetGold() < 100) { } if(GetPlayer().FindInventory(\"key\") = null) { } else { } if(GetOpener() != null) { } else { } } ] }");

        Assert.Equal(OwnerReadings, readings);
    }

    /// <summary>
    ///     <c>&gt;=</c> written together is one operator; <c>&gt; =</c> with a blank is two and the head has no reading;
    ///     <c>==</c> prints <c>=</c>; a <c>!</c> alone and <c>&amp;&amp;</c> leave the head unread. Catches: &gt; and =
    ///     read as one operator across a blank; == printed as written. The ! and &amp;&amp; heads hold more than one
    ///     operator at depth 0, so a comparison's one-operator rule leaves them unread too: the head-span refusal of !
    ///     alone, &amp;&amp; and || is defense in depth, not separately observable here.
    /// </summary>
    [Fact]
    public void OperatorsAreRejoinedByAdjacency()
    {
        var readings = Readings(
            "{ M[ () { if(a >= 1) { } if(a > = 1) { } if(a == 1) { } if(a <= 2) { } if(a ! = 1) { } if(a = 1 && b = 2) { } } ] }");

        Assert.Equal(AdjacencyReadings, readings);
    }

    /// <summary>
    ///     The operator list a census counts with (<see cref="ShadowkeyMenuConditions.OperatorsOf" />): an adjacent pair is
    ///     one operator, a blank splits it, a ! alone is listed, and and, or and not are listed lower case whatever their
    ///     case. Catches: != split; words matched with case; &amp;&amp; listed as two.
    /// </summary>
    [Fact]
    public void TheOperatorListFollowsTheRejoinRule()
    {
        var script = Parse(
            "{ M[ () { if(a > = 1) { } if(a >= 1) { } if(a ! = 1) { } if(a = 1 && b = 2) { } if(x != 1 AND Not y Or z <= 2) { } } ] }");
        var method = script.Script.Methods[0];
        var heads = script.Bodies[0].Blocks.Where(static b => b.Kind == ShadowkeySimkinBlockKind.If)
            .Select(b => ShadowkeyMenuConditions.OperatorsOf(method.BodyTokens, b.HeadFirstToken, b.HeadTokenCount))
            .ToList();

        Assert.Equal(5, heads.Count);
        Assert.Equal(SpacedPair, heads[0]);
        Assert.Equal(JoinedPair, heads[1]);
        Assert.Equal(LoneBang, heads[2]);
        Assert.Equal(Ampersands, heads[3]);
        Assert.Equal(Words, heads[4]);
    }

    /// <summary>
    ///     An and-join and an or-join of read atoms read whole, an operand that is itself a join in parentheses; one
    ///     unread operand, or and and or side by side at depth 0, leave the whole head unread; an or-join merged with
    ///     another "when" is put in parentheses. Catches: a half reading; the two words mixed; a merged or-join that
    ///     reads as if "and" bound first.
    /// </summary>
    [Fact]
    public void AndOrAndFallBackWhole()
    {
        var readings = Readings(
            "{ M[ () { if((GetPlayer().QuestSolved(1)) and (Level.x = 1)) { } if(GetPlayer().QuestSolved(1) and Foo(2)) { } if(a = 1 and b = 2 or c = 3) { } if(GetPlayer().QuestSolved(1) OR GetPlayer().QuestSolved(2)) { } else { } if((a = 1 or b = 2) and GetPlayer().QuestSolved(3)) { } } ] }");
        var lines = Lines(
            "{ P[ () { if(GetPlayer().QuestSolved(1) or GetPlayer().QuestSolved(2)) { if(Level.x = 1) { AddStaticItem(1); } } } ] }");

        Assert.Equal(JoinReadings, readings);
        Assert.Contains("  1, line 1: when (quest 1 solved or quest 2 solved) and level x = 1; no ClearMenu before",
            lines);
    }

    /// <summary>
    ///     not before an atom reads "not (X)" (not without case, its parentheses dropped by C0); not before a call no
    ///     rule reads has none; the else of a not reads "not (not (X))", never unwrapped. Catches: a double negation
    ///     rewritten; not read as a part of the call.
    /// </summary>
    [Fact]
    public void NotIsKept()
    {
        var readings = Readings(
            "{ M[ () { if(not GetPlayer().IsGhost()) { } if(not GetPlayer().QuestSolved(1)) { } else { } if(NOT (Level.x = 2)) { } } ] }");

        Assert.Equal(NotReadings, readings);
    }

    /// <summary>
    ///     A bare name is replaced only from its last assignment before the head when that stands on the head's path:
    ///     Random(1, 8) before a switch reads "random 1 to 8" in its case; an assignment inside an earlier sibling if
    ///     leaves the name; a string literal prints in quotes; a later call assigned to the name (an assigned call is an
    ///     assignment) leaves it. Catches: the sibling's value used (review M10); the last literal found past a later
    ///     assigned call; a string printed bare.
    /// </summary>
    [Fact]
    public void ABareNameOnlyFromItsPath()
    {
        var readings = Readings(
            "{ A[ () { x = Random(1, 8); switch(x) { case 1 { } } } ] B[ () { if(a) { x = 3; } if(x = 3) { } } ] C[ () { s = \"door\"; if(s = \"door\") { } } ] D[ () { x = 3; x = Foo(); if(x = 3) { } } ] }");

        Assert.Equal(PathReadings, readings);
    }

    /// <summary>
    ///     A loop that assigns the name again keeps the bare name, in its own head and in a head inside it; the same
    ///     shapes with no assignment inside the loop are replaced; an assignment inside the loop before the head is the
    ///     last one, not another (N reads its value), and one after the head inside the loop is another (O keeps the
    ///     name); the printed part is "repeated while" and the reading. Catches: the first value substituted into a loop;
    ///     the loop rule applied to a loop that does not assign; the last assignment inside the loop counted as another
    ///     (N); a later assignment inside the loop not counted (O).
    /// </summary>
    [Fact]
    public void ALoopBareNameAssignedAgainStays()
    {
        var readings = Readings(
            "{ L[ () { Item = a(); while( Item != null ) { AddStaticItem(Item); Item = b(); } } ] K[ () { i = 3; while( i > 0 ) { i = i - 1; } } ] J[ () { j = 2; while( j > 0 ) { Foo(j); } } ] H[ () { k = 1; while( c ) { if( k = 1 ) { } k = 2; } } ] G[ () { m = 1; while( c ) { if( m = 1 ) { } } } ] N[ () { while( c ) { n = 1; if( n = 1 ) { } } } ] O[ () { while( c ) { o = 1; if( o = 1 ) { } o = 2; } } ] }");
        var lines = Lines("{ L[ () { Item = a(); while( Item != null ) { AddStaticItem(Item); Item = b(); } } ] }");

        Assert.Equal(LoopReadings, readings);
        Assert.Contains("  1, line 1: repeated while Item (a bare name) != null; no ClearMenu before", lines);
    }

    /// <summary>
    ///     A case reads its switch's head = its label: a parameter as "parameter Who", an owner's field by C2, a string
    ///     label in quotes; a switch head no rule reads leaves its cases unread; a switch has no reading of its own.
    ///     Catches: "Who (a bare name)"; the label dropped; a switch head read as an atom with an operator inside it.
    /// </summary>
    [Fact]
    public void ACaseOverAParameter()
    {
        var readings = Readings(
            "{ M[ (Who) { switch(Who) { case 10 { } } if(Who > 3) { } switch(GetPlayer().saved_Mode) { case 2 { } case \"x\" { } } switch(Who + 1) { case 4 { } } } ] }");

        Assert.Equal(CaseReadings, readings);
    }

    /// <summary>
    ///     The else of an if no rule reads reads "not (" and the if's head on one line; an else that follows no if has
    ///     no reading. Printed, the first is "when not (a.b(c))". Catches: an empty else reading; an unpaired else read
    ///     as a negation of something.
    /// </summary>
    [Fact]
    public void AnElseOfAnUnreadIf()
    {
        var readings = Readings("{ M[ () { if( a.b(c) ) { } else { } x(); else { } } ] }");
        var lines = Lines("{ E[ () { if( a.b(c) ) { } else { AddStaticItem(1); } } ] }");

        Assert.Equal(UnreadIfReadings, readings);
        Assert.Contains("  1, line 1: when not (a.b(c)); no ClearMenu before", lines);
    }

    /// <summary>
    ///     The Talk record's Lines headers are the readings, the else and the if beside it merged into one "when"; each
    ///     Conditions line keeps its stored heads and adds the same parts after =&gt;. Catches: the stored text replaced
    ///     in Conditions; parts not merged; no ClearMenu written into Conditions.
    /// </summary>
    [Fact]
    public void TheTalkHeaders()
    {
        var menu = ShadowkeyMenuReader.Read(Parse(string.Join("\n", TalkLines) + "\n"), null,
            TestContext.Current.CancellationToken);

        var headers = ShadowkeyMenuRecords.LinesOf(menu, null)
            .Where(static line => line.StartsWith("  ", StringComparison.Ordinal) &&
                                  !line.StartsWith("   ", StringComparison.Ordinal));
        Assert.Equal(TalkHeaders, headers);
        Assert.Equal(TalkConditions, ShadowkeyMenuRecords.ConditionsOf(menu));
    }

    /// <summary>
    ///     Three variants on one menu roll of 1 to 1: Lines keeps each where the script has it, with its item under it,
    ///     and the two the roll cannot reach end their condition with "(unreachable)". Catches: unreachable variants
    ///     moved below the others or left out; the marker naming the roll's host.
    /// </summary>
    [Fact]
    public void UnreachableVariantsStayInPlaceWithTheirCondition()
    {
        var script = Parse("{ M[ () { N = Random(1,3); if(N = 2) { AddStaticItem(2); } if(N = 1) { AddStaticItem(1); } " +
            "if(N = 3) { AddStaticItem(3); } } ] }");
        var menu = ShadowkeyMenuReader.Read(script, null, TestContext.Current.CancellationToken, rollHost: ShadowkeyRollHost.Menu);
        var lines = ShadowkeyMenuRecords.LinesOf(menu, null);
        string[] inScriptOrder =
        [
            "when N = 2 (unreachable)", "<string 2>", "when N = 1 (always 1 on menu)", "<string 1>",
            "when N = 3 (unreachable)", "<string 3>"
        ];

        var at = inScriptOrder
            .Select(part => lines.FindIndex(line => line.Contains(part, StringComparison.Ordinal))).ToArray();

        Assert.DoesNotContain(-1, at);
        Assert.Equal(at.Order().ToArray(), at);
        Assert.DoesNotContain(lines, static line => line.Contains("unreachable on", StringComparison.Ordinal));
    }

    /// <summary>
    ///     A head of 512 tokens (254 parentheses around a == 1) is read and one of 513 (255 around a = 1) is not; a
    ///     reading of 2,048 characters is kept and one of 2,049 is none; the else of the first has none too, its
    ///     negation being 2,051 characters. Catches: either bound compared with &gt;=; a long reading kept whole.
    /// </summary>
    [Fact]
    public void TheBoundsAreKept()
    {
        var at = new string('(', 254) + "a==1" + new string(')', 254);
        var past = new string('(', 255) + "a = 1" + new string(')', 255);
        var tokens = Readings("{ M[ () { if(" + at + ") { } if(" + past + ") { } } ] }");
        var item = new string('k', 2030);
        var script = Parse("{ M[ () { if(GetPlayer().FindInventory(\"" + item + "\") != null) { } else { } if(GetPlayer().FindInventory(\"" + item + "k\") != null) { } } ] }");
        var method = script.Script.Methods[0];
        var body = script.Bodies[0];

        Assert.Equal(512, ShadowkeyMenuConditions.MaximumHeadTokens);
        Assert.Equal(2048, ShadowkeyMenuConditions.MaximumReadingCharacters);
        Assert.Equal(BoundReadings, tokens);
        Assert.Equal("player has item \"" + item + "\"", ShadowkeyMenuConditions.Read(method, body, body.Blocks[1]).Text);
        Assert.Equal(2048, ShadowkeyMenuConditions.Read(method, body, body.Blocks[1]).Text!.Length);
        Assert.Null(ShadowkeyMenuConditions.ReadElse(method, body, body.Blocks[2]).Text);
        Assert.Null(ShadowkeyMenuConditions.Read(method, body, body.Blocks[3]).Text);
    }

    /// <summary>
    ///     A head past 2,048 characters prints its length sentence in Lines even when it has a short reading: a name of
    ///     2,045 characters assigned 3 before the if reads "3 = 3" (C3), but the head, 2,049 characters as one line,
    ///     prints as the sentence. Catches: a reading printed for a head that Lines does not print.
    /// </summary>
    [Fact]
    public void ALongHeadKeepsItsLengthSentence()
    {
        var name = new string('k', 2045);
        var text = "{ M[ () { " + name + " = 3; if( " + name + " = 3 ) { AddStaticItem(1); } } ] }";
        var script = Parse(text);
        var method = script.Script.Methods[0];
        var body = script.Bodies[0];
        var lines = Lines(text);

        Assert.Equal("3 = 3", ShadowkeyMenuConditions.Read(method, body, body.Blocks[1]).Text);
        Assert.Contains(
            "  1, line 1: (a condition of 2049 characters at line 1; the script record holds it); no ClearMenu before",
            lines);
        Assert.DoesNotContain(lines, static line => line.Contains("when 3 = 3", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(1, 3, true, 1, 1)]
    [InlineData(1, 3, false, 1, 3)]
    [InlineData(1, 1, true, 1, 1)]
    [InlineData(1, 1, false, 1, 1)]
    [InlineData(1, 2, true, null, null)]
    [InlineData(2, 1, false, null, null)]
    [InlineData(1, 8, true, 1, 6)]
    [InlineData(-12, -44, false, -12, 18)]
    [InlineData(-12, -44, true, -12, 20)]
    [InlineData(int.MinValue, -1, true, int.MinValue, -3)]
    [InlineData(int.MinValue, -1, false, null, null)]
    [InlineData(int.MaxValue, 0, true, null, null)]
    [InlineData(int.MinValue, int.MaxValue, true, null, null)]
    [InlineData(0, int.MinValue + 1, true, 0, int.MaxValue)]
    public void SignedNativeRemainderRange(int a, int b, bool menu, int? low, int? high)
    {
        var host = menu ? ShadowkeyRollHost.Menu : ShadowkeyRollHost.Entity;
        var range = ShadowkeyMenuConditions.RangeOf(a, b, host);
        Assert.Equal(low, range?.Minimum);
        Assert.Equal(high, range?.Maximum);
        Assert.Null(ShadowkeyMenuConditions.RangeOf(a, b, ShadowkeyRollHost.Unknown));
    }

    [Theory]
    [InlineData("N = Random(1,3);", "N = 1", "N = 1 (always 1 on menu)")]
    [InlineData("N = Random(1,3);", "N = 2", "N = 2 (unreachable)")]
    [InlineData("N = Random(1,2);", "N = 1", "N = 1 (menu roll: result unknown)")]
    [InlineData("N = Random(2147483648,2);", "N = 1", "N = 1 (menu roll: result unknown)")]
    [InlineData("N = Random(1,8);", "N = 4", "N = 4 (menu roll: 1 to 6)")]
    [InlineData("N = GetPlayer().Random(40,100);", "N = 40", "N = 40 (player roll: 40 to 100)")]
    [InlineData("", "Random(+1,3) = 1", "Random(+1,3) = 1 (always 1 on menu)")]
    [InlineData("", "GetPlayer().Random(-12,-44) = -12", "GetPlayer().Random(-12,-44) = -12 (player roll: -12 to 18)")]
    [InlineData("N = Random(1,3); N = Other();", "N = 2", "N (a bare name) = 2")]
    [InlineData("N = Random(1,3); if(Flag = 1) { N = 4; }", "N = 2", "N (a bare name) = 2")]
    [InlineData("N = Random(1,3); self.N = 4;", "N = 2", "N (a bare name) = 2")]
    [InlineData("N = Random(1,3); Mutate();", "N = 2", "N (a bare name) = 2")]
    [InlineData("N = Random(1,3);", "N = 1 and Flag = 1", "N = 1 (always 1 on menu) and Flag (a bare name) = 1")]
    public void RenderTheStoredComparisonAndItsKnownReceiver(string statements, string head, string reading)
    {
        var script = Parse("{ M[ () { " + statements + " if(" + head + ") { AddStaticItem(1); } } ] }");
        var menu = ShadowkeyMenuReader.Read(script, null, TestContext.Current.CancellationToken, rollHost: ShadowkeyRollHost.Menu);
        Assert.Contains(ShadowkeyMenuRecords.ConditionsOf(menu), line => line.Contains("when " + reading, StringComparison.Ordinal)
            && line.Contains("if (", StringComparison.Ordinal));
        Assert.Contains(ShadowkeyMenuRecords.LinesOf(menu, null), line => line.Contains("when " + reading, StringComparison.Ordinal));
    }

    [Fact]
    public void ObservedEntityAndMenuBindingsAreLocalToEachInstall()
    {
        var token = TestContext.Current.CancellationToken;
        var actor = Parse("{ Roll[ () { N = Random(-12,-44); if(N = -12) { AddStaticItem(1); } } ] }");
        var opener = Parse("{ Use[ () { GetPlayer().OpenMenu(\"m\"); } ] }") with { Key = "door.s", RelativePath = "door.s" };
        var registryCaller = Parse("{ Try[ () { CreateMenu(\"m\"); } ] }") with { Key = "stack.s", RelativePath = "stack.s" };
        string Conditions(bool open, bool bound, bool possibleRegistry = false)
        {
            List<ShadowkeyParsedScript> scripts = open ? [actor, opener] : [actor];
            if (possibleRegistry)
            {
                scripts.Add(registryCaller);
            }
            var context = new ShadowkeyMenuContext(scripts, scripts.Select(script => script.Key).ToHashSet(StringComparer.Ordinal),
                null, [], new(StringComparer.Ordinal))
            {
                EntityScripts = bound ? new HashSet<string>(StringComparer.Ordinal) { actor.Key } : new HashSet<string>(StringComparer.Ordinal)
            };
            var record = Assert.Single(ShadowkeyMenuRecords.Build(context, token), row => row.EditorId == "m_s_Menu");
            return (string)record.Fields["Conditions"]!;
        }
        Assert.Contains("N = -12 (entity roll: -12 to 18)", Conditions(false, true), StringComparison.Ordinal);
        Assert.Contains("N = -12 (menu roll: -12 to 20)", Conditions(true, false), StringComparison.Ordinal);
        Assert.Contains("N = -12 (roll receiver unknown)", Conditions(true, true), StringComparison.Ordinal);
        Assert.Contains("N = -12 (roll receiver unknown)", Conditions(false, false), StringComparison.Ordinal);
        Assert.Contains("N = -12 (roll receiver unknown)", Conditions(false, false, true), StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnknownCompoundOrLaterLoopWriteKeepsTheAuthoredHead()
    {
        var script = Parse("{ M[ () { N = Random(1,3); if(Other() and N = 3) { AddStaticItem(1); } " +
            "while(Flag = 1) { if(N = 3) { AddStaticItem(2); } N = 4; } } ] }");
        var menu = ShadowkeyMenuReader.Read(script, null, TestContext.Current.CancellationToken, rollHost: ShadowkeyRollHost.Menu);
        var conditions = ShadowkeyMenuRecords.ConditionsOf(menu);
        Assert.Contains(conditions, row => row.Contains("Other() and N = 3", StringComparison.Ordinal));
        Assert.DoesNotContain(conditions, row => row.Contains("(unreachable)", StringComparison.Ordinal));
    }

    /// <summary>The one parsed script of a one-file install, cut by the script records' build.</summary>
    private static ShadowkeyParsedScript Parse(string text)
    {
        var token = TestContext.Current.CancellationToken;
        using var install = new MemoryGameFileSystem("test", ("m.s", Encoding.Latin1.GetBytes(text)));
        var scripts = ShadowkeyScriptInventory.List(install, "", token);
        var parsed = new List<ShadowkeyParsedScript>();
        _ = ShadowkeyScriptRecords.Build(install, scripts, NoRows, ShadowkeyScriptInventory.MaximumScriptBytes,
            ShadowkeyScriptRecords.MaximumSourceBytes, parsed, token);
        return Assert.Single(parsed);
    }

    /// <summary>Every keyword block of every kept method, in order, as its kind and its reading ("-" for none).</summary>
    private static List<string> Readings(string text)
    {
        var script = Parse(text);
        var readings = new List<string>();
        for (var m = 0; m < script.Script.Methods.Count; m++)
        {
            var method = script.Script.Methods[m];
            var body = script.Bodies[m];
            Assert.Null(body.Unstructured);
            foreach (var block in body.Blocks.Where(static b => b.KeywordToken >= 0))
            {
                var reading = block.Kind == ShadowkeySimkinBlockKind.Else
                    ? ShadowkeyMenuConditions.ReadElse(method, body, block)
                    : ShadowkeyMenuConditions.Read(method, body, block);
                readings.Add(string.Create(CultureInfo.InvariantCulture, $"{block.Kind} {reading.Text ?? "-"}"));
            }
        }

        return readings;
    }

    /// <summary>The Lines field's lines of the script's menu reading, with no string table.</summary>
    private static List<string> Lines(string text)
    {
        var menu = ShadowkeyMenuReader.Read(Parse(text), null, TestContext.Current.CancellationToken);
        return ShadowkeyMenuRecords.LinesOf(menu, null);
    }
}
