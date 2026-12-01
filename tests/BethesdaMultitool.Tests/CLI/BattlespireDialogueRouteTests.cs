using BethesdaMultitool.CLI.Commands.Dialogue;
using Xunit;
using B = BethesdaMultitool.Tests.Core.Formats.Battlespire.BattlespireDialogueFixtures;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     The route <c>dialogue tree</c> and <c>dialogue stats</c> take for a Battlespire install (BS-TALK-VIEW-2): the
///     talkers' conversations in the words the Dialogue tab draws (the fixture install of BattlespireDialogueFixtures);
///     <c>-q</c> one talker by its prefix; and every other input keeps its route. Every expected line was worked by hand
///     from the view's rows and the staged resw words.
/// </summary>
public sealed class BattlespireDialogueRouteTests
{
    private static readonly string[] Head =
    [
        "Scamp Oathkin (SK1): SK1B.TXT and SK1T.TXT",
        "  Conversation starts",
        "    1. never (the game reads no flag in \"SKNoTalk\"): Hang here.",
        "    2. Mad is set: What?",
        "    3. first talk: Drop it!",
        "    4. second talk: It hisses.",
        "    5. third talk: No line of the table holds SK1A99: the game's search runs past the end of the table.",
        "    6. random 01-40 (40 in 100): Drop it now!",
        "    7. random 41-00 (60 in 100): What?",
        "  SK1A31: Hang here.",
        "    The game never finishes drawing this step: the line above it is empty, so its walk for replies returns " +
        "to this line forever.",
        "  SK1A21: What?"
    ];

    private static readonly string[] Tail =
    [
        "  SK1A12: Drop it now!",
        "    > Fine.  (ends the conversation)",
        "    > No.  (When: Mad is set)",
        "    > Maybe.  (Never shown (the game reads no flag in \"PCFemale\"), leads to one of 2 lines at random)"
    ];

    private static readonly string[] Statistics =
    [
        "Battlespire at GAMEDATA: talkers placed on levels: 1; prefixes asked for: 28; conversations: 1",
        "Starts: 7: open a conversation 5; show a status message 1; name a code no line holds 1",
        "Steps: 4; replies offered: 7 (4 reply lines); steps whose drawing never ends: 1; steps whose reply walk " +
        "reads past the table: 0",
        "Flags the conversations test: 2; with no writer, so always 0: 1"
    ];

    private static readonly string[] Markers = [Path.Combine("GAMEDATA", "3D.BS6"), Path.Combine("GAMEDATA", "BSI.BSA")];

    private static readonly string[] LoadOrder = ["FalloutNV.esm"];

    /// <summary>
    ///     The tree: the talker, its starts with their short conditions and lines, then each step with its note or its
    ///     replies and their words; 22 lines in all. Start 2 reads "Mad is set": Calm has no writer, so NOT &amp;Calm is
    ///     always true and drops out. SK1A21's reply text holds the table's CR LF, kept as classic text keeps it: "verse
    ///     two" goes on its own line, two spaces further in. With -q the prefix in any case; an unknown prefix writes
    ///     nothing and says why. Near misses: the steps by name, a reply line per offer missing for SK1A12, "When:
    ///     always" up front, "Calm is not set" kept, the raw CR LF inside one entry.
    /// </summary>
    [Fact]
    public void TheTreeIsTheDialogueTabsWords()
    {
        var view = B.View();

        var lines = BattlespireDialogueRoute.Tree(view, null, null, B.Strings, out var error);
        var one = BattlespireDialogueRoute.Tree(view, null, "sk1", B.Strings, out _);
        var none = BattlespireDialogueRoute.Tree(view, null, "VM1", B.Strings, out var refused);

        Assert.Null(error);
        Assert.Equal(22, lines.Count);
        Assert.Equal(Head, lines.Take(Head.Length));
        Assert.Equal("    > Verse one", lines[Head.Length]);
        Assert.Equal("      verse two  (ends the conversation)", lines[Head.Length + 1]);
        Assert.DoesNotContain(lines, static line => line.Contains('\r', StringComparison.Ordinal) ||
                                                    line.Contains('\n', StringComparison.Ordinal));
        Assert.Equal(Tail, lines.Skip(lines.Count - Tail.Length));
        Assert.Equal(lines, one);
        Assert.Empty(none);
        Assert.Equal("No talker with prefix VM1 in this install (a prefix such as SK1, ignoring case); nothing was " +
                     "written.", refused);
        Assert.Empty(BattlespireDialogueRoute.Tree(view, 0, null, B.Strings, out _));
    }

    /// <summary>
    ///     The statistics: one placed talker, the static table's 28 prefixes, one conversation; 7 starts by outcome; 4
    ///     steps offering 7 replies of 4 lines, one whose drawing never ends; Mad and Calm tested, Calm with no writer
    ///     (the flag the view holds at 0). Near misses: SK1A12's replies counted once, the bare words counted as tested
    ///     flags.
    /// </summary>
    [Fact]
    public void TheStatisticsCountTheView()
    {
        Assert.Equal(Statistics, BattlespireDialogueRoute.Statistics(B.View(), "GAMEDATA", B.Strings));
    }

    /// <summary>
    ///     The route is taken for a Battlespire install's root and its GAMEDATA folder (GAMEDATA read either way), never
    ///     for a file or an unknown folder. Near miss: a route that claims every folder.
    /// </summary>
    [Fact]
    public void OnlyABattlespireInstallsFoldersTakeTheRoute()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-battlespire-route-");
        var other = Directory.CreateTempSubdirectory("bmt-battlespire-other-");
        try
        {
            Directory.CreateDirectory(Path.Combine(directory.FullName, "GAMEDATA"));
            foreach (var marker in Markers)
            {
                File.WriteAllBytes(Path.Combine(directory.FullName, marker), []);
            }

            var gameData = Path.Combine(directory.FullName, "GAMEDATA");

            Assert.True(BattlespireDialogueRoute.TryLocate(directory.FullName, out var fromRoot));
            Assert.Equal(gameData, fromRoot, ignoreCase: true);
            Assert.True(BattlespireDialogueRoute.TryLocate(gameData, out var fromData));
            Assert.Equal(gameData, fromData, ignoreCase: true);
            Assert.False(BattlespireDialogueRoute.TryLocate(Path.Combine(directory.FullName, Markers[0]), out _));
            Assert.False(BattlespireDialogueRoute.TryLocate(other.FullName, out _));
            Assert.False(BattlespireDialogueRoute.TakesTree(directory.FullName, LoadOrder));
            Assert.True(BattlespireDialogueRoute.TakesTree(directory.FullName, null));
        }
        finally
        {
            directory.Delete(recursive: true);
            other.Delete(recursive: true);
        }
    }
}
