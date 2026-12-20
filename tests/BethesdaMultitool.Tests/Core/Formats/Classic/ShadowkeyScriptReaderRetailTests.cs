using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the reader fields of the Shadowkey script records (<c>SSIM</c>: Reader,
///     Members, Skipped, ReaderNotes) on the retail application directory, mounted as
///     <c>ShadowkeyScriptRecordsRetailTests</c> mounts it. Every expected value is a measurement by a census script whose
///     member walk is a copy of the reader's, written and run apart from this code, under
///     <c>TestOutput/mobile-20261111/SK-DIALOGUE/measure/</c>: reader-walk.txt (R2), reader-census-r9.txt (R9),
///     review-r10.txt (R10) and script-files.txt (M7); since the reader follows simkin.dll's own tree reader
///     (2026-12-18), the member walk's pins are TestOutput/mobile-20261111/RE-PLAN/answers/SK08-simkin-reader-census.txt
///     (RE-PLAN/tools/simkin_reader_census.py, written from the rule, importing no product code).
///     Every pin waits for the first real-data run of the built reader;
///     a difference there is investigated against the walk's rule, never repinned to what the product prints. Line
///     numbers in Members and Skipped are lines by the record rule (CR LF, LF and a lone CR each end a line); those in
///     ReaderNotes are the reader's (LF only). A Method line is compared by its head (the text before its first
///     <c>": "</c>), because a later package appends to Method lines only.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ShadowkeyScriptReaderRetailTests
{
    private const string Refused = "not read by BMT's reader: no '{' opens the member list";
    private const string GameRefused = "not read by BMT's reader: " + ShadowkeySimkinScript.GameRefusalPrefix;
    private const string LaterSuffix = ": a later member of this name; BMT's reader keeps the first";

    /// <summary>The five files no <c>{</c> opens (reader-walk.txt lines 107 to 111).</summary>
    private static readonly string[] RefusedFiles =
    [
        @"delfhide\chest_verminbomb.s",
        @"delfhide\chest_warpaint.s",
        @"delfhide\lockeddoor_10.s",
        @"delfhide\lockeddoor_5.s",
        @"erthcave\skyrim.s"
    ];

    /// <summary>The three files simkin.dll refuses, with their Reader lines (SK08-simkin-reader-census.txt "not read").</summary>
    private static readonly (string Key, string Reader)[] GameRefusedFiles =
    [
        (@"crypt2\exit.s", GameRefused + "the file ends inside the '[' on line 2"),
        (@"dstar_e\thief_convoasdf.s", GameRefused + "the file ends inside the '[' on line 2"),
        (@"raiders\blu_spider.s", GameRefused + "'(' on line 42 stands outside brackets, where only a letter, a digit, " +
                                   "white space or one of - : / . _ \\ ~ [ { } may")
    ];

    /// <summary>The one tolerated file and its note (SK08-simkin-reader-census.txt "tolerated files").</summary>
    private static readonly (string Key, string Note)[] ToleratedFiles =
    [
        (@"crypt2\pedestal_entity.s", "Tolerated: the body of 'OnUse' (line 13) does not close inside its member")
    ];

    /// <summary>
    ///     delfhide\blanden_grizzle.s: OnHit's data run swallows OnUse, OnKilled and OnDecay (SK08-simkin-reader-census.txt
    ///     "named files"; the game's reading, Emulated 2026-12-18).
    /// </summary>
    private static readonly string[] BlandenMemberHeads = ["Init(s), line 2", "OnHit(s), line 37"];

    private static readonly string[] BlandenSkipped =
    [
        "lines 42 to 59, between a body and its ]: 68 tokens: OnUse [ ( s ) { GetPlayer ( ..."
    ];

    /// <summary>undrielconvo1.s's five kept methods (reader-walk.txt line 43).</summary>
    private static readonly (string Name, int Line)[] UndrielMembers =
        [("Init", 3), ("MoreResponse", 21), ("Trinket2", 33), ("Azraspeak", 44), ("MenuQuit", 55)];

    /// <summary>The five later members, at their lines (reader-walk.txt lines 213 to 217; A-lines review-r10.txt lines 154 to 162).</summary>
    private static readonly (string Key, string Name, int Line)[] LaterMembers =
    [
        ("actionqueue.s", "OnRightSoftKey", 147),
        ("configkeys2.s", "ConfigKeys2Back", 20),
        (@"dstar_e\chest_loota.s", "MenuQuit", 26),
        (@"dstar_e\chest_lootb.s", "MenuQuit", 26),
        (@"dstar_e\chest_lootc.s", "MenuQuit", 26)
    ];

    /// <summary>Three files with one run after the list each (reader-walk.txt lines 63, 88 and 99).</summary>
    private static readonly (string Key, string Skipped)[] AfterListFiles =
    [
        (@"crypt1\speed.s", "line 14, after the list: 1 token: ]"),
        (@"monsters\azra_rat.s", "line 104, after the list: 1 token: }"),
        ("spider.s", "line 60, after the list: 1 token: }")
    ];

    /// <summary>
    ///     The members of the six CR-only files, at their lines by the record rule; the reader puts every one on its line 1
    ///     (reader-census-r9.txt lines 41 to 58).
    /// </summary>
    private static readonly (string Key, string Name, int Line)[] CrOnlyMembers =
    [
        (@"crypt1\azra_zombie_q65.s", "Init", 2),
        (@"crypt1\azra_zombie_q65.s", "OnKilled", 33),
        (@"erthcave\azra_zombie.s", "Init", 2),
        (@"erthcave\azra_zombie.s", "OnDetect", 35),
        (@"monsters\assault_rat.s", "Init", 2),
        (@"monsters\azra_zombie.s", "Init", 2),
        (@"monsters\blanden_grizzle.s", "Init", 2),
        (@"monsters\blanden_grizzle.s", "OnHit", 33),
        (@"monsters\blanden_grizzle.s", "OnUse", 41),
        (@"monsters\blanden_grizzle.s", "OnKilled", 47),
        (@"monsters\umbric_rats.s", "Init", 2)
    ];

    private static readonly char[] NameEnds = ['(', ','];

    /// <summary>
    ///     Exactly the five files with no member list read <c>not read by BMT's reader: no '{' opens the member list</c>,
    ///     and exactly the three files simkin.dll refuses read their refusal, all with no Members; every other Reader line
    ///     begins <c>BMT's reader: </c> and states its skipped tokens. Catches: a parse of a file with no list; a refused
    ///     file read (the walk before 2026-12-18 tolerated exit.s and thief_convoasdf.s and kept blu_spider.s's Init and
    ///     OnDetect); "not read" said of a file the walk read; a Reader without the skipped count.
    /// </summary>
    [Fact]
    public void FilesWithNoMemberListAndRefusedFilesAreTheOnlyOnesNotRead()
    {
        var scripts = Scripts(Populate());

        var refused = scripts.Where(r => Equals(r.Fields.GetValueOrDefault("Reader"), Refused)).Select(KeyOf)
            .Order(StringComparer.Ordinal);
        Assert.Equal(RefusedFiles, refused);
        var gameRefused = scripts
            .Where(r => r.Fields.GetValueOrDefault("Reader") is string reader &&
                        reader.StartsWith(GameRefused, StringComparison.Ordinal))
            .Select(r => (KeyOf(r), (string)r.Fields["Reader"]!)).OrderBy(static r => r.Item1, StringComparer.Ordinal);
        Assert.Equal(GameRefusedFiles, gameRefused);
        var notRead = RefusedFiles.Concat(GameRefusedFiles.Select(static file => file.Key)).ToList();
        Assert.All(notRead, key => Assert.False(ByKey(scripts, key).Fields.ContainsKey("Members")));
        Assert.All(scripts.Where(r => !notRead.Contains(KeyOf(r))), r =>
        {
            var reader = Assert.IsType<string>(r.Fields["Reader"]);
            Assert.StartsWith("BMT's reader: ", reader, StringComparison.Ordinal);
            Assert.Contains(" skipped", reader, StringComparison.Ordinal);
        });
    }

    /// <summary>
    ///     Exactly one Reader line says <c>; 1 tolerated</c>, with the reader's one note verbatim in ReaderNotes (its line
    ///     counts LF only): pedestal_entity.s's OnUse body does not close inside its member. Catches: the three tolerated
    ///     files of the walk before 2026-12-18; a note changed or dropped.
    /// </summary>
    [Fact]
    public void TheOneToleratedFileShowsTheReadersNote()
    {
        var scripts = Scripts(Populate());

        var tolerated = scripts
            .Where(r => r.Fields["Reader"] is string reader && reader.Contains("; 1 tolerated", StringComparison.Ordinal))
            .Select(KeyOf).Order(StringComparer.Ordinal);
        Assert.Equal(ToleratedFiles.Select(static file => file.Key), tolerated);
        foreach (var (key, note) in ToleratedFiles)
        {
            var record = ByKey(scripts, key);
            Assert.EndsWith("; 1 tolerated; see ReaderNotes (their line numbers count LF only)",
                (string)record.Fields["Reader"]!, StringComparison.Ordinal);
            Assert.Equal(note, record.Fields["ReaderNotes"]);
        }
    }

    /// <summary>
    ///     Over all script records, 43 Skipped lines in 37 records: 33 at member level (114 tokens), 7 after the list (8),
    ///     2 between a body and its <c>]</c> (71), 1 in a member with no body (7) (SK08-simkin-reader-census.txt). Catches:
    ///     runs split per token (more lines); a kind lost; consecutive runs joined across a member; the walk before
    ///     2026-12-18 (48 lines in 39 records).
    /// </summary>
    [Fact]
    public void TheSkippedRunsFollowTheCensus()
    {
        var scripts = Scripts(Populate());

        var withRuns = scripts.Where(r => r.Fields.ContainsKey("Skipped")).ToList();
        var lines = withRuns.SelectMany(r => ((string)r.Fields["Skipped"]!).Split('\n')).ToList();
        var runs = lines.Select(WhereAndTokens).ToList();

        Assert.Equal(37, withRuns.Count);
        Assert.Equal(43, lines.Count);
        AssertKind(runs, "at member level", 33, 114);
        AssertKind(runs, "after the list", 7, 8);
        AssertKind(runs, "between a body and its ]", 2, 71);
        AssertKind(runs, "in a member with no body", 1, 7);
    }

    /// <summary>
    ///     The three files whose members a walk of another rule reads differently: delfhide\blanden_grizzle.s keeps two
    ///     methods, OnHit's data run swallowing OnUse, OnKilled and OnDecay as the game reads it (68 tokens in 1 run;
    ///     SK08-simkin-reader-census.txt); undrielconvo1.s keeps five methods and skips <c>} } }</c>; raiders\shadowloot.s's
    ///     MenuQuit has no body (reader-walk.txt lines 16 to 48). Catches: the walk before 2026-12-18 (OnKilled kept);
    ///     undrielconvo1.s read as one member; MenuQuit read as a field.
    /// </summary>
    [Fact]
    public void TheThreeFilesWhoseMembersDifferShowTheReadersWalk()
    {
        var scripts = Scripts(Populate());

        var blanden = ByKey(scripts, @"delfhide\blanden_grizzle.s");
        Assert.Equal("BMT's reader: 2 methods kept; 68 tokens skipped in 1 run", blanden.Fields["Reader"]);
        Assert.Equal(BlandenMemberHeads, MemberLines(blanden).Select(MemberHead));
        Assert.Equal(BlandenSkipped, ((string)blanden.Fields["Skipped"]!).Split('\n'));
        Assert.False(blanden.Fields.ContainsKey("ReaderNotes"));

        var undriel = ByKey(scripts, "undrielconvo1.s");
        Assert.Equal(UndrielMembers, MemberLines(undriel).Select(NameAndLine));
        Assert.Equal("lines 16 to 18, between a body and its ]: 3 tokens: } } }", undriel.Fields["Skipped"]);

        var shadowloot = ByKey(scripts, @"raiders\shadowloot.s");
        Assert.Contains("MenuQuit, line 60: no body; skipped", MemberLines(shadowloot));
        Assert.Equal("lines 60 to 63, in a member with no body: 7 tokens: ; { Quit ( ) ; }",
            shadowloot.Fields["Skipped"]);
    }

    /// <summary>
    ///     Exactly five later-member lines over all script records, in the five files at their lines (reader-walk.txt
    ///     lines 112 to 117 and 213 to 217; review-r10.txt lines 154 to 162 give the same A-lines). Catches: one later
    ///     member (an earlier reading); a later member kept as a method; the line of the kept one printed.
    /// </summary>
    [Fact]
    public void TheFiveLaterMembersAreNamed()
    {
        var scripts = Scripts(Populate());

        var later = scripts
            .SelectMany(r => MemberLines(r)
                .Where(static line => line.EndsWith(LaterSuffix, StringComparison.Ordinal))
                .Select(line => (KeyOf(r), NameAndLine(line))))
            .OrderBy(static item => item.Item1, StringComparer.Ordinal);
        Assert.Equal(LaterMembers.Select(static m => (m.Key, (m.Name, m.Line))), later);
    }

    /// <summary>
    ///     crypt1\speed.s, monsters\azra_rat.s and spider.s each show one run after the list (reader-walk.txt lines 63, 88
    ///     and 99). Catches: the token after the list lost; a lone-CR line count off in these files.
    /// </summary>
    [Fact]
    public void TokensAfterTheListAreShownWithTheirLine()
    {
        var scripts = Scripts(Populate());

        foreach (var (key, skipped) in AfterListFiles)
        {
            Assert.Equal(skipped, ByKey(scripts, key).Fields["Skipped"]);
        }
    }

    /// <summary>
    ///     Member lines ascend in every record, and in the six CR-only files every member stands at its true line, not
    ///     the reader's line 1 (reader-census-r9.txt lines 40 to 58; script-files.txt line 5 counts the six). Catches:
    ///     LF-only lines in CR-only files (every member on line 1).
    /// </summary>
    [Fact]
    public void MemberLinesAreTrueLinesInCrOnlyFiles()
    {
        var scripts = Scripts(Populate());

        Assert.All(scripts.Where(r => r.Fields.ContainsKey("Members")), r =>
        {
            var numbers = MemberLines(r).Select(static line => NameAndLine(line).Line).ToList();
            for (var i = 1; i < numbers.Count; i++)
            {
                Assert.True(numbers[i - 1] <= numbers[i], KeyOf(r));
            }
        });

        var crOnly = scripts.Where(r => Equals(r.Fields["LineEndings"], "CR only")).Select(KeyOf)
            .Order(StringComparer.Ordinal);
        Assert.Equal(CrOnlyMembers.Select(static m => m.Key).Distinct(), crOnly);
        var shown = CrOnlyMembers.Select(static m => m.Key).Distinct()
            .SelectMany(key => MemberLines(ByKey(scripts, key)).Select(line => (key, NameAndLine(line))));
        Assert.Equal(CrOnlyMembers.Select(static m => (m.Key, (m.Name, m.Line))), shown);
    }

    /// <summary>
    ///     The Members lines by form over all script records (SK08-simkin-reader-census.txt "members by kind"): 4,245
    ///     kept methods, 5 later methods of a kept name, 8 methods with no body (raiders\shadowloot.s MenuQuit and seven
    ///     members commented out line by line under labels such as <c>//OnDetect</c>), none whose parameters run to the
    ///     end of their member, 620 fields. Catches: later members kept; a field read as a method; a member dropped from
    ///     the listing; the walk before 2026-12-18 (4,243 methods, 1 with no body).
    /// </summary>
    [Fact]
    public void TheMemberTotalsFollowTheCensus()
    {
        var lines = Scripts(Populate()).SelectMany(static r => MemberLines(r)).ToList();

        var later = lines.Count(static line => line.EndsWith(LaterSuffix, StringComparison.Ordinal));
        var noBody = lines.Count(static line => line.EndsWith(": no body; skipped", StringComparison.Ordinal));
        var fields = lines.Count(static line => line.EndsWith(": field", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, static line => line.StartsWith("... and ", StringComparison.Ordinal));
        Assert.DoesNotContain(lines,
            static line => line.EndsWith(": its parameters run to the end of its member", StringComparison.Ordinal));
        Assert.Equal(5, later);
        Assert.Equal(8, noBody);
        Assert.Equal(620, fields);
        Assert.Equal(4245, lines.Count - later - noBody - fields);
    }

    private static void AssertKind(List<(string Where, int Tokens)> runs, string where, int count, int tokens)
    {
        var matching = runs.Where(run => run.Where.StartsWith(where, StringComparison.Ordinal)).ToList();
        Assert.Equal(count, matching.Count);
        Assert.Equal(tokens, matching.Sum(static run => run.Tokens));
    }

    /// <summary>The where text and the token count of one Skipped line (<c>line(s) A[ to B], where: n token(s): ...</c>).</summary>
    private static (string Where, int Tokens) WhereAndTokens(string line)
    {
        var rest = line[(line.IndexOf(", ", StringComparison.Ordinal) + 2)..];
        var colon = rest.IndexOf(": ", StringComparison.Ordinal);
        var count = rest[(colon + 2)..];
        return (rest[..colon],
            int.Parse(count[..count.IndexOf(' ', StringComparison.Ordinal)], NumberStyles.None, CultureInfo.InvariantCulture));
    }

    private static string[] MemberLines(GenericEsmRecord record)
    {
        return record.Fields.GetValueOrDefault("Members") is string members ? members.Split('\n') : [];
    }

    /// <summary>The text before the first <c>": "</c> of a Members line, or the whole line.</summary>
    private static string MemberHead(string line)
    {
        var colon = line.IndexOf(": ", StringComparison.Ordinal);
        return colon < 0 ? line : line[..colon];
    }

    /// <summary>The member's name (before its <c>(</c> or <c>,</c>) and the number after the head's last <c>", line "</c>.</summary>
    private static (string Name, int Line) NameAndLine(string line)
    {
        var head = MemberHead(line);
        var marker = head.LastIndexOf(", line ", StringComparison.Ordinal);
        return (head[..head.IndexOfAny(NameEnds)],
            int.Parse(head[(marker + ", line ".Length)..], NumberStyles.None, CultureInfo.InvariantCulture));
    }

    private static List<GenericEsmRecord> Populate()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Shadowkey (N-Gage) application directory"));
        Assert.SkipWhen(
            !File.Exists(Path.Combine(root, "azra.s")),
            RealAssetPaths.SkipMessage("Shadowkey script files"));

        var records = new RecordCollection();
        using var install = new LooseFileSystem(root);
        ShadowkeyRecordSource.Populate(install, records, TestContext.Current.CancellationToken);
        return records.GenericRecords;
    }

    private static List<GenericEsmRecord> Scripts(List<GenericEsmRecord> records)
    {
        return records.Where(r => r.RecordType == ShadowkeyRecordSource.ScriptRecordType).ToList();
    }

    private static string KeyOf(GenericEsmRecord record)
    {
        return ShadowkeyScriptFiles.Normalize((string)record.Fields["File"]!);
    }

    private static GenericEsmRecord ByKey(List<GenericEsmRecord> scripts, string key)
    {
        return scripts.Single(r => KeyOf(r) == key);
    }
}
