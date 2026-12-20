using System.Text;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     What the Simkin reader (<see cref="ShadowkeySimkinScript" />) now reports beside its unchanged member walk: every
///     member it met, every run of tokens it skipped, each member's source span, and a method's tokens when the parse asks
///     to keep them. Every fixture is a hand-written literal with invented names; every expected value is counted by hand
///     from it (token counts, offsets).
/// </summary>
public sealed class ShadowkeySimkinMembersTests
{
    /// <summary>A method, a field, a later method of the kept name and a method with no body.</summary>
    private const string WalkFixture = "{ A[ (s) { X(1); } ] F[ 3 ] A[ () { Y(); } ] B[ (s) ; ] }";

    private static readonly ShadowkeySimkinMemberKind[] WalkFixtureKinds =
    [
        ShadowkeySimkinMemberKind.Method,
        ShadowkeySimkinMemberKind.Field,
        ShadowkeySimkinMemberKind.LaterMethod,
        ShadowkeySimkinMemberKind.MethodWithoutBody
    ];

    private static readonly string[] WalkFixtureNames = ["A", "F", "A", "B"];

    private static readonly string[] WalkFixtureNotes =
    [
        "a later member 'A' (line 1) is ignored; the first is kept",
        "'B' (line 1) has no body and is skipped"
    ];

    private static readonly string[] KeptAroundOnUse = ["Init", "OnHit"];

    private static readonly string[] OnlyInit = ["Init"];

    private static readonly string[] InitThenZ = ["Init", "Z"];

    private static readonly ShadowkeySimkinMemberKind[] MethodThenField =
        [ShadowkeySimkinMemberKind.Method, ShadowkeySimkinMemberKind.Field];

    private static readonly string[] NoBodyThenInit = ["M", "Init"];

    private static readonly ShadowkeySimkinMemberKind[] NoBodyThenMethod =
        [ShadowkeySimkinMemberKind.MethodWithoutBody, ShadowkeySimkinMemberKind.Method];

    private static readonly string[] ToleratedNotes =
        ["Tolerated: the body of 'Init' (line 1) does not close inside its member"];

    private static readonly string[] CommentedOutNames = ["//OnDetect", "Init"];

    private static readonly ShadowkeySimkinMemberKind[] NoBodyThenMethodKinds =
        [ShadowkeySimkinMemberKind.MethodWithoutBody, ShadowkeySimkinMemberKind.Method];

    private static readonly string[] KeptBodyTexts = ["a", "(", "b", "(", ")", ")", ";"];

    private static readonly string[] KeptCallNames = ["a", "b"];

    private static readonly int[] KeptCallNameTokens = [0, 2];

    /// <summary>
    ///     The walk of <see cref="WalkFixture" />: Methods is A alone with its call X; Members lists A (method), F (field),
    ///     the later A and B (no body) in that order; the notes are today's two, in today's order; B's <c>;</c> is one
    ///     skipped run. Catches: keeping the later A or B; a member lost from the listing; the notes moved or reworded.
    /// </summary>
    [Fact]
    public void TheWalkIsUnchangedAndEveryMemberIsListed()
    {
        var script = Parse(WalkFixture);

        var method = Assert.Single(script.Methods);
        Assert.Equal("A", method.Name);
        Assert.Equal("X", Assert.Single(method.Calls).Method);
        Assert.True(script.IsParsed);
        Assert.False(script.IsTolerated);
        Assert.Equal(WalkFixtureNotes, script.Notes);
        Assert.Equal(WalkFixtureKinds, script.Members.Select(static member => member.Kind));
        Assert.Equal(WalkFixtureNames, script.Members.Select(static member => member.Name));
        Assert.Equal("s", Assert.Single(script.Members[0].Parameters));
        Assert.Empty(script.Members[1].Parameters);
        var run = Assert.Single(script.SkippedRuns);
        Assert.Equal(ShadowkeySimkinSkipKind.MethodWithoutBody, run.Kind);
        Assert.Equal(1, run.TokenCount);
        Assert.Equal(";", run.Preview);
    }

