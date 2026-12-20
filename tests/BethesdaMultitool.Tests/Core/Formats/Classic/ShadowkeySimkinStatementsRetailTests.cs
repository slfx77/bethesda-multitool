using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the statement cut (<see cref="ShadowkeySimkinStatements" />) on the retail
///     application directory: the Members lines of the script records (<c>SSIM</c>) and, for the census pins, the parsed
///     scripts of the internal script-record build over the retail script index. Every expected value is a measurement
///     by a census script whose member walk copies the reader's and whose statement cut is its own, written and run apart
///     from this code, under <c>TestOutput/mobile-20261111/SK-DIALOGUE/measure/</c>: reader-walk.txt (R2),
///     reader-census-r9.txt (R9), review-r10.txt (R10) and review-r11.txt (R11), cited by file and line at each pin.
///     Since the reader follows simkin.dll's own tree reader (2026-12-18), the same three scripts were rerun with their
///     member walk replaced by one written from that rule (TestOutput/mobile-20261111/RE-PLAN/tools/sk08_rerun.py,
///     outputs in RE-PLAN/answers/sk08-rerun/); a pin it moved cites that rerun.
///     Every pin waits for the first real-data run of the BUILT package; a difference there is investigated against the
///     cut's rule, never repinned to what the product prints. Line numbers count CR LF, LF and a lone CR each as one line end.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ShadowkeySimkinStatementsRetailTests
{
    /// <summary>
    ///     almatheaconvo.s's six kept methods with their counts (lines: review-r10.txt lines 25 to 30; statements and
    ///     blocks: review-r11.txt lines 18, 46, 51, 61, 68 and 73).
    /// </summary>
    private static readonly string[] AlmatheaMembers =
    [
        "Init(s), line 3: 27 statements, 12 blocks",
        "End1(), line 73: 4 statements",
        "MoreResponse(s), line 81: 9 statements",
        "YesResponse(s), line 94: 6 statements",
        "WhereResponse(s), line 104: 4 statements",
        "MenuQuit(s), line 112: 1 statement"
    ];

    /// <summary>The keyword lines of the seven heads whose keyword is not first in its statement (review-r10.txt lines 179 to 185).</summary>
    private static readonly int[] PedestalHeadLines = [131, 139, 147, 155, 163, 171, 179];

    /// <summary>The methods of those seven heads, crypt2\pedestal_entity.s's ClientShowCrystal1 to 7 (sk08-rerun review-r10.txt).</summary>
    private static readonly string[] CrystalMethods =
    [
        "ClientShowCrystal1", "ClientShowCrystal2", "ClientShowCrystal3", "ClientShowCrystal4", "ClientShowCrystal5",
        "ClientShowCrystal6", "ClientShowCrystal7"
    ];

    /// <summary>The <c>{</c> lines and kinds of the two deepest blocks (review-r11.txt lines 76 and 77).</summary>
    private static readonly (int Line, ShadowkeySimkinBlockKind Kind)[] DeepestBlocks =
        [(142, ShadowkeySimkinBlockKind.If), (148, ShadowkeySimkinBlockKind.Else)];

    private static readonly Dictionary<string, List<ShadowkeyScriptZoneRows>> NoRows = new(StringComparer.Ordinal);

    private static readonly string[] Owners = ["GetPlayer()", "Level", "GetOpener()"];

    private static readonly ShadowkeySimkinBlockKind[] HeadKinds =
    [
        ShadowkeySimkinBlockKind.If,
        ShadowkeySimkinBlockKind.While,
        ShadowkeySimkinBlockKind.For,
        ShadowkeySimkinBlockKind.Foreach,
        ShadowkeySimkinBlockKind.Switch
    ];

    /// <summary>
    ///     Exactly one Members line over all script records is unstructured: crypt1\brazier.s's OnUse, ending
    ///     <c>: unstructured: a head whose ) is not followed by { at line 20</c> (reader-walk.txt lines 203 to 207: 1
    ///     member, 0 in menu scripts, the first form at L20/A20; its parameters are in no output, so the line is compared by
    ///     its name and this ending). Catches: none (a structure forced over the form); more (a rule that refuses retail
    ///     forms the census reads as structured).
    /// </summary>
    [Fact]
    public void OneRetailMethodIsUnstructured()
    {
        var scripts = Scripts(Populate());

        var unstructured = scripts
            .SelectMany(r => MemberLines(r).Select(line => (Key: KeyOf(r), Line: line)))
            .Where(static item => item.Line.Contains(": unstructured: ", StringComparison.Ordinal))
            .ToList();
        var only = Assert.Single(unstructured);
        Assert.Equal(@"crypt1\brazier.s", only.Key);
        Assert.StartsWith("OnUse(", only.Line, StringComparison.Ordinal);
        Assert.EndsWith(": unstructured: a head whose ) is not followed by { at line 20", only.Line,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     almatheaconvo.s's Members lines are exactly the six of the design's worked example: its member lines are those
    ///     of review-r10.txt lines 25 to 30; the statements and blocks of each method are review-r11.txt lines 18 (Init:
    ///     27 statements, 12 blocks), 46 (End1: 4), 51 (MoreResponse: 9), 61 (YesResponse: 6), 68 (WhereResponse: 4) and
    ///     73 (MenuQuit: 1), each with no block but Init's. Catches: head calls counted as statements (Init 38); the body
    ///     counted as a block (13).
    /// </summary>
    [Fact]
    public void AlmatheaconvoCountsItsStatementsAndBlocks()
    {
        var scripts = Scripts(Populate());

        Assert.Equal(AlmatheaMembers, MemberLines(ByKey(scripts, "almatheaconvo.s")));
    }

    /// <summary>
    ///     No Unclosed statement over every kept body (sk08-rerun review-r10.txt: 3b.unclosed_statement_seg 0). The one
    ///     the census had, dstar_e\thief_convoasdf.s Init (review-r10.txt lines 203 to 205: the one call whose <c>)</c>
    ///     does not exist), is in a file simkin.dll refuses, which is no longer read. Not exposed to the one unstructured
    ///     method: its units hold none (review-r11.txt line 15). Catches: a statement left open at a body's end (a depth
    ///     carried across statements); a refused file read.
    /// </summary>
    [Fact]
    public void NoRetailStatementIsUnclosed()
    {
        var unclosed = Bodies(Parsed())
            .SelectMany(b => b.Body.Statements.Where(static s => s.Kind == ShadowkeySimkinStatementKind.Unclosed)
                .Select(s => (b.Script.Key, b.Method.Name, Line: ShadowkeySimkinLines.LineOf(b.Script.LineStarts, s.SourceStart))))
            .ToList();

        Assert.Empty(unclosed);
    }

    /// <summary>
    ///     Over every kept body exactly one is unstructured, crypt1\brazier.s OnUse, and it places none of its calls
    ///     (CallPlaces empty) while the reader's Calls of that method are kept as they are, not empty (review-r11.txt line
    ///     15: 6 call statements and 1 assigned call among its units); every structured body places each call once (the
    ///     helper <see cref="Bodies" /> asserts it). Catches: a partial structure or a call placed in an unstructured
    ///     method; a call dropped or placed twice at scale.
    /// </summary>
    [Fact]
    public void TheUnstructuredMethodPlacesNoCall()
    {
        var unstructured = Bodies(Parsed()).Where(static b => b.Body.Unstructured is not null).ToList();

        var only = Assert.Single(unstructured);
        Assert.Equal(@"crypt1\brazier.s", only.Script.Key);
        Assert.Equal("OnUse", only.Method.Name);
        Assert.Empty(only.Body.CallPlaces);
        Assert.Empty(only.Body.Blocks);
        Assert.Empty(only.Body.Statements);
        Assert.NotEmpty(only.Method.Calls);
    }

    /// <summary>
    ///     Over every kept body, the receiver-less AddStaticItem and AddMenuItem calls that stand in a statement and whose
    ///     <c>(</c> closes: 3,824 and 2,304, in 499 scripts (reader-walk.txt lines 147, 155 and 163; reader-census-r9.txt
    ///     lines 2 to 5). Not exposed to the one unstructured method: crypt1\brazier.s holds no such call statement (it
    ///     is no menu script: reader-walk.txt line 203). Catches: the call that never closes counted (3,825 and 500);
    ///     calls in heads counted.
    /// </summary>
    [Fact]
    public void ItemCallStatementsFollowTheCensus()
    {
        var bodies = Bodies(Parsed());

        Assert.Equal(3824, bodies.Sum(b => ItemCalls(b, "AddStaticItem")));
        Assert.Equal(2304, bodies.Sum(b => ItemCalls(b, "AddMenuItem")));
        Assert.Equal(499, MenuScripts(bodies).Count);
    }

    /// <summary>
    ///     The deepest block over every kept body has depth 10 (the body is 0) and there are two, both in
    ///     erthcave\skelosteeth.s Init: an If whose <c>{</c> is on line 142 and an Else on line 148 (review-r11.txt lines
    ///     75 to 77: two braces at depth 10 over all kept methods, none deeper; review-r10.txt line 172 for the body as
    ///     0). Not exposed to the one unstructured method (crypt1\brazier.s OnUse): the product's blocks are a subset of
    ///     the census's, and both census braces at depth 10 are in erthcave\skelosteeth.s Init. Catches: the body counted
    ///     as depth 1 (11).
    /// </summary>
    [Fact]
    public void TheDeepestBlockIsTen()
    {
        var bodies = Bodies(Parsed());

        Assert.Equal(10, bodies.SelectMany(static b => b.Body.Blocks).Max(static block => block.Depth));
        var deepest = bodies
            .SelectMany(b => b.Body.Blocks.Where(static block => block.Depth == 10).Select(block => (b.Script.Key,
                b.Method.Name, ShadowkeySimkinLines.LineOf(b.Script.LineStarts, b.Method.BodyTokens[block.OpenToken].Offset),
                block.Kind)))
            .ToList();
        Assert.Equal(DeepestBlocks.Select(static d => (@"erthcave\skelosteeth.s", "Init", d.Line, d.Kind)), deepest);
    }

    /// <summary>
    ///     Every <c>{</c> opened by a head keyword over every structured kept body is a block of that keyword: 2,383, that
    ///     is 2,384 in the census over every kept method (sk08-rerun review-r10.txt and review-r11.txt R11a; 2,385 before
    ///     the three refused files left) less the one in crypt1\brazier.s OnUse, which stays unstructured. In exactly
    ///     seven the keyword is not the first token of its statement, one in each of crypt2\pedestal_entity.s's
    ///     ClientShowCrystal1 to 7 (OnUse's body held them before its own data run was read as the game reads it) with
    ///     the keyword on lines 131, 139, ..., 179, each an If (sk08-rerun review-r10.txt, the 3a lines) whose statement
    ///     before it is a call assigned to <c>cry</c>; none of the seven is in the unstructured method. Catches: the
    ///     keyword-first rule (those seven read as plain blocks, their assigned call swallowed into a head); the
    ///     unstructured method's switch counted (2,384); the crystal methods left inside OnUse.
    /// </summary>
    [Fact]
    public void HeadsAfterAStatementAreBlocksOfTheirKeyword()
    {
        var bodies = Bodies(Parsed());

        var headed = bodies.SelectMany(b => b.Body.Blocks.Where(static block => HeadKinds.Contains(block.Kind))
            .Select(block => (Body: b, Block: block))).ToList();
        Assert.Equal(2383, headed.Count);
        var notFirst = headed.Where(static item => StatementBefore(item.Body, item.Block) is not null).ToList();
        Assert.Equal(7, notFirst.Count);
        Assert.Equal(CrystalMethods, notFirst.Select(static item => item.Body.Method.Name));
        Assert.All(notFirst, item =>
        {
            Assert.Equal(@"crypt2\pedestal_entity.s", item.Body.Script.Key);
            Assert.Equal(ShadowkeySimkinBlockKind.If, item.Block.Kind);
            var before = StatementBefore(item.Body, item.Block)!;
            Assert.Equal(ShadowkeySimkinStatementKind.Call, before.Kind);
            Assert.Equal("cry", before.AssignedTo);
        });
        Assert.Equal(PedestalHeadLines, notFirst.Select(static item => ShadowkeySimkinLines.LineOf(
            item.Body.Script.LineStarts, item.Body.Method.BodyTokens[item.Block.KeywordToken].Offset)));
    }

    /// <summary>
    ///     In the kept bodies of the 499 menu scripts: 858 If, 448 Else, 19 Switch, 74 Case and 7 While blocks, 114
    ///     Return statements and 1,163 assignments (an Assignment, or a Call assigned to a target) (reader-census-r9.txt
    ///     line 26; the census's definitions on its line 23 count keywords and its own statement runs; that they agree
    ///     with these rules on every structured body is Inferred, for example a <c>return</c> that is not first in its
    ///     statement would count there and not here). crypt1\brazier.s is no menu script (reader-walk.txt line 203), so
    ///     its unstructured method is outside these counts. Catches: an else or a case dropped; assigned
    ///     calls left out of the assignments (fewer); compared operators split into assignments (more).
    /// </summary>
    [Fact]
    public void TheMenuScriptsBlocksAndStatementsFollowTheCensus()
    {
        var bodies = Bodies(Parsed());
        var menus = MenuScripts(bodies);
        var inMenus = bodies.Where(b => menus.Contains(b.Script.Key)).ToList();

        Assert.Equal(499, menus.Count);
        Assert.Equal(858, BlocksOf(inMenus, ShadowkeySimkinBlockKind.If));
        Assert.Equal(448, BlocksOf(inMenus, ShadowkeySimkinBlockKind.Else));
        Assert.Equal(19, BlocksOf(inMenus, ShadowkeySimkinBlockKind.Switch));
        Assert.Equal(74, BlocksOf(inMenus, ShadowkeySimkinBlockKind.Case));
        Assert.Equal(7, BlocksOf(inMenus, ShadowkeySimkinBlockKind.While));
        var statements = inMenus.SelectMany(static b => b.Body.Statements).ToList();
        Assert.Equal(114, statements.Count(static s => s.Kind == ShadowkeySimkinStatementKind.Return));
        Assert.Equal(1163, statements.Count(static s =>
            s.Kind == ShadowkeySimkinStatementKind.Assignment || s.AssignedTo is not null));
    }

    /// <summary>
    ///     Over every kept body: the calls assigned to a target whose chain starts with <c>GetPlayer()</c>, <c>Level</c> or
    ///     <c>GetOpener()</c> are 1,271 (289, 971 and 11), each with a bare name as its target (review-r10.txt lines 307
    ///     and 329 to 335; none in the unstructured method: review-r11.txt lines 16 and 17); the 17 calls on <c>self</c>
    ///     naming a kept method of their script are each their statement's last call (review-r11.txt lines 78 to 95: 17
    ///     calls, each its statement's last call, each statement exactly <c>self.Name(...);</c>; none in the unstructured
    ///     method). Catches: an assigned call read as an assignment (0); a chain's first call taken (the self calls not
    ///     final).
    /// </summary>
    [Fact]
    public void AssignedCallsAndSelfCallsFollowTheCensus()
    {
        var bodies = Bodies(Parsed());

        var assigned = bodies.SelectMany(b => b.Body.Statements
                .Where(static s => s.Kind == ShadowkeySimkinStatementKind.Call && s.AssignedTo is not null)
                .Select(s => (Owner: OwnerOf(b.Method.Calls[s.CallOrdinal!.Value]), Target: s.AssignedTo!)))
            .Where(static item => item.Owner is not null)
            .ToList();
        Assert.Equal(1271, assigned.Count);
        Assert.Equal(289, assigned.Count(static item => item.Owner == "GetPlayer()"));
        Assert.Equal(971, assigned.Count(static item => item.Owner == "Level"));
        Assert.Equal(11, assigned.Count(static item => item.Owner == "GetOpener()"));
        Assert.All(assigned, static item => Assert.True(IsBareName(item.Target), item.Target));

        var self = bodies.SelectMany(b => b.Body.CallPlaces.Where(p =>
            {
                var call = b.Method.Calls[p.CallOrdinal];
                return string.Equals(call.Receiver, "self", StringComparison.Ordinal) &&
                       b.Script.Script.Methods.Any(m => string.Equals(m.Name, call.Method, StringComparison.Ordinal));
            }))
            .ToList();
        Assert.Equal(17, self.Count);
        Assert.All(self, static place => Assert.True(place.IsFinal));
    }

    /// <summary>The receiver-less calls of one name in a body that stand in a statement and whose <c>(</c> closes.</summary>
    private static int ItemCalls(ParsedBody body, string name)
    {
        return body.Body.CallPlaces.Count(p => p.StatementOrdinal is not null && p.IsClosed &&
                                               body.Method.Calls[p.CallOrdinal].Receiver.Length == 0 &&
                                               string.Equals(body.Method.Calls[p.CallOrdinal].Method, name,
                                                   StringComparison.Ordinal));
    }

    /// <summary>The scripts with at least one receiver-less AddStaticItem or AddMenuItem call statement in a kept method.</summary>
    private static HashSet<string> MenuScripts(List<ParsedBody> bodies)
    {
        return bodies.Where(static b => ItemCalls(b, "AddStaticItem") + ItemCalls(b, "AddMenuItem") > 0)
            .Select(static b => b.Script.Key)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static int BlocksOf(List<ParsedBody> bodies, ShadowkeySimkinBlockKind kind)
    {
        return bodies.Sum(b => b.Body.Blocks.Count(block => block.Kind == kind));
    }

    /// <summary>
    ///     The statement the head of <paramref name="block" /> ends, when its keyword is not the first token since the last
    ///     <c>;</c> at depth 0, <c>{</c> or <c>}</c>: a statement that ends right before the keyword and is not one that a
    ///     <c>;</c> at depth 0 ended; else null.
    /// </summary>
    private static ShadowkeySimkinStatement? StatementBefore(ParsedBody body, ShadowkeySimkinBlock block)
    {
        var keyword = block.KeywordToken;
        if (keyword <= 0)
        {
            return null;
        }

        var before = body.Body.Statements.FirstOrDefault(s => s.FirstToken + s.TokenCount == keyword);
        if (before is null)
        {
            return null;
        }

        var endedBySemicolon = body.Method.BodyTokens[keyword - 1].Is(";") &&
                               before.Kind != ShadowkeySimkinStatementKind.Unclosed;
        return endedBySemicolon ? null : before;
    }

    /// <summary>The owner a call chain starts with (<c>GetPlayer()</c>, <c>Level</c>, <c>GetOpener()</c>), or null.</summary>
    private static string? OwnerOf(ShadowkeySimkinCall call)
    {
        if (call.Receiver.Length == 0)
        {
            var bare = call.Method + "()";
            return call.Arguments.Count == 0 && Owners.Contains(bare) ? bare : null;
        }

        return Owners.FirstOrDefault(owner => string.Equals(call.Receiver, owner, StringComparison.Ordinal) ||
                                              call.Receiver.StartsWith(owner + ".", StringComparison.Ordinal));
    }

    private static bool IsBareName(string target)
    {
        return target.Length > 0 && (char.IsLetter(target[0]) || target[0] == '_') &&
               target.All(static c => char.IsLetterOrDigit(c) || c == '_');
    }

    /// <summary>
    ///     Every kept method of every parsed script with its body. Checked on the way, for every pin that reads it: a
    ///     structured body places each of its method's calls exactly once, in order (CallPlaces holds the ordinals 0 to
    ///     Calls.Count - 1, each once), each in exactly one of a statement and a head; an unstructured body places none.
    /// </summary>
    private static List<ParsedBody> Bodies(List<ShadowkeyParsedScript> parsed)
    {
        var bodies = new List<ParsedBody>();
        foreach (var script in parsed)
        {
            Assert.Equal(script.Script.Methods.Count, script.Bodies.Count);
            for (var m = 0; m < script.Bodies.Count; m++)
            {
                var method = script.Script.Methods[m];
                var body = script.Bodies[m];
                if (body.Unstructured is null)
                {
                    Assert.Equal(Enumerable.Range(0, method.Calls.Count),
                        body.CallPlaces.Select(static p => p.CallOrdinal));
                    Assert.All(body.CallPlaces,
                        static p => Assert.True((p.StatementOrdinal is null) != (p.HeadBlockId is null)));
                }
                else
                {
                    Assert.Empty(body.CallPlaces);
                }

                bodies.Add(new ParsedBody(script, method, body));
            }
        }

        return bodies;
    }

    /// <summary>The parsed scripts of the internal script-record build over the retail script index (1,535 files).</summary>
    private static List<ShadowkeyParsedScript> Parsed()
    {
        var root = Root();
        var token = TestContext.Current.CancellationToken;
        using var install = new LooseFileSystem(root);
        var scripts = ShadowkeyScriptInventory.List(install, "", token);
        var parsed = new List<ShadowkeyParsedScript>();
        var records = ShadowkeyScriptRecords.Build(install, scripts, NoRows, ShadowkeyScriptInventory.MaximumScriptBytes,
            ShadowkeyScriptRecords.MaximumSourceBytes, parsed, token);

        Assert.Equal(1535, scripts.Count);
        Assert.Equal(1535, records.Count);
        Assert.Equal(1535, parsed.Count);
        return parsed;
    }

    private static List<GenericEsmRecord> Populate()
    {
        var records = new RecordCollection();
        using var install = new LooseFileSystem(Root());
        ShadowkeyRecordSource.Populate(install, records, TestContext.Current.CancellationToken);
        return records.GenericRecords;
    }

    private static string Root()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Shadowkey (N-Gage) application directory"));
        Assert.SkipWhen(
            !File.Exists(Path.Combine(root, "azra.s")),
            RealAssetPaths.SkipMessage("Shadowkey script files"));
        return root;
    }

    private static List<GenericEsmRecord> Scripts(List<GenericEsmRecord> records)
    {
        return records.Where(r => r.RecordType == ShadowkeyRecordSource.ScriptRecordType).ToList();
    }

    private static string[] MemberLines(GenericEsmRecord record)
    {
        return record.Fields.GetValueOrDefault("Members") is string members ? members.Split('\n') : [];
    }

    private static string KeyOf(GenericEsmRecord record)
    {
        return ShadowkeyScriptFiles.Normalize((string)record.Fields["File"]!);
    }

    private static GenericEsmRecord ByKey(List<GenericEsmRecord> scripts, string key)
    {
        return scripts.Single(r => KeyOf(r) == key);
    }

    /// <summary>One kept method of one parsed script, with its body.</summary>
    private sealed record ParsedBody(ShadowkeyParsedScript Script, ShadowkeySimkinMethod Method, ShadowkeySimkinBody Body);
}
