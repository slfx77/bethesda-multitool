using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Classic;
using BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Explore &gt; Assets' two Fallout text previews (F12-TEXT), read through an opened source's own mount: a .MSG
///     message file's lines (<see cref="FalloutMessagePreviewSource" />) and a .INT script's statement listing
///     (<see cref="FalloutScriptPreviewSource" />), written with the game of the install the source is (its profile) or
///     lies in (found around its path), with that install's SCRIPTS.LST and message files. The scripts are
///     FalloutDialogueViewFixtures': TEST (SCRIPTS.LST line 0, list 1) says gsay_reply(1, 101), whose text in Test.MSG is
///     "Who are you?"; STRAY, which no line names, says gsay_reply(1, 102). The installs found around a path are written
///     to a temporary folder: the three Fallout 2 markers as empty files, SCRIPTS.LST and Test.MSG loose in data.
/// </summary>
public sealed class FalloutTextPreviewSourceTests : IDisposable
{
    private const string TestHeader2 = "; TEST.INT  Fallout 2 (1998)  opcode table: Fallout 2 (FALLOUT2.EXE 1998)\n";

    private const string TestReply = "; list 1 #101 \"Who are you?\"";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bmt-fallout-preview-{Guid.NewGuid():N}");

    /// <summary>A source path no install surrounds: it does not exist.</summary>
    private readonly string _nowhere = Path.Combine(Path.GetTempPath(), $"bmt-no-install-{Guid.NewGuid():N}");

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    [Fact]
    public void AMessageFileReadsEveryEntryOfItsCopyInFileOrder()
    {
        // Near miss: the file's lookup, which keeps 100 once ("One again") and loses the first copy.
        using var files = new MemoryGameFileSystem("memory",
            (@"TEXT\ENGLISH\DIALOG\Twin.MSG", Encoding.Latin1.GetBytes(FalloutRecordFixtures.TwinMessages)));
        using var session = Session(files, BethesdaGame.Fallout2);

        var lines = FalloutMessagePreviewSource.TryLoad(session, Leaf(session, @"TEXT\ENGLISH\DIALOG\Twin.MSG"),
            TestContext.Current.CancellationToken);

        Assert.NotNull(lines);
        Assert.Equal(["100", "101", "100 (2nd)", "102"], lines.Select(static line => line.Number));
        Assert.Equal(["One", "Two", "One again", "[laughs] Hi"], lines.Select(static line => line.Text));
    }

    [Fact]
    public void OnlyOneMountedHeadRecordingSuppliesALink()
    {
        const string message = "{1}{Voice}{one}{2}{Twin}{two}{3}{Missing}{three}{4}{}{four}{1}{voice}{five}";
        using var files = new MemoryGameFileSystem("mounted",
            ("TEST.MSG", Encoding.Latin1.GetBytes(message)),
            (@"sound\Speech\HeadA\VOICE.acm", []),
            (@"sound\Speech\HeadA\Twin.acm", []),
            (@"sound\Speech\HeadB\TWIN.ACM", []),
            (@"sound\Speech\HeadA\Nested\Missing.acm", []),
            (@"sound\Sfx\HeadA\Missing.acm", []),
            (@"sound\Speech\HeadA\Missing.wav", []));
        using var session = Session(files, null);
        var lines = FalloutMessagePreviewSource.TryLoad(session, Leaf(session, "TEST.MSG"),
            TestContext.Current.CancellationToken);

        Assert.NotNull(lines);
        Assert.Equal(["1", "2", "3", "4", "1 (2nd)"], lines.Select(line => line.Number));
        var matches = FalloutMessageLine.Filter(lines, "voice");
        Assert.Equal(2, matches.Count);
        Assert.All(matches, line => Assert.Equal(@"sound\Speech\HeadA\VOICE.acm", line.AudioVirtualPath,
            ignoreCase: true));
        Assert.All(lines.Skip(1).Take(3), line => Assert.Null(line.AudioVirtualPath));
    }