    /// <summary>
    ///     OnHit's <c>[</c> has no <c>]</c> of its own, so its data run counts brackets past OnUse and OnKilled to the extra
    ///     <c>]</c> before the list's close, as simkin.dll reads delfhide\blanden_grizzle.s: the 20 tokens after OnHit's
    ///     body are one run between a body and its <c>]</c>; Init and OnHit are kept; nothing is noted. Catches: a walk
    ///     that keeps OnKilled (the walk before 2026-12-18) or recovers OnUse; the run reported in Notes (it would make no
    ///     difference to IsTolerated, so Notes is asserted empty); the run lost.
    /// </summary>
    [Fact]
    public void TokensAfterABodyUpToItsBracketAreOneRun()
    {
        var script = Parse("{ Init[ (s) { } ] OnHit[ (s) { a(); } OnUse[ (s) { OpenMenu(\"x\"); } ] OnKilled[ () { } ] ] }");

        Assert.Equal(KeptAroundOnUse, script.Methods.Select(static method => method.Name));
        var run = Assert.Single(script.SkippedRuns);
        Assert.Equal(ShadowkeySimkinSkipKind.BetweenBodyAndBracket, run.Kind);
        Assert.Equal(20, run.TokenCount);
        Assert.Equal(20, script.SkippedTokens);
        Assert.Equal("OnUse [ ( s ) { OpenMenu ( ...", run.Preview);
        Assert.Empty(script.Notes);
        Assert.False(script.IsTolerated);
    }

    /// <summary>
    ///     Three stray names before Init are one member-level run (all identifiers); the unlabelled data run before the
    ///     field Z is a second run of 8 tokens, not all identifiers, its string shown in quotes. Catches: one run per
    ///     token; a run that swallows the field Z; "all names" read from the first token only.
    /// </summary>
    [Fact]
    public void MemberLevelRunsAreJoinedAndNamesAreAFact()
    {
        var script = Parse("{ a b c Init[ () { } ] [ SetLoot(1, \"x\") ] Z[ 1 ] }");

        Assert.Equal(2, script.SkippedRuns.Count);
        var names = script.SkippedRuns[0];
        Assert.Equal(ShadowkeySimkinSkipKind.MemberLevel, names.Kind);
        Assert.Equal(3, names.TokenCount);
        Assert.True(names.AllIdentifiers);
        Assert.Equal("a b c", names.Preview);
        var call = script.SkippedRuns[1];
        Assert.Equal(ShadowkeySimkinSkipKind.MemberLevel, call.Kind);
        Assert.Equal(8, call.TokenCount);
        Assert.False(call.AllIdentifiers);
        Assert.Equal("[ SetLoot ( 1 , \"x\" ) ]", call.Preview);
        Assert.Equal(InitThenZ, script.Members.Select(static member => member.Name));
        Assert.Equal(MethodThenField, script.Members.Select(static member => member.Kind));
    }

    /// <summary>
    ///     The first <c>}</c> at member level ends the list; the <c>] }</c> after it is one run after the list. Catches:
    ///     tokens after the list silently lost; the list closed at the last brace.
    /// </summary>
    [Fact]
    public void TheFirstCloseEndsTheListAndTheRestIsOneRun()
    {
        var script = Parse("{ Init[ () { } ] } ] }");

        var run = Assert.Single(script.SkippedRuns);
        Assert.Equal(ShadowkeySimkinSkipKind.AfterList, run.Kind);
        Assert.Equal(2, run.TokenCount);
        Assert.Equal("] }", run.Preview);
        Assert.Equal(OnlyInit, script.Methods.Select(static method => method.Name));
        Assert.Empty(script.Notes);
    }

