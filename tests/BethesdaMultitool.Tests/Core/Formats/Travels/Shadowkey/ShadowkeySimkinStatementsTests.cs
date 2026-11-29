using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     The statement cut of a Simkin method body (<see cref="ShadowkeySimkinStatements" />): blocks and their heads,
///     statements and where each call stands, cut from the tokens the reader kept. Every fixture is a hand-written literal
///     with invented names and ids (no retail script, nor its shape, is here); every expected value is counted by hand
///     from it.
/// </summary>
public sealed class ShadowkeySimkinStatementsTests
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

    private static readonly ShadowkeySimkinStatementKind[] TalkKinds =
    [
        ShadowkeySimkinStatementKind.Call,
        ShadowkeySimkinStatementKind.Call,
        ShadowkeySimkinStatementKind.Call,
        ShadowkeySimkinStatementKind.Call,
        ShadowkeySimkinStatementKind.Call,
        ShadowkeySimkinStatementKind.Call,
        ShadowkeySimkinStatementKind.Call,
        ShadowkeySimkinStatementKind.Call,
        ShadowkeySimkinStatementKind.Call,
        ShadowkeySimkinStatementKind.Assignment
    ];

    private static readonly int[] TalkStatementBlocks = [1, 1, 3, 3, 3, 4, 4, 4, 4, 4];

    private static readonly ShadowkeySimkinBlockKind[] TalkBlockKinds =
    [
        ShadowkeySimkinBlockKind.Body,
        ShadowkeySimkinBlockKind.If,
        ShadowkeySimkinBlockKind.Else,
        ShadowkeySimkinBlockKind.If,
        ShadowkeySimkinBlockKind.Else
    ];

    private static readonly int[] TalkBlockDepths = [0, 1, 1, 2, 2];

    private static readonly int[] TalkBlockParents = [-1, 0, 0, 2, 2];

    private static readonly string[] TalkHeadCalls = ["GetPlayer", "QuestSolved"];

    private static readonly ShadowkeySimkinBlockKind[] HeadedKinds =
    [
        ShadowkeySimkinBlockKind.Body,
        ShadowkeySimkinBlockKind.If,
        ShadowkeySimkinBlockKind.Else,
        ShadowkeySimkinBlockKind.While,
        ShadowkeySimkinBlockKind.Switch,
        ShadowkeySimkinBlockKind.Case
    ];

    private static readonly string?[] HeadedHeads = [null, " a = 1 ", null, "x", "s", " 1 "];

    private static readonly int[] HeadedDepths = [0, 1, 1, 2, 1, 2];

    private static readonly ShadowkeySimkinBlockKind[] IfThenBlock =
        [ShadowkeySimkinBlockKind.Body, ShadowkeySimkinBlockKind.If, ShadowkeySimkinBlockKind.Block];

    private static readonly ShadowkeySimkinStatementKind[] CutKinds =
    [
        ShadowkeySimkinStatementKind.Call,
        ShadowkeySimkinStatementKind.Assignment,
        ShadowkeySimkinStatementKind.Call,
        ShadowkeySimkinStatementKind.Return
    ];

    private static readonly int[] CutBlocks = [0, 0, 1, 0];

    private static readonly ShadowkeySimkinStatementKind[] PerStatementKinds =
    [
        ShadowkeySimkinStatementKind.Unclosed,
        ShadowkeySimkinStatementKind.Call,
        ShadowkeySimkinStatementKind.Other
    ];

    private static readonly string[] PerStatementSources = ["f(1; g();", "h();", "a) b;"];

    private static readonly int[] PerStatementBlocks = [1, 0, 0];

    private static readonly ShadowkeySimkinStatementKind[] EqualsKinds =
    [
        ShadowkeySimkinStatementKind.Assignment,
        ShadowkeySimkinStatementKind.Assignment,
        ShadowkeySimkinStatementKind.Other,
        ShadowkeySimkinStatementKind.Other,
        ShadowkeySimkinStatementKind.Other
    ];

    private static readonly ShadowkeySimkinStatementKind[] ChainKinds =
    [
        ShadowkeySimkinStatementKind.Call,
        ShadowkeySimkinStatementKind.Call,
        ShadowkeySimkinStatementKind.Other,
        ShadowkeySimkinStatementKind.Other
    ];

    private static readonly string[] AStatementThenAHead = ["x = 1", "default"];

    /// <summary>The Talk fixture as one text: its lines joined by LF, with a final LF.</summary>
    private static string TalkText => string.Join("\n", TalkLines) + "\n";

    /// <summary>
    ///     Talk: 10 statements (9 calls, then the assignment <c>n = 1</c>) in blocks 1, 3 and 4; blocks If (head
    ///     <c>Level.saved_Gate = 2</c>, depth 1), Else of 1, If (head <c>GetPlayer().QuestSolved(9)</c>, depth 2, in the
    ///     Else), Else of 3; of the method's 12 calls, GetPlayer and QuestSolved of line 11 stand in block 3's head and in no
    ///     statement; the other ten stand in statements, nine as their statement's last call (GetPlayer of line 22 is not:
    ///     SetQuestSolved is); every call is placed exactly once, in order, in exactly one of a statement and a head. Leave:
    ///     one call statement and no block. Catches: head calls cut as statements (12); an else left unpaired; the body
    ///     counted as a block; the first call of a chain taken as its statement's call; a call dropped or placed twice.
    ///     (Talk's elses sit at their ifs' depth, so pairing by depth is caught only by
    ///     <see cref="ElsePairsWithTheIfThatClosedRightBeforeIt" />.)
    /// </summary>
    [Fact]
    public void TheTalkShape()
    {
        var text = TalkText;
        var script = ParseKept(text);
        var talk = Method(script, "Talk");
        var body = Read(talk, text);

        Assert.Null(body.Unstructured);
        Assert.Empty(body.Notes);
        Assert.Equal(TalkKinds, body.Statements.Select(static s => s.Kind));
        Assert.Equal(TalkStatementBlocks, body.Statements.Select(static s => s.BlockId));
        var assignment = body.Statements[^1];
        Assert.Equal("n", assignment.Target);
        Assert.Equal("1", assignment.Value);
        Assert.Equal("SetQuestSolved", talk.Calls[body.Statements[8].CallOrdinal!.Value].Method);
        Assert.Equal(TalkBlockKinds, body.Blocks.Select(static b => b.Kind));
        Assert.Equal(TalkBlockDepths, body.Blocks.Select(static b => b.Depth));
        Assert.Equal(TalkBlockParents, body.Blocks.Select(static b => b.ParentId));
        Assert.Equal("Level.saved_Gate = 2", body.Blocks[1].Head);
        Assert.Equal("GetPlayer().QuestSolved(9)", body.Blocks[3].Head);
        Assert.Equal(1, body.Blocks[2].ElseOf);
        Assert.Equal(3, body.Blocks[4].ElseOf);

        Assert.Equal(12, talk.Calls.Count);
        Assert.Equal(Enumerable.Range(0, 12), body.CallPlaces.Select(static p => p.CallOrdinal));
        Assert.All(body.CallPlaces, static p => Assert.True((p.StatementOrdinal is null) != (p.HeadBlockId is null)));
        var inHead = body.CallPlaces.Where(static p => p.HeadBlockId is not null).ToList();
        Assert.Equal(TalkHeadCalls, inHead.Select(p => talk.Calls[p.CallOrdinal].Method));
        Assert.All(inHead, p =>
        {
            Assert.Equal(3, p.HeadBlockId);
            Assert.Null(p.StatementOrdinal);
            Assert.Equal(11, talk.Calls[p.CallOrdinal].Line);
        });
        Assert.Equal(10, body.CallPlaces.Count(static p => p.StatementOrdinal is not null));
        Assert.Equal(9, body.CallPlaces.Count(static p => p.IsFinal));
        Assert.False(body.CallPlaces[10].IsFinal);
        Assert.True(body.CallPlaces[11].IsFinal);

        var leave = Read(Method(script, "Leave"), text);
        Assert.Equal(ShadowkeySimkinStatementKind.Call, Assert.Single(leave.Statements).Kind);
        Assert.Single(leave.Blocks);
    }

    /// <summary>
    ///     <c>if( a = 1 ) { } else { while(x) { } } switch(s) { case 1 { } }</c>: blocks If, Else, While, Switch, Case with
    ///     heads <c> a = 1 </c> (spaces kept), <c>x</c>, <c>s</c> and <c> 1 </c>; the Case belongs to the Switch; no
    ///     statement, since every token is a head token or a brace. Catches: a head rebuilt from tokens (no spaces); a case
    ///     read as a plain block; head tokens cut as statements.
    /// </summary>
    [Fact]
    public void BlocksTakeTheirKeywordAndHeadAsSource()
    {
        var body = ReadBody("if( a = 1 ) { } else { while(x) { } } switch(s) { case 1 { } }");

        Assert.Equal(HeadedKinds, body.Blocks.Select(static b => b.Kind));
        Assert.Equal(HeadedHeads, body.Blocks.Select(static b => b.Head));
        Assert.Equal(HeadedDepths, body.Blocks.Select(static b => b.Depth));
        Assert.Equal(1, body.Blocks[2].ElseOf);
        Assert.Equal(4, body.Blocks[5].CaseOf);
        Assert.Equal(3, body.Blocks[1].HeadTokenCount);
        Assert.Equal(0, body.Blocks[1].KeywordToken);
        Assert.Empty(body.Statements);
    }

    /// <summary>
    ///     <c>x = 1 if (a) { } default { }</c>: the statements <c>x = 1</c> (an Assignment) and <c>default</c> (Other), then
    ///     the blocks If and Block. Catches: the tokens before a keyword taken into the head; the if read as a plain block
    ///     because its keyword is not first; <c>default</c> read as a case.
    /// </summary>
    [Fact]
    public void AStatementBeforeAKeywordIsItsOwn()
    {
        const string Statements = "x = 1 if (a) { } default { }";
        var text = MethodText(Statements);
        var body = Read(Method(ParseKept(text), "M"), text);

        Assert.Equal(AStatementThenAHead, body.Statements.Select(s => text.Substring(s.SourceStart, s.SourceLength)));
        Assert.Equal(ShadowkeySimkinStatementKind.Assignment, body.Statements[0].Kind);
        Assert.Equal("x", body.Statements[0].Target);
        Assert.Equal(ShadowkeySimkinStatementKind.Other, body.Statements[1].Kind);
        Assert.Equal(IfThenBlock, body.Blocks.Select(static b => b.Kind));
        Assert.Equal("a", body.Blocks[1].Head);
    }

    /// <summary>
    ///     <c>lamp = Level.GetEntity("k9") if (lamp.Lit()) { }</c> (the shape of 7 retail heads, with invented names): the
    ///     assigned call is a Call with AssignedTo <c>lamp</c>, and the block is an If with head <c>lamp.Lit()</c>.
    ///     Catches: the assignment swallowed into the head; the block read as a plain block.
    /// </summary>
    [Fact]
    public void AnAssignedCallBeforeAHeadIsItsOwnStatement()
    {
        var text = MethodText("lamp = Level.GetEntity(\"k9\") if (lamp.Lit()) { }");
        var method = Method(ParseKept(text), "M");
        var body = Read(method, text);

        var statement = Assert.Single(body.Statements);
        Assert.Equal(ShadowkeySimkinStatementKind.Call, statement.Kind);
        Assert.Equal("lamp", statement.AssignedTo);
        Assert.Equal("GetEntity", method.Calls[statement.CallOrdinal!.Value].Method);
        Assert.Equal(ShadowkeySimkinBlockKind.If, body.Blocks[1].Kind);
        Assert.Equal("lamp.Lit()", body.Blocks[1].Head);
        Assert.Equal(1, body.CallPlaces.Single(p => method.Calls[p.CallOrdinal].Method == "Lit").HeadBlockId);
    }

    /// <summary>
    ///     <c>if(a){ if(b){ } } else { }</c>: the else follows the outer If's <c>}</c>, so its ElseOf is block 1, not the
    ///     inner If (block 2). Catches: pairing with the nearest earlier if at any depth.
    /// </summary>
    [Fact]
    public void ElsePairsWithTheIfThatClosedRightBeforeIt()
    {
        var body = ReadBody("if(a){ if(b){ } } else { }");

        Assert.Equal(ShadowkeySimkinBlockKind.Else, body.Blocks[3].Kind);
        Assert.Equal(1, body.Blocks[3].ElseOf);
        Assert.Empty(body.Notes);
    }

    /// <summary>
    ///     <c>x(); else { }</c> on line 1: the Else has no If before it: ElseOf null and one note naming its line. Catches:
    ///     a throw; a silent pairing; a missing note.
    /// </summary>
    [Fact]
    public void AStrayElseIsNoted()
    {
        var body = ReadBody("x(); else { }");

        Assert.Null(body.Unstructured);
        Assert.Equal(ShadowkeySimkinBlockKind.Else, body.Blocks[1].Kind);
        Assert.Null(body.Blocks[1].ElseOf);
        Assert.Equal("else at line 1 follows no if block", Assert.Single(body.Notes));
    }

    /// <summary>
    ///     <c>a(); b = 1; { c(); } return;</c>: Call, Assignment, Call, Return in blocks 0, 0, 1, 0; the bare return has no
    ///     value. Catches: a statement spanning a brace; the empty block's statement put in the body.
    /// </summary>
    [Fact]
    public void StatementsAreCutAtSemicolonsAndBraces()
    {
        var body = ReadBody("a(); b = 1; { c(); } return;");

        Assert.Equal(CutKinds, body.Statements.Select(static s => s.Kind));
        Assert.Equal(CutBlocks, body.Statements.Select(static s => s.BlockId));
        Assert.Null(body.Statements[3].Value);
    }

    /// <summary>
    ///     <c>{ f(1; g(); } h(); a) b;</c>: <c>f(1; g();</c> is ONE Unclosed statement in block 1 (its <c>;</c> stand at
    ///     depth 1 and the brace ends it), <c>h();</c> a Call and <c>a) b;</c> Other (the stray <c>)</c> leaves the depth
    ///     at 0), both in the body. Catches: the depth carried across statements (h() and a) b; would be unclosed); a cut
    ///     at a <c>;</c> inside parentheses; a depth below 0 that swallows the last <c>;</c>.
    /// </summary>
    [Fact]
    public void DepthIsCountedPerStatement()
    {
        var text = "{ M[ () { { f(1; g(); } h(); a) b; } ] }";
        var body = Read(Method(ParseKept(text), "M"), text);

        Assert.Equal(PerStatementKinds, body.Statements.Select(static s => s.Kind));
        Assert.Equal(PerStatementSources, body.Statements.Select(s => text.Substring(s.SourceStart, s.SourceLength)));
        Assert.Equal(PerStatementBlocks, body.Statements.Select(static s => s.BlockId));
    }

    /// <summary>
    ///     <c>m = OpenMenu("LootMenu");</c> is a Call of OpenMenu assigned to <c>m</c>, with no Target or Value. Catches:
    ///     an assigned call read as an assignment, which would hide the call from the statements that hold calls.
    /// </summary>
    [Fact]
    public void AnAssignedCallIsACall()
    {
        var text = MethodText("m = OpenMenu(\"LootMenu\");");
        var method = Method(ParseKept(text), "M");
        var statement = Assert.Single(Read(method, text).Statements);

        Assert.Equal(ShadowkeySimkinStatementKind.Call, statement.Kind);
        Assert.Equal("m", statement.AssignedTo);
        Assert.Equal("OpenMenu", method.Calls[statement.CallOrdinal!.Value].Method);
        Assert.Null(statement.Target);
        Assert.Null(statement.Value);
    }

    /// <summary>
    ///     <c>x = a == b; y = a >= b; a != b; a += 1; x = y = 1;</c>: two Assignments (values <c>a == b</c> and
    ///     <c>a >= b</c>), then Other three times (no free <c>=</c>, none, two). Catches: <c>==</c>, <c>>=</c>, <c>!=</c> or
    ///     <c>+=</c> split into an assignment; a double assignment read as one.
    /// </summary>
    [Fact]
    public void OnlyAFreeEqualsAssigns()
    {
        var body = ReadBody("x = a == b; y = a >= b; a != b; a += 1; x = y = 1;");

        Assert.Equal(EqualsKinds, body.Statements.Select(static s => s.Kind));
        Assert.Equal("x", body.Statements[0].Target);
        Assert.Equal("a == b", body.Statements[0].Value);
        Assert.Equal("y", body.Statements[1].Target);
        Assert.Equal("a >= b", body.Statements[1].Value);
    }

    /// <summary>
    ///     <c>GetPlayer().SetQuestAssigned(2,true); self.OnDisplay(); f(g()) + 1; a.b;</c>: the first two are Calls whose
    ///     CallOrdinal is the chain's LAST call (SetQuestAssigned, OnDisplay); the last two are Other. Catches: the chain's
    ///     first call taken (GetPlayer); an expression around a call read as a call; a member access read as a call.
    /// </summary>
    [Fact]
    public void ChainsEndAtTheStatementsEnd()
    {
        var text = MethodText("GetPlayer().SetQuestAssigned(2,true); self.OnDisplay(); f(g()) + 1; a.b;");
        var method = Method(ParseKept(text), "M");
        var body = Read(method, text);

        Assert.Equal(ChainKinds, body.Statements.Select(static s => s.Kind));
        Assert.Equal("SetQuestAssigned", method.Calls[body.Statements[0].CallOrdinal!.Value].Method);
        Assert.Equal("OnDisplay", method.Calls[body.Statements[1].CallOrdinal!.Value].Method);
        Assert.False(body.CallPlaces[0].IsFinal);
        Assert.True(body.CallPlaces[1].IsFinal);
    }

    /// <summary>
    ///     <c>AddStaticItem( 3 ; x();</c>: one Unclosed statement; the place of AddStaticItem is not closed, the place of x
    ///     is. Catches: the open call counted as a closed item statement (a census of 3,825 instead of 3,824); the
    ///     <c>;</c> inside the open parenthesis cutting the statement.
    /// </summary>
    [Fact]
    public void AnUnclosedCallMakesAnUnclosedStatement()
    {
        var text = MethodText("AddStaticItem( 3 ; x();");
        var method = Method(ParseKept(text), "M");
        var body = Read(method, text);

        Assert.Equal(ShadowkeySimkinStatementKind.Unclosed, Assert.Single(body.Statements).Kind);
        Assert.Equal("AddStaticItem", method.Calls[0].Method);
        Assert.False(body.CallPlaces[0].IsClosed);
        Assert.False(body.CallPlaces[0].IsFinal);
        Assert.Equal(0, body.CallPlaces[0].StatementOrdinal);
        Assert.True(body.CallPlaces[1].IsClosed);
    }

    /// <summary>
    ///     <c>return(1);</c> is a Return with value <c>(1)</c>, though the reader lists a call named return there; that
    ///     call's place is in the statement and not final. Catches: a Call statement named return.
    /// </summary>
    [Fact]
    public void ReturnCallIsAReturn()
    {
        var text = MethodText("return(1);");
        var method = Method(ParseKept(text), "M");
        var body = Read(method, text);

        var statement = Assert.Single(body.Statements);
        Assert.Equal(ShadowkeySimkinStatementKind.Return, statement.Kind);
        Assert.Equal("(1)", statement.Value);
        Assert.Equal("return", Assert.Single(method.Calls).Method);
        var place = Assert.Single(body.CallPlaces);
        Assert.Equal(0, place.StatementOrdinal);
        Assert.False(place.IsFinal);
    }

    /// <summary>
    ///     Each form that leaves a method unstructured, on line 1: no blocks, statements, call places or notes, and the
    ///     reason with its line. Catches: a partial structure; a throw; a case with no label taken as a case block.
    /// </summary>
    [Theory]
    [InlineData("if a { }", "a head keyword 'if' is not followed by ( at line 1")]
    [InlineData("while x();", "a head keyword 'while' is not followed by ( at line 1")]
    [InlineData("if(a) x();", "a head whose ) is not followed by { at line 1")]
    [InlineData("y(); if(a)", "a head whose ) is not followed by { at line 1")]
    [InlineData("else x();", "an else not followed by { at line 1")]
    [InlineData("switch(s) { case 1 x; }", "a case not followed by { after its label at line 1")]
    [InlineData("switch(s) { case { } }", "a case not followed by { after its label at line 1")]
    public void UnstructuredFormsEmptyTheMethod(string statements, string reason)
    {
        ArgumentNullException.ThrowIfNull(statements);
        ArgumentNullException.ThrowIfNull(reason);
        var body = ReadBody(statements);

        Assert.Equal(reason, body.Unstructured);
        Assert.Empty(body.Blocks);
        Assert.Empty(body.Statements);
        Assert.Empty(body.CallPlaces);
        Assert.Empty(body.Notes);
    }

    /// <summary>
    ///     65 nested blocks: <c>blocks nested deeper than 64 at line 1</c>; 64 nested are structured, the deepest at depth
    ///     64 (the body is 0). Catches: a depth bound off by one; the body counted as depth 1; a silent cut.
    /// </summary>
    [Fact]
    public void NestingPastTheBoundIsStated()
    {
        var deep = ReadBody(new string('{', 65) + new string('}', 65));
        var edge = ReadBody(new string('{', 64) + new string('}', 64));

        Assert.Equal("blocks nested deeper than 64 at line 1", deep.Unstructured);
        Assert.Empty(deep.Blocks);
        Assert.Null(edge.Unstructured);
        Assert.Equal(64, edge.Blocks.Max(static b => b.Depth));
        Assert.Equal(65, edge.Blocks.Count);
    }

    /// <summary>
    ///     A CR-only text whose <c>if(a) x();</c> stands on line 4: the reason names line 4, where the reader's own line
    ///     (LF only) is 1. Catches: the reader's LF-only line in the reason.
    /// </summary>
    [Fact]
    public void UnstructuredLinesAreALines()
    {
        var text = "{\r M[ () {\r\r  if(a) x();\r } ]\r}";
        var method = Method(ParseKept(text), "M");
        var body = Read(method, text);

        Assert.Equal(1, method.BodyTokens[0].Line);
        Assert.Equal("a head whose ) is not followed by { at line 4", body.Unstructured);
    }

    /// <summary>
    ///     4,097 sibling <c>{ }</c> blocks: <c>more than 4096 blocks at line 1</c>; 4,096 are structured. 8,193 statements
    ///     <c>a;</c>: <c>more than 8192 statements at line 1</c>; 8,192 are structured. Catches: a silent cut; a bound off
    ///     by one; the body counted among the blocks.
    /// </summary>
    [Fact]
    public void TheBoundsAreStatedNotCut()
    {
        var blocks = ReadBody(string.Concat(Enumerable.Repeat("{ } ", 4097)));
        var blocksEdge = ReadBody(string.Concat(Enumerable.Repeat("{ } ", 4096)));
        var statements = ReadBody(string.Concat(Enumerable.Repeat("a; ", 8193)));
        var statementsEdge = ReadBody(string.Concat(Enumerable.Repeat("a; ", 8192)));

        Assert.Equal("more than 4096 blocks at line 1", blocks.Unstructured);
        Assert.Equal(4097, blocksEdge.Blocks.Count);
        Assert.Equal("more than 8192 statements at line 1", statements.Unstructured);
        Assert.Equal(8192, statementsEdge.Statements.Count);
        Assert.Null(statementsEdge.Unstructured);
    }

    /// <summary>
    ///     A method parsed without keeping its tokens is refused with InvalidOperationException. Catches: an empty token
    ///     list read as a method with no statement.
    /// </summary>
    [Fact]
    public void TokensNotKeptAreRefused()
    {
        var text = MethodText("a();");
        var method = Assert.Single(ShadowkeySimkinScript.ParseText(text, "t.s", false).Methods);

        Assert.Throws<InvalidOperationException>(() => Read(method, text));
    }

    private static ShadowkeySimkinScript ParseKept(string text)
    {
        return ShadowkeySimkinScript.ParseText(text, "t.s", true);
    }

    private static ShadowkeySimkinMethod Method(ShadowkeySimkinScript script, string name)
    {
        return Assert.Single(script.Methods, method => method.Name == name);
    }

    private static ShadowkeySimkinBody Read(ShadowkeySimkinMethod method, string text)
    {
        return ShadowkeySimkinStatements.Read(method, text, ShadowkeySimkinLines.Starts(text),
            TestContext.Current.CancellationToken);
    }

    /// <summary>A one-line script whose one method M has <paramref name="statements" /> as its body.</summary>
    private static string MethodText(string statements)
    {
        return "{ M[ () { " + statements + " } ] }";
    }

    private static ShadowkeySimkinBody ReadBody(string statements)
    {
        var text = MethodText(statements);
        return Read(Method(ParseKept(text), "M"), text);
    }
}