    [Fact]
    public void OnlyTheEmittedConditionsAreHighlighted()
    {
        const string message = "{101}{}{if and while ; ! quoted}";
        using var files = new MemoryGameFileSystem("mounted",
            (@"SCRIPTS\TEST.INT", FalloutDialogueViewFixtures.TestScript()),
            (@"SCRIPTS\SCRIPTS.LST", "Test.int\n"u8.ToArray()),
            (@"TEXT\ENGLISH\DIALOG\Test.MSG", Encoding.Latin1.GetBytes(message)));
        using var session = Session(files, BethesdaGame.Fallout2);
        var preview = Prepare(session, @"SCRIPTS\TEST.INT");

        Assert.NotNull(preview.Listing);
        var marks = preview.Highlights.Select(mark =>
            (mark.Diagnostic, Text: preview.Listing.Substring(mark.Start, mark.Length))).ToList();
        Assert.Contains((false, "if (local_var(4) == 0)"), marks);
        Assert.Contains((true, "MessageMissing"), marks);
        Assert.Contains((true, "! not in Test.MSG"), marks);
        Assert.DoesNotContain(marks, mark => mark.Text.Contains("quoted", StringComparison.Ordinal));
        Assert.Contains("if and while ; ! quoted", preview.Listing, StringComparison.Ordinal);
    }

    [Fact]
    public void AMessageFileIsReadUpTo1MiB()
    {
        // A file of exactly 1 MiB reads (spaces only: no entry); one byte more does not. The size is the docs' and the
        // status line's, written here as a literal. Near misses: an unbounded read, a bound one byte short or another
        // bound.
        const int limit = 1 << 20;
        using var files = new MemoryGameFileSystem("memory",
            ("AT.MSG", Enumerable.Repeat((byte)' ', limit).ToArray()),
            ("OVER.MSG", Enumerable.Repeat((byte)' ', limit + 1).ToArray()));
        using var session = Session(files, null);

        var at = FalloutMessagePreviewSource.TryLoad(session, Leaf(session, "AT.MSG"),
            TestContext.Current.CancellationToken);
        var over = FalloutMessagePreviewSource.TryLoad(session, Leaf(session, "OVER.MSG"),
            TestContext.Current.CancellationToken);

        Assert.NotNull(at);
        Assert.Empty(at);
        Assert.Null(over);
    }

    [Fact]
    public void ASourceWithoutAProfileShowsATableOnlyWhenAnEntryReads()
    {
        // A file of another kind under the name (no brace triple) keeps the no-preview line in a source without a
        // profile; in a Fallout install an empty message file is an empty table. Near miss: "Lines: 0" for an Outlook
        // .msg in a plain folder.
        using var files = new MemoryGameFileSystem("memory");
        using var plain = Session(files, null);
        using var install = Session(files, BethesdaGame.Fallout2);
        IReadOnlyList<FalloutMessageLine> none = [];
        IReadOnlyList<FalloutMessageLine> one = [new FalloutMessageLine("1", "", "A")];

        Assert.False(FalloutMessagePreviewSource.ShowsTable(plain, none));
        Assert.True(FalloutMessagePreviewSource.ShowsTable(plain, one));
        Assert.True(FalloutMessagePreviewSource.ShowsTable(install, none));
    }