    /// <summary>The two names before the first <c>{</c> are one run before the list. Catches: ignoring the file's head.</summary>
    [Fact]
    public void TokensBeforeTheListAreARun()
    {
        var script = Parse("x y { Init[ () { } ] }");

        var run = Assert.Single(script.SkippedRuns);
        Assert.Equal(ShadowkeySimkinSkipKind.BeforeList, run.Kind);
        Assert.Equal(2, run.TokenCount);
        Assert.Equal("x y", run.Preview);
    }

    /// <summary>
    ///     M has a <c>;</c> where its body should start: the 7 tokens up to its <c>]</c> are one run in a member with no
    ///     body, and Init after it is kept. Catches: those tokens counted as member level; no run; M read as a field.
    /// </summary>
    [Fact]
    public void AMemberWithoutBodyListsItsSkippedTokens()
    {
        var script = Parse("{ M[ (s) ; { Quit(); } ] Init[ () { } ] }");

        Assert.Equal(NoBodyThenInit, script.Members.Select(static member => member.Name));
        Assert.Equal(NoBodyThenMethod, script.Members.Select(static member => member.Kind));
        var run = Assert.Single(script.SkippedRuns);
        Assert.Equal(ShadowkeySimkinSkipKind.MethodWithoutBody, run.Kind);
        Assert.Equal(7, run.TokenCount);
        Assert.Equal("; { Quit ( ) ; }", run.Preview);
    }

    /// <summary>
    ///     Init's body has no <c>}</c> before its <c>]</c>: the method is kept with a Tolerated note, nothing is skipped, and
    ///     Init's span runs from its name (offset 2) to the end of its <c>]</c> (offset 19 of the 21-character text).
    ///     Catches: the note dropped or reworded; the body read past its member; a span that stops at the body or runs on
    ///     to the end of the file.
    /// </summary>
    [Fact]
    public void ToleratedStaysANoteAndTheSpanEndsAtTheBracket()
    {
        const string text = "{ Init[ () { A(); ] }";
        var script = Parse(text);

        Assert.True(script.IsParsed);
        Assert.True(script.IsTolerated);
        Assert.Equal(ToleratedNotes, script.Notes);
        Assert.Empty(script.SkippedRuns);
        var init = Assert.Single(script.Members);
        Assert.Equal(21, text.Length);
        Assert.Equal(2, init.SourceStart);
        Assert.Equal(17, init.SourceLength);
        Assert.Equal(2, script.Methods[0].SourceStart);
        Assert.Equal(17, script.Methods[0].SourceLength);
    }

    /// <summary>
    ///     simkin.dll refuses three shapes, and so does the reader, with no member: the file ends inside a <c>[</c> (its
    ///     line is the <c>[</c>'s), a character outside brackets that is not a letter, a digit, white space or one of
    ///     <c>- : / . _ \ ~ [ { }</c> (here the <c>(</c> of a call written at member level, as raiders\blu_spider.s has),
    ///     and the end inside the list's <c>{</c>. Text after the list's close is never examined: the same <c>(</c> there
    ///     is a run after the list. Catches: a refused file read with its first members (the walk before 2026-12-18
    ///     tolerated the first and kept Init in the second); a refusal without the game's prefix; a check that runs past
    ///     the list.
    /// </summary>
    [Fact]
    public void TheFilesTheGameRefusesAreNotRead()
    {
        var unclosed = Parse("{\n Init[ () { A(); } }");
        Assert.False(unclosed.IsParsed);
        Assert.Equal(ShadowkeySimkinScript.GameRefusalPrefix + "the file ends inside the '[' on line 2", unclosed.Refusal);
        Assert.Empty(unclosed.Members);
        Assert.Empty(unclosed.Methods);

        var stray = Parse("{ Init[ () { } ] SetLoot(1); }");
        Assert.False(stray.IsParsed);
        Assert.Equal(ShadowkeySimkinScript.GameRefusalPrefix + "'(' on line 1 stands outside brackets, where only a " +
                     "letter, a digit, white space or one of - : / . _ \\ ~ [ { } may", stray.Refusal);
        Assert.Empty(stray.Members);

        var open = Parse("{ Init[ () { } ]");
        Assert.Equal(ShadowkeySimkinScript.GameRefusalPrefix + "the file ends inside an open '{'", open.Refusal);
        Assert.Empty(open.Members);

        var after = Parse("{ Init[ () { } ] } SetLoot(1);");
        Assert.True(after.IsParsed);
        Assert.Equal(ShadowkeySimkinSkipKind.AfterList, Assert.Single(after.SkippedRuns).Kind);
    }

