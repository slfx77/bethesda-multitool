using BethesdaMultitool.CLI.Commands.Dialogue;
using Xunit;
using T = BethesdaMultitool.Tests.Core.Formats.Tactics.TacticsSpeechFixtures;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     The route <c>dialogue tree</c> and <c>dialogue stats</c> take for a Fallout Tactics install (TAC-SPEECH): the
///     missions' speech in the words the Dialogue tab draws (the fixture install of TacticsSpeechFixtures); <c>-q</c>
///     one mission by its file stem; and every other input keeps its route. Every expected line was worked by hand from
///     the view's rows and the staged resw words.
/// </summary>
public sealed class TacticsDialogueRouteTests
{
    private static readonly string[] Lines =
    [
        @"test: campaigns\missions\core\test.mis, speech file locale/missions/test/Test Speech.txt",
        "  Briefing",
        "    Read after the mission loads",
        "    1. MISSION_00_OLD_BRIEF: An older briefing.",
        "  Guard_A00_F (Floating; Guard)",
        "    3 lines, one chosen at random",
        "    1. T_Guard_A00: Halt!",
        "      When chosen, it posts the event E1, which trigger 3 \"Win\" answers.",
        "    3. T_Missing: The speech files give T_Missing no line: the game never chooses this row.",
        "    4. T_Guard_A01: Generic wins.",
        "      When chosen, it posts the event E_Default; no trigger of this mission answers it.",
        "    6. T_Guard_A02: Stop right",
        "      there.",
        "      When chosen, it posts the event E3; no trigger of this mission answers it.",
        "  Boss_A00_W (Windowed; Boss)",
        "    1 line",
        "    1. T_Boss_A00_W: Welcome to the bunker.",
        "      When chosen, it posts the event Boss_A00_W, which trigger 1 \"Boss answers\" answers.",
        "  Empty_F (Floating; Empty_F)",
        "    No row has a line: the game plays nothing",
        "    No row of this node names a key: the game plays nothing.",
        "  World texts",
        "    1 world text, shown by its trigger",
        "    1. T_Win: You won.",
        "  Debriefing",
        "    1 debrief text",
        "    1. MISSION_01_DEBRIEF_A01: Well done."
    ];

    private static readonly string[] Statistics =
    [
        "Fallout Tactics at Tactics: missions mounted: 2; with speech: 1; speech nodes: 3 (Floating 2, Windowed 1)",
        "Rows: 5; with a line: 4; with no line, never chosen: 1; Windowed rows: 1, with a voice file: 1",
        "Briefings: 1; world texts: 1; debrief texts: 1; nodes nothing in their mission names: 1"
    ];

    private static readonly string[] Markers = [Path.Combine("core", "game.pck"), Path.Combine("core", "bos.cfg")];

    private static readonly string[] LoadOrder = ["FalloutNV.esm"];

    /// <summary>
    ///     The tree: the mission, then each topic with its count line and rows, each chosen row's end line (the event
    ///     it posts by the slot j rule) two spaces further in; 27 lines. T_Guard_A02's \n starts its own line. With -q
    ///     the stem in any case; an unknown stem writes nothing and says why; -l 0 writes nothing. Near misses: E6 on
    ///     T_Guard_A02, the None row listed, the quiet mission written, a raw line break inside one entry.
    /// </summary>
    [Fact]
    public void TheTreeIsTheDialogueTabsWords()
    {
        var view = T.View();

        var lines = TacticsDialogueRoute.Tree(view, null, null, T.Strings, out var error);
        var one = TacticsDialogueRoute.Tree(view, null, "TEST", T.Strings, out _);
        var none = TacticsDialogueRoute.Tree(view, null, "nope", T.Strings, out var refused);

        Assert.Null(error);
        Assert.Equal(Lines, lines);
        Assert.Equal(lines, one);
        Assert.Empty(none);
        Assert.Equal("No mission named nope in this install (a mission file's stem such as bunker01, ignoring case); " +
                     "nothing was written.", refused);
        Assert.Empty(TacticsDialogueRoute.Tree(view, 0, null, T.Strings, out _));
    }

    /// <summary>
    ///     The statistics: two missions mounted, one with speech; three nodes (two Floating); five rows, four with a
    ///     line; the Windowed row's voice; one briefing, world text and debrief text; Empty_F named by nothing. Near
    ///     misses: the None and empty-key slots counted as rows (8), the quiet mission counted with speech.
    /// </summary>
    [Fact]
    public void TheStatisticsCountTheInstall()
    {
        Assert.Equal(Statistics, TacticsDialogueRoute.Statistics(T.Install(), "Tactics", T.Strings));
    }

    /// <summary>
    ///     The route is taken for a Tactics install's root and its core folder (the root read either way), never for a
    ///     file or an unknown folder, nor with a load order. Near miss: a route that claims every folder.
    /// </summary>
    [Fact]
    public void OnlyATacticsInstallsFoldersTakeTheRoute()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-tactics-route-");
        var other = Directory.CreateTempSubdirectory("bmt-tactics-other-");
        try
        {
            Directory.CreateDirectory(Path.Combine(directory.FullName, "core"));
            foreach (var marker in Markers)
            {
                File.WriteAllBytes(Path.Combine(directory.FullName, marker), []);
            }

            var core = Path.Combine(directory.FullName, "core");

            Assert.True(TacticsDialogueRoute.TryLocate(directory.FullName, out var fromRoot));
            Assert.Equal(directory.FullName, fromRoot, ignoreCase: true);
            Assert.True(TacticsDialogueRoute.TryLocate(core, out var fromCore));
            Assert.Equal(directory.FullName, fromCore, ignoreCase: true);
            Assert.False(TacticsDialogueRoute.TryLocate(Path.Combine(directory.FullName, Markers[0]), out _));
            Assert.False(TacticsDialogueRoute.TryLocate(other.FullName, out _));
            Assert.False(TacticsDialogueRoute.TakesTree(directory.FullName, LoadOrder));
            Assert.True(TacticsDialogueRoute.TakesTree(directory.FullName, null));
        }
        finally
        {
            directory.Delete(recursive: true);
            other.Delete(recursive: true);
        }
    }
}