    [Fact]
    public void AListedScriptsListingQuotesItsOwnMessageText()
    {
        // The context is the install's: its SCRIPTS.LST names Test.int on line 0, so list 1 is Test.MSG. Near misses:
        // no context (no text), a list read 0-based (no line names list 0's file), or the Fallout table.
        using var files = FalloutDialogueViewFixtures.Files();
        using var session = Session(files, BethesdaGame.Fallout2);

        var preview = Prepare(session, @"SCRIPTS\TEST.INT");

        Assert.Equal(FalloutScriptPreviewOutcome.Listing, preview.Outcome);
        Assert.NotNull(preview.Listing);
        Assert.StartsWith(TestHeader2, preview.Listing, StringComparison.Ordinal);
        Assert.Contains(TestReply, preview.Listing, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnlistedScriptsListingQuotesNoText()
    {
        // STRAY's list 1 names TEST's file: another character's line. Near miss: the text "Hello." quoted.
        using var files = FalloutDialogueViewFixtures.Files();
        using var session = Session(files, BethesdaGame.Fallout2);

        var listing = Prepare(session, @"SCRIPTS\STRAY.INT").Listing;

        Assert.NotNull(listing);
        Assert.Contains("; list 1 #102", listing, StringComparison.Ordinal);
        Assert.DoesNotContain("Hello.", listing, StringComparison.Ordinal);
        Assert.Contains("; SCRIPTS.LST: no line names this script", listing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout1, BethesdaGame.Fallout1)]
    [InlineData(BethesdaGame.Fallout2, BethesdaGame.Fallout2)]
    [InlineData(BethesdaGame.Daggerfall, null)]
    public void AFalloutProfileIsTheGameAndItsMountTheContext(BethesdaGame profile, BethesdaGame? expected)
    {
        // A profile's game needs no lookup: no install root (the source's mount is the install's). Daggerfall's
        // source, whose path holds no install, has none.
        using var files = new MemoryGameFileSystem("memory");
        using var session = Session(files, profile);

        var located = FalloutScriptPreviewSource.Locate(session);

        Assert.Equal(expected, located?.Game);
        Assert.Null(located?.InstallRoot);
    }

    [Theory]
    [InlineData("data")]
    [InlineData("master.dat")]
    public void ASourceWithoutAProfileTakesTheInstallAroundItsPath(string opened)
    {
        // Explore opens an install's loose data folder as a plain folder (no profile); a DAT opened by
        // AssetBrowseSession.OpenArchive has none either (Explore's planner opens such a DAT as its whole install). The
        // install is found around the path, and its own mount gives the listing its text. Near misses:
        // the profile alone (the sentence for a script inside its install), or the source's mount as the context (this
        // source holds TEST.INT only: no SCRIPTS.LST, no text).
        var root = WriteInstall();
        using var files = new MemoryGameFileSystem("memory",
            (@"SCRIPTS\TEST.INT", FalloutDialogueViewFixtures.TestScript()));
        using var session = Session(files, null, Path.Combine(root, opened));

        var located = FalloutScriptPreviewSource.Locate(session);
        var preview = Prepare(session, @"SCRIPTS\TEST.INT");

        Assert.Equal(BethesdaGame.Fallout2, located?.Game);
        Assert.Equal(Path.GetFullPath(root), located?.InstallRoot, ignoreCase: true);
        Assert.Equal(FalloutScriptPreviewOutcome.Listing, preview.Outcome);
        Assert.NotNull(preview.Listing);
        Assert.StartsWith(TestHeader2, preview.Listing, StringComparison.Ordinal);
        Assert.Contains(TestReply, preview.Listing, StringComparison.Ordinal);
    }

    [Fact]
    public void AFalloutScriptWithNoInstallAroundItSaysSo()
    {
        // No profile and no install around the path: a Fallout script is not listed (either game's table would list
        // it, one of them wrongly), and the pane says that the file does not say its game.
        using var files = FalloutDialogueViewFixtures.Files();
        using var session = Session(files, null);

        var preview = Prepare(session, @"SCRIPTS\TEST.INT");

        Assert.Null(FalloutScriptPreviewSource.Locate(session));
        Assert.Equal(FalloutScriptPreviewOutcome.NoGame, preview.Outcome);
        Assert.Null(preview.Listing);
    }

    [Fact]
    public void AFileWithoutAScriptsShapeShowsNoPreview()
    {
        // With no install around it, a file of another kind under the name keeps the no-preview line: 64 bytes whose
        // tables do not locate, and a script whose tables locate but whose bootstrap is not the standard one. Near
        // miss: the sentence for every .INT of a plain folder.
        var foreign = new FalloutScriptAssembler { BootstrapFirstWord = 0x8003 }
            .Procedure("start", body => body.Begin().Return())
            .Build();
        using var files = new MemoryGameFileSystem("memory",
            (@"SCRIPTS\JUNK.INT", Enumerable.Repeat((byte)'x', 64).ToArray()),
            (@"SCRIPTS\OTHER.INT", foreign));
        using var session = Session(files, null);

        Assert.Equal(FalloutScriptPreviewOutcome.NotAScript, Prepare(session, @"SCRIPTS\JUNK.INT").Outcome);
        Assert.Equal(FalloutScriptPreviewOutcome.NotAScript, Prepare(session, @"SCRIPTS\OTHER.INT").Outcome);
    }

    [Fact]
    public void TheSameBytesAreListedWithEachInstallsGame()
    {
        // One script, two installs: the first line names the game and its table. Near miss: a game read off the file.
        using var files = FalloutDialogueViewFixtures.Files();
        using var session = Session(files, BethesdaGame.Fallout1);

        var listing = Prepare(session, @"SCRIPTS\TEST.INT").Listing;

        Assert.NotNull(listing);
        Assert.StartsWith("; TEST.INT  Fallout (1997)  opcode table: Fallout (FALLOUTW.EXE 1997)\n", listing,
            StringComparison.Ordinal);
    }

    [Fact]
    public void AScriptWhoseTablesCannotBeLocatedGetsItsNotReadHeader()
    {
        // Ten bytes are shorter than the bootstrap and the procedure count. Near miss: no preview at all.
        using var files = new MemoryGameFileSystem("memory", (@"SCRIPTS\SHORT.INT", new byte[10]));
        using var session = Session(files, BethesdaGame.Fallout2);

        var listing = Prepare(session, @"SCRIPTS\SHORT.INT").Listing;

        Assert.NotNull(listing);
        Assert.StartsWith("; SHORT.INT  Fallout 2 (1998)  opcode table: Fallout 2 (FALLOUT2.EXE 1998)\n; 10 bytes; " +
                          "not read: ", listing, StringComparison.Ordinal);
    }

    [Fact]
    public void AScriptOver1MiBIsNotRead()
    {
        // The reader's own bound, 1 MiB, written here as a literal: a script one byte over it is unreadable.
        using var files = new MemoryGameFileSystem("memory", (@"SCRIPTS\HUGE.INT", new byte[(1 << 20) + 1]));
        using var session = Session(files, BethesdaGame.Fallout2);

        var preview = Prepare(session, @"SCRIPTS\HUGE.INT");

        Assert.Equal(FalloutScriptPreviewOutcome.Unreadable, preview.Outcome);
        Assert.Null(preview.Listing);
    }

    [Fact]
    public void ALongListingIsCutAfterItsFirst2000Lines()
    {
        // 2,100 dropped values are 2,100 statements: the listing passes 2,000 lines, and the pane keeps the first 2,000
        // and one line that counts the rest, as the script's record view does. Near miss: the whole listing.
        var bytes = new FalloutScriptAssembler()
            .Procedure("start", body =>
            {
                body.Begin();
                for (var i = 0; i < 2_100; i++)
                {
                    body.Int(i).Word(0x801A);
                }

                body.Target("end").Int(4).Word(0x80C1).Int(0).Word(0x8033).Word(0x802F);
                body.Label("end").Return();
            })
            .Build();
        using var files = new MemoryGameFileSystem("memory", (@"SCRIPTS\LONG.INT", bytes));
        using var session = Session(files, BethesdaGame.Fallout2);

        var preview = Prepare(session, @"SCRIPTS\LONG.INT");
        var listing = preview.Listing;

        Assert.NotNull(listing);
        Assert.DoesNotContain(preview.Highlights, span => !span.Diagnostic);
        var lines = listing.TrimEnd('\n').Split('\n');
        Assert.Equal(2_001, lines.Length);
        Assert.StartsWith("; ", lines[^1], StringComparison.Ordinal);
        Assert.EndsWith(" more lines: export scripts writes the whole listing", lines[^1], StringComparison.Ordinal);
        Assert.StartsWith("; LONG.INT  Fallout 2 (1998)", lines[0], StringComparison.Ordinal);
    }

    [Fact]
    public void TheContextReadsTheListAndEachMessageFileOnce()
    {
        // The listing asks for list 1's file as often as the script names it; the source is read once for it, and
        // once for SCRIPTS.LST. List 2 is Quiet.int's, whose Quiet.MSG the install does not ship.
        using var files = FalloutDialogueViewFixtures.Files();

        var context = FalloutScriptPreviewSource.ContextOf(files);
        var messages = context.Messages;
        Assert.NotNull(messages);
        var first = messages(1);
        var again = messages(1);
        var quiet = messages(2);

        Assert.NotNull(context.List);
        Assert.Equal("Test", context.List.EntryForList(1)!.Stem);
        Assert.NotNull(first);
        Assert.Same(first, again);
        Assert.Equal("Who are you?", first.Find(101));
        Assert.Null(quiet);
        Assert.Equal(2, files.Reads);
    }

    /// <summary>
    ///     Every word the two surfaces and the <c>classic text</c> route use is an authored English resource with no em
    ///     or en dash and the placeholders its callers fill; the words a look reads are pinned as the design gives them
    ///     ("Filter lines"; the sentence for a script with no install around it) and the count as the look reads it.
    /// </summary>
    [Theory]
    [InlineData("AssetPreview_Messages_Filter.Header", 0)]
    [InlineData("AssetPreview_Messages_Filter.PlaceholderText", 0)]
    [InlineData("AssetPreview_Messages_Filter.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name", 0)]
    [InlineData("AssetPreview_Messages_Number.Text", 0)]
    [InlineData("AssetPreview_Messages_Speech.Text", 0)]
    [InlineData("AssetPreview_Messages_Text.Text", 0)]
    [InlineData("AssetPreview_Messages_List.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name", 0)]
    [InlineData("AssetPreview_Messages_Count", 1)]
    [InlineData("AssetPreview_Messages_CountFiltered", 2)]
    [InlineData("AssetPreview_ScriptListing.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name", 0)]
    [InlineData("AssetPreview_ScriptListing_NoGame", 0)]
    [InlineData("AssetPreview_FalloutTextUnread", 2)]
    [InlineData("Cli_ClassicText_FalloutFile", 2)]
    [InlineData("Cli_ClassicText_FalloutSpeech", 2)]
    [InlineData("Cli_ClassicText_FalloutNotRead", 0)]
    public void EveryWordIsAnAuthoredResource(string key, int arguments)
    {
        var text = Assert.Contains(key, EnglishResources.All);
        Assert.False(string.IsNullOrWhiteSpace(text), key);
        Assert.DoesNotContain((char)0x2014, text);
        Assert.DoesNotContain((char)0x2013, text);
        object?[] sentinels =
        [
            .. Enumerable.Range(0, arguments)
                .Select(static i => "<" + i.ToString(CultureInfo.InvariantCulture) + ">")
        ];
        var formatted = string.Format(CultureInfo.InvariantCulture, text, sentinels);
        foreach (var sentinel in sentinels)
        {
            Assert.Contains((string)sentinel!, formatted, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheWordsALookReadsAreTheDesigns()
    {
        var strings = FalloutRecordFixtures.Strings;

        Assert.Equal("Filter lines", strings.GetString("AssetPreview_Messages_Filter.Header"));
        const string FilterName =
            "AssetPreview_Messages_Filter.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name";
        Assert.Equal("Filter lines", strings.GetString(FilterName));
        Assert.Equal("This file does not say its game. Open it inside its install.",
            strings.GetString(FalloutScriptPreviewSource.NoGameKey));
        Assert.Equal("Lines: 243", strings.Format("AssetPreview_Messages_Count", 243));
        Assert.Equal("Lines: 23 of 243", strings.Format("AssetPreview_Messages_CountFiltered", 23, 243));
    }

    private static FalloutScriptPreview Prepare(AssetBrowseSession session, string path)
    {
        return FalloutScriptPreviewSource.Prepare(session, Leaf(session, path), FalloutRecordFixtures.Strings,
            TestContext.Current.CancellationToken);
    }

    /// <summary>The leaf of the source's tree at a backslash-separated path.</summary>
    private static AssetNode Leaf(AssetBrowseSession session, string path)
    {
        var node = session.Root;
        foreach (var segment in path.Split('\\'))
        {
            node = Assert.Single(node.Children,
                child => child.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
        }

        return node;
    }

    /// <summary>
    ///     An opened source over the files, with the game's profile or none, at a source path (by default one no install
    ///     surrounds).
    /// </summary>
    private AssetBrowseSession Session(IGameFileSystem files, BethesdaGame? game, string? sourcePath = null)
    {
        return new AssetBrowseSession(files, "fallout", sourcePath ?? _nowhere,
            AssetTreeBuilder.Build(files, "fallout", cancellationToken: TestContext.Current.CancellationToken),
            game is { } known ? GameProfiles.For(known) : null);
    }

    /// <summary>
    ///     Writes a Fallout 2 install: master.dat, critter.dat and FALLOUT2.EXE as empty files (empty DATs mount as empty
    ///     layers), and data\SCRIPTS\SCRIPTS.LST (Test.int on line 0) and data\TEXT\ENGLISH\DIALOG\Test.MSG loose.
    /// </summary>
    /// <returns>The install root.</returns>
    private string WriteInstall()
    {
        Directory.CreateDirectory(Path.Combine(_root, "data", "SCRIPTS"));
        Directory.CreateDirectory(Path.Combine(_root, "data", "TEXT", "ENGLISH", "DIALOG"));
        foreach (var marker in new[] { "master.dat", "critter.dat", "FALLOUT2.EXE" })
        {
            File.WriteAllBytes(Path.Combine(_root, marker), []);
        }

        File.WriteAllBytes(Path.Combine(_root, "data", "SCRIPTS", "SCRIPTS.LST"),
            Encoding.Latin1.GetBytes("Test.int ; a tester # local_vars=0\r\n"));
        File.WriteAllBytes(Path.Combine(_root, "data", "TEXT", "ENGLISH", "DIALOG", "Test.MSG"),
            Encoding.Latin1.GetBytes(FalloutDialogueViewFixtures.Messages));
        return _root;
    }
}