    /// <summary>
    ///     A label may hold <c>/</c>: <c>//OnDetect[ ()</c> with its body commented out line by line is a member whose
    ///     data starts with <c>(</c> and has no body once comments are dropped, so it is listed with no body and skipped,
    ///     and Init after it is kept, as simkin.dll reads monsters\eglar_thundren.s. Catches: the member lost from the
    ///     listing; the commented body read as code; the file refused for its <c>/</c>.
    /// </summary>
    [Fact]
    public void ACommentedOutMemberIsListedWithNoBody()
    {
        var script = Parse("{\n //OnDetect[ ()\n //{\n //\tA();\n //}]\n Init[ () { } ]\n}");

        Assert.Equal(CommentedOutNames, script.Members.Select(static member => member.Name));
        Assert.Equal(NoBodyThenMethodKinds, script.Members.Select(static member => member.Kind));
        Assert.Equal(OnlyInit, script.Methods.Select(static method => method.Name));
        Assert.Equal("'//OnDetect' (line 2) has no body and is skipped", Assert.Single(script.Notes));
        Assert.Empty(script.SkippedRuns);
    }

    /// <summary>
    ///     Spans run from the first character of the name to the end of the <c>]</c>: Init at 3 for 15, F at 20 for 6; a
    ///     string token's span holds both quotes (offset 12, length 3). Catches: spans that start at the <c>[</c> or end
    ///     before the <c>]</c>; a string span without its quotes.
    /// </summary>
    [Fact]
    public void SpansRunFromTheNameToTheBracket()
    {
        var script = Parse("{\n Init[ (s) { } ]\n F[ 2 ]\n}");

        Assert.Equal((3, 15), (script.Members[0].SourceStart, script.Members[0].SourceLength));
        Assert.Equal((20, 6), (script.Members[1].SourceStart, script.Members[1].SourceLength));
        Assert.Equal(2, script.Members[0].Line);

        var kept = ShadowkeySimkinScript.ParseText("{ M[ () { a(\"q\"); } ] }", "string.s", true);
        var text = Assert.Single(kept.Methods[0].BodyTokens, static token => token.Kind == ShadowkeySimkinTokenKind.String);
        Assert.Equal("q", text.Text);
        Assert.Equal((12, 3), (text.Offset, text.Length));
    }

    /// <summary>
    ///     A parse that keeps tokens holds the body between the outer braces (7 tokens) and, per call, the index of its
    ///     name token (a at 0, b at 2); the public Parse keeps none. Catches: the public Parse retaining tokens; call
    ///     indexes off by one; the braces kept in the body.
    /// </summary>
    [Fact]
    public void KeptTokensAreTheBodyAndCallsPointAtTheirNames()
    {
        var bytes = Encoding.Latin1.GetBytes("{ M[ () { a(b()); } ] }");

        var kept = Assert.Single(ShadowkeySimkinScript.Parse(bytes, "kept.s", true).Methods);
        Assert.True(kept.TokensKept);
        Assert.Equal(KeptBodyTexts, kept.BodyTokens.Select(static token => token.Text));
        Assert.Equal(KeptCallNames, kept.Calls.Select(static call => call.Method));
        Assert.Equal(KeptCallNameTokens, kept.CallNameTokens);

        var plain = Assert.Single(ShadowkeySimkinScript.Parse(bytes, "plain.s").Methods);
        Assert.False(plain.TokensKept);
        Assert.Empty(plain.BodyTokens);
        Assert.Empty(plain.CallNameTokens);
        Assert.Equal(KeptCallNames, plain.Calls.Select(static call => call.Method));
    }

