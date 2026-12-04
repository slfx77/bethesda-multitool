using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of BMT's short readings of the Shadowkey menu heads
///     (<see cref="ShadowkeyMenuConditions" />) on the retail application directory, mounted through
///     <see cref="LooseFileSystem" /> as <c>ShadowkeyMenuRecordsRetailTests</c> mounts it. The operator counts are the
///     census of <c>TestOutput/mobile-20261111/SK-DIALOGUE/measure/reader-walk.txt</c> section 5 (lines 218 to 233), whose
///     walk copies the reader's tokenizer and member walk and counts the operators of every head of a kept method by the
///     same rejoin rule, written and run apart from this code; the rescueconvo.s pins rest on the file itself, copied
///     with its sha256 to <c>TestOutput/mobile-20261111/SK-MENU-CONDITIONS/measure/delfhide_rescueconvo.s.txt</c> (cited by
///     the script's own line numbers). Every pin waits for the first real-data run of the BUILT package; a difference
///     there is investigated against the rule, never repinned to what the product prints. Lines count CR LF, LF and a
///     lone CR each as one line end.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ShadowkeyMenuConditionsRetailTests
{
    /// <summary>The operators in the census's order (reader-walk.txt lines 219 to 231).</summary>
    private static readonly string[] OperatorNames =
        ["=", "==", "!=", "<", ">", "<=", ">=", "!", "&&", "||", "and", "or", "not"];

    /// <summary>
    ///     Over every script, in <see cref="OperatorNames" /> order: the all-scripts column of reader-walk.txt lines 219
    ///     to 231, except = 1,502: the census's 1,506 (reader-walk.txt line 219, Measured) less the 4 in the heads of the
    ///     one method cut into no blocks (SK-MENU-CONDITIONS/measure/brazier-heads.txt lines 4 to 10, Measured); see
    ///     <see cref="TheHeadOperatorsAreTheCensus" />.
    /// </summary>
    private static readonly int[] AllScripts = [1502, 0, 377, 273, 71, 37, 11, 0, 0, 0, 92, 41, 79];

    /// <summary>
    ///     Over the 499 menu scripts, in <see cref="OperatorNames" /> order: the menu column of reader-walk.txt lines 219
    ///     to 231.
    /// </summary>
    private static readonly int[] MenuScripts = [581, 0, 176, 58, 8, 0, 0, 0, 0, 0, 45, 30, 6];

    /// <summary>
    ///     delfhide\rescueconvo.s's variant headers in Lines (measure/delfhide_rescueconvo.s.txt): Dice01 assigns
    ///     <c>Roll2 = Random (1,3);</c> at line 17 in its body and tests Roll2 in three ifs of the body (keyword lines 18,
    ///     26 and 34, braces 19, 27 and 35); Dice02 assigns <c>Roll = Random (1,5);</c> at line 46 and tests Roll in five
    ///     (keyword lines 47, 56, 65, 73 and 82, braces 48, 57, 66, 74 and 83). No loop, no other assignment of either
    ///     name, and every variant clears the menu (lines 20, 28, 36, 49, 58, 67, 75 and 84) before its first item.
    /// </summary>
    private static readonly string[] RescueHeaders =
    [
        "  1, line 19: when Roll2 = 1 (always 1 on menu)",
        "  2, line 27: when Roll2 = 2 (unreachable on menu)",
        "  3, line 35: when Roll2 = 3 (unreachable on menu)",
        "  1, line 48: when Roll = 1 (menu roll: 1 to 3)",
        "  2, line 57: when Roll = 2 (menu roll: 1 to 3)",
        "  3, line 66: when Roll = 3 (menu roll: 1 to 3)",
        "  4, line 74: when Roll = 4 (unreachable on menu)",
        "  5, line 83: when Roll = 5 (unreachable on menu)"
    ];

    /// <summary>
    ///     delfhide\rescueconvo.s's Conditions: each stored head on one line (the blanks inside Dice02's parentheses
    ///     dropped at the ends) with its keyword line, then the reading (the same file and lines as
    ///     <see cref="RescueHeaders" />).
    /// </summary>
    private static readonly string[] RescueConditions =
    [
        "Dice01.1, line 19: if (Roll2 = 1) [line 18] => when Roll2 = 1 (always 1 on menu)",
        "Dice01.2, line 27: if (Roll2 = 2) [line 26] => when Roll2 = 2 (unreachable on menu)",
        "Dice01.3, line 35: if (Roll2 = 3) [line 34] => when Roll2 = 3 (unreachable on menu)",
        "Dice02.1, line 48: if (Roll = 1) [line 47] => when Roll = 1 (menu roll: 1 to 3)",
        "Dice02.2, line 57: if (Roll = 2) [line 56] => when Roll = 2 (menu roll: 1 to 3)",
        "Dice02.3, line 66: if (Roll = 3) [line 65] => when Roll = 3 (menu roll: 1 to 3)",
        "Dice02.4, line 74: if (Roll = 4) [line 73] => when Roll = 4 (unreachable on menu)",
        "Dice02.5, line 83: if (Roll = 5) [line 82] => when Roll = 5 (unreachable on menu)"
    ];

    private static readonly Dictionary<string, List<ShadowkeyScriptZoneRows>> NoRows = new(StringComparer.Ordinal);

    /// <summary>
    ///     The operators of every if, while, for, foreach and switch head (case labels are not heads) of every kept
    ///     method, counted by <see cref="ShadowkeyMenuConditions.OperatorsOf" />, are the census of reader-walk.txt lines
    ///     219 to 231 (all scripts | menu scripts; line 232: the words are spelled and, or, not only). The menu scripts
    ///     are the 499 that add an item (<see cref="ShadowkeyMenuReader.HasAnchor" />; menu-totals.txt line 8). One
    ///     difference: the census finds heads in the token stream, so it also counts the heads of the one kept method the
    ///     reader cuts into no blocks (crypt1\brazier.s OnUse: reader-walk.txt section 4, lines 203 to 210;
    ///     review-r11.txt lines 4 to 10, where the blocks opened by a head are the census's 2,385 less that method's
    ///     switch). Its heads hold exactly four = and no other operator (SK-MENU-CONDITIONS/measure/brazier-heads.txt
    ///     lines 4 to 10, Measured: <c>if(saved_X = 0)</c> at source lines 20, 26, 32 and 38, <c>switch(pot)</c> at line
    ///     18 with none), so = over all scripts is the census's 1,506 (Measured) less those 4 (Measured), and every other
    ///     all-scripts count is the census's; that method is in no menu script (reader-walk.txt line 203: 0 in menu
    ///     scripts), so the menu column is the census's. A head inside a statement's parentheses would be a census head
    ///     and no block: no head keyword follows another token on its line outside a comment
    ///     (measure/heads-mid-statement.txt lines 6 and 7; a split across lines is not searched).
    ///     Catches: != read as ! and =; the words matched with case; case labels or else counted as heads.
    /// </summary>
    [Fact]
    public void TheHeadOperatorsAreTheCensus()
    {
        var all = new Dictionary<string, int>(StringComparer.Ordinal);
        var menu = new Dictionary<string, int>(StringComparer.Ordinal);
        var menuScripts = 0;

        foreach (var script in Parsed())
        {
            var isMenu = ShadowkeyMenuReader.HasAnchor(script);
            menuScripts += isMenu ? 1 : 0;
            var methods = script.Script.Methods;
            for (var m = 0; m < script.Bodies.Count; m++)
            {
                foreach (var block in script.Bodies[m].Blocks)
                {
                    if (block.Kind is not (ShadowkeySimkinBlockKind.If or ShadowkeySimkinBlockKind.While
                        or ShadowkeySimkinBlockKind.For or ShadowkeySimkinBlockKind.Foreach
                        or ShadowkeySimkinBlockKind.Switch))
                    {
                        continue;
                    }

                    foreach (var name in ShadowkeyMenuConditions.OperatorsOf(methods[m].BodyTokens,
                                 block.HeadFirstToken, block.HeadTokenCount))
                    {
                        all[name] = all.GetValueOrDefault(name) + 1;
                        if (isMenu)
                        {
                            menu[name] = menu.GetValueOrDefault(name) + 1;
                        }
                    }
                }
            }
        }

        Assert.Equal(499, menuScripts);
        Assert.Equal(AllScripts, OperatorNames.Select(name => all.GetValueOrDefault(name)));
        Assert.Equal(MenuScripts, OperatorNames.Select(name => menu.GetValueOrDefault(name)));
    }

    /// <summary>
    ///     delfhide\rescueconvo.s reads its rolls by C3: each if's bare name was last assigned <c>Random(A, B)</c> in the
    ///     body that holds the if, so its header and Conditions show the same route-qualified bounds (see
    ///     <see cref="RescueHeaders" />). Catches: the bare name kept (<c>Roll2 (a bare name) = 1</c>); the bounds
    ///     swapped or read from the other method's Random; a cleared variant marked "no ClearMenu before".
    /// </summary>
    [Fact]
    public void TheRollsOfRescueConvoReadTheirRandom()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root == null, RealAssetPaths.SkipMessage("Shadowkey (N-Gage) application directory"));
        using var install = new LooseFileSystem(root);
        var records = new RecordCollection();
        ShadowkeyRecordSource.Populate(install, records, TestContext.Current.CancellationToken);
        var menus = records.GenericRecords.Where(record => record.RecordType == ShadowkeyRecordSource.MenuRecordType)
            .ToDictionary(record => (string)record.Fields["Script"]!, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(16562, records.GenericRecords.Count);
        Assert.Equal(517, menus.Count);
        string[] Field(string key, string field) => ((string)menus[key].Fields[field]!).Split('\n');
        var lines = Field(@"delfhide\rescueconvo.s", "Lines");
        var headers = lines.Where(line => line.Length > 2 && line.StartsWith("  ", StringComparison.Ordinal) &&
                                         char.IsAsciiDigit(line[2])).ToArray();
        Assert.Equal(RescueHeaders, headers);
        Assert.Equal(RescueConditions, Field(@"delfhide\rescueconvo.s", "Conditions"));
        foreach (var text in new[] { "I understand you rescued Birgitta, we are grateful.", "Thank you, for freeing Birgitta.",
                     "With Birgitta free we have a chance for peace." })
        {
            Assert.Contains("    \"" + text + "\"", lines);
        }
        Assert.Contains(Field("ghchestgold.s", "Items"), row => row.Contains("You find ", StringComparison.Ordinal) &&
            row.Contains("Roll", StringComparison.Ordinal));
        Assert.False(menus["ghchestgold.s"].Fields.ContainsKey("Conditions"));
        Assert.Contains(Field(@"dstar_e\pitfan_convo.s", "Conditions"),
            row => row.Contains("Speak = 4 (menu roll: 1 to 6)", StringComparison.Ordinal));

        // Makor calls Random directly in an if that invokes another method instead of adding an item.
        var makor = Parsed().Single(script => script.Key == @"delfhide\makor_convo.s");
        var method = makor.Script.Methods.Select((m, i) => (Method: m, Body: makor.Bodies[i]))
            .Single(pair => pair.Method.Calls.Any(call => call.Method == "Random"));
        var block = Assert.Single(method.Body.Blocks, row => row.KeywordToken >= 0 &&
            method.Method.BodyTokens[row.KeywordToken].Line == 87);
        Assert.Equal("Random(1,3) = 1 (always 1 on menu)",
            new ShadowkeyMenuConditionReader(method.Method, method.Body, ShadowkeyRollHost.Menu).Read(block).Text);
    }

    /// <summary>
    ///     Every head the menu reader builds over the 499 menu scripts carries a reading (none only where no rule reads
    ///     it), and the number of heads with no reading is printed, by kind, not pinned (no census counts it). Catches: a
    ///     head built without its reading (the menu reader building a head without asking the conditions reader).
    /// </summary>
    [Fact]
    public void EveryMenuHeadCarriesAReading()
    {
        var token = TestContext.Current.CancellationToken;
        var heads = new Dictionary<(string Key, int Member, int Block), ShadowkeyMenuHead>();

        foreach (var script in Parsed().Where(ShadowkeyMenuReader.HasAnchor))
        {
            var members = ShadowkeyMenuReader.Read(script, null, token).Members;
            for (var m = 0; m < members.Count; m++)
            {
                var member = members[m];
                var within = member.Variants.SelectMany(static v => v.Heads)
                    .Concat(member.Variants.SelectMany(static v => v.Entries).SelectMany(static e => e.Within))
                    .Concat(member.Outside.SelectMany(static e => e.Within));
                foreach (var head in within)
                {
                    heads.TryAdd((script.Key, m, head.BlockId), head);
                }
            }
        }

        Assert.NotEmpty(heads);
        Assert.All(heads.Values, static head => Assert.NotNull(head.Reading));

        var unread = heads.Values.Where(static head => head.Reading is { Text: null }).ToList();
        var byKind = unread.GroupBy(static head => head.Kind).OrderBy(static g => g.Key)
            .Select(static g => string.Create(CultureInfo.InvariantCulture, $"{g.Key} {g.Count()}"));
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"menu heads {heads.Count}; with no reading {unread.Count} ({string.Join(", ", byKind)})"));
    }

    /// <summary>The parsed scripts of the internal script-record build over the retail script index (1,535 files).</summary>
    private static List<ShadowkeyParsedScript> Parsed()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Shadowkey (N-Gage) application directory"));
        Assert.SkipWhen(
            !File.Exists(Path.Combine(root, "azra.s")),
            RealAssetPaths.SkipMessage("Shadowkey script files"));

        var token = TestContext.Current.CancellationToken;
        using var install = new LooseFileSystem(root);
        var scripts = ShadowkeyScriptInventory.List(install, "", token);
        var parsed = new List<ShadowkeyParsedScript>();
        _ = ShadowkeyScriptRecords.Build(install, scripts, NoRows, ShadowkeyScriptInventory.MaximumScriptBytes,
            ShadowkeyScriptRecords.MaximumSourceBytes, parsed, token);
        Assert.Equal(1535, parsed.Count);
        return parsed;
    }
}