    /// <summary>
    ///     The byte overload and the text overload give the same members, runs and calls for <see cref="WalkFixture" />, and
    ///     both refuse a 65,537-character script with the same reason. Catches: a text overload without the byte budget.
    ///     The projection equality is a consistency check only (the byte overload decodes and calls the text overload).
    /// </summary>
    [Fact]
    public void TheTextOverloadEqualsTheByteOverload()
    {
        var fromBytes = ShadowkeySimkinScript.Parse(Encoding.Latin1.GetBytes(WalkFixture), "walk.s", true);
        var fromText = ShadowkeySimkinScript.ParseText(WalkFixture, "walk.s", true);

        Assert.Equal(Members(fromBytes), Members(fromText));
        Assert.Equal(Runs(fromBytes), Runs(fromText));
        Assert.Equal(Calls(fromBytes), Calls(fromText));
        Assert.Equal(fromBytes.Notes, fromText.Notes);

        const string refusal = "the script is 65537 bytes, more than the reader's 65536-byte budget";
        var long1 = new string(' ', 65537);
        Assert.Equal(refusal, ShadowkeySimkinScript.ParseText(long1, "long.s", true).Refusal);
        Assert.Equal(refusal, ShadowkeySimkinScript.Parse(Encoding.Latin1.GetBytes(long1), "long.s", true).Refusal);
        Assert.Empty(ShadowkeySimkinScript.ParseText(long1, "long.s", true).Members);
    }

    /// <summary>
    ///     A preview shows at most eight tokens, then " ...", and is cut to 117 characters and "..." past 120; a control
    ///     character, and a LF inside a string, are written as <c>\x</c> escapes, so a preview is always one line.
    ///     Catches: an unbounded preview; a raw LF that would break a record's Skipped line in two.
    /// </summary>
    [Fact]
    public void PreviewsAreBoundedAndOneLine()
    {
        var word = new string('a', 20);
        var nine = string.Join(" ", Enumerable.Repeat(word, 9));
        var cut = Assert.Single(Parse(nine + " { Init[ () { } ] }").SkippedRuns);
        Assert.Equal(9, cut.TokenCount);
        Assert.Equal(string.Join(" ", Enumerable.Repeat(word, 5)) + " " + new string('a', 12) + "...", cut.Preview);
        Assert.Equal(120, cut.Preview.Length);

        var control = Assert.Single(Parse((char)0x01 + " \"a\nb\" { Init[ () { } ] }").SkippedRuns);
        Assert.Equal(2, control.TokenCount);
        Assert.Equal(@"\x01 ""a\x0Ab""", control.Preview);
    }

    private static ShadowkeySimkinScript Parse(string text)
    {
        return ShadowkeySimkinScript.Parse(Encoding.Latin1.GetBytes(text), "members.s");
    }

    private static List<string> Members(ShadowkeySimkinScript script)
    {
        return script.Members.Select(static member => string.Join("|", member.Name, member.Kind,
            string.Join(",", member.Parameters), member.Line, member.SourceStart, member.SourceLength)).ToList();
    }

    private static List<string> Runs(ShadowkeySimkinScript script)
    {
        return script.SkippedRuns.Select(static run => string.Join("|", run.Kind, run.TokenCount, run.Line,
            run.SourceStart, run.SourceLength, run.AllIdentifiers, run.Preview)).ToList();
    }

    private static List<string> Calls(ShadowkeySimkinScript script)
    {
        return script.Methods.SelectMany(static method => method.Calls)
            .Select(static call => call.Describe() + "|" + call.Line).ToList();
    }
}
