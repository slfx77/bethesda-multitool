using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Daggerfall.DaggerfallQbnFixture;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>classic text</c> over a synthetic Daggerfall install, run as the CLI runs it
///     (<see cref="ClassicCommand.Create" />) against a recording console: each quest's text is followed by what its
///     program refers to, named from the install's own MAPS.BSA, FACTION.TXT and quest files, each line led by the
///     record's display name; a faction person takes its faction's name. Both follow the owner's answer of 2026-11-23
///     (ask-df-quest-display-20261123, "Both: show the faction as the person's name, and print the references with the
///     text"). The install: ARENA2 holding ARCH3D.BSA (a marker only), MAPS.BSA (Daggerfall in region 17), FACTION.TXT
///     (faction 40, individual 393), S0000002 (text and a program: a dungeon place its text names by macro, a faction
///     person, an individual, and an action that starts S0000003) and S0000003 (text only).
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class ClassicTextDaggerfallQuestsTests
{
    /// <summary>
    ///     The quests print in name order; S0000002's text is followed by its four references, the place led by the
    ///     name its text writes (<c>L0:crypt</c>), the faction person by its faction's name. Near misses: the old
    ///     printout (text only: no references line), the DQST record's bare-location summary (<c>L0 place 17258</c>),
    ///     the faction person left unnamed (<c>P0 faction 40</c>), the faction person named by the text's macro
    ///     (<c>P0:crypt</c>, a fixture whose P0 hash equals the macro's), and a references block for the text-only
    ///     S0000003 (two blocks).
    /// </summary>
    [Fact]
    public async Task AnInstall_PrintsEachQuestsReferencesAfterItsText_LedByTheRecordsDisplayNames()
    {
        var install = WriteInstall();
        try
        {
            var (exitCode, text) = await RunAsync(install, "--source", "quests");

            Assert.Equal(0, exitCode);
            AssertInOrder(text,
                "S0000002 1 message(s), ", "(0 items, 2 NPCs, 1 place, 0 clocks, 0 foes, 1 state, 1 action)",
                "#1000", "Go to _crypt_ and ask the guild.",
                "references (4)",
                "L0:crypt place 17258 = Daggerfall (dungeon, Daggerfall region)",
                "P0=\"The Mages Guild\" faction 40 = The Mages Guild",
                "P1=\"Lord Kilbar\" individual 393 = Lord Kilbar",
                "#0 quest 3 = S0000003",
                "S0000003 1 message(s), 0-byte QBN", "#1000", "You are expected.",
                "2 entries shown.");
            Assert.Equal(1, Count(text, "references ("));
            Assert.DoesNotContain("L0 place", text, StringComparison.Ordinal);
            Assert.DoesNotContain("P0 faction", text, StringComparison.Ordinal);
            Assert.DoesNotContain("P0:crypt", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Error:", text, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(install, true);
        }
    }

    /// <summary>
    ///     The references follow a quest only when its text is printed: a filter that keeps S0000003's message alone
    ///     prints no references at all. Near miss: references printed for every quest program whatever the filter keeps
    ///     (S0000002's four lines under no text of their own).
    /// </summary>
    [Fact]
    public async Task AFilter_ThatKeepsNoMessageOfAQuest_PrintsNoneOfItsReferences()
    {
        var install = WriteInstall();
        try
        {
            var (exitCode, text) = await RunAsync(install, "--source", "quests", "--filter", "expected");

            Assert.Equal(0, exitCode);
            AssertInOrder(text, "S0000003 1 message(s), 0-byte QBN", "#1000", "You are expected.", "1 entry shown.");
            Assert.DoesNotContain("S0000002", text, StringComparison.Ordinal);
            Assert.DoesNotContain("references (", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Lord Kilbar", text, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(install, true);
        }
    }

    /// <summary>Writes the install of the remarks to a new temporary directory and returns its root.</summary>
    private static string WriteInstall()
    {
        var root = Path.Combine(Path.GetTempPath(), "bmt-df-text-quests-" + Guid.NewGuid().ToString("N"));
        var arena2 = Path.Combine(root, "ARENA2");
        Directory.CreateDirectory(arena2);
        File.WriteAllBytes(Path.Combine(arena2, "ARCH3D.BSA"), [0x01]);
        var regions = new Dictionary<int, IReadOnlyList<DaggerfallMapsFixture.Location>>
        {
            [17] = [DaggerfallQuestReferenceIndexTests.DaggerfallCity()]
        };
        File.WriteAllBytes(Path.Combine(arena2, "MAPS.BSA"), DaggerfallMapsFixture.Archive(regions));
        File.WriteAllText(Path.Combine(arena2, "FACTION.TXT"),
            "#40\nname: The Mages Guild\n\n#393\nname: Lord Kilbar\n");
        var program = Build(new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            // P0's hash must differ from the text's one macro: "guild" hashes as "crypt" does (3320), and a record
            // whose hash a macro shares takes the macro's name before any game-data name.
            [DaggerfallQbnSection.Npc] =
                [Npc(0, 0x0001, -1, 40, Hash("member")), Npc(1, 0x0001, -8, 393, Hash("lord"))],
            [DaggerfallQbnSection.Place] = [Place(0, 0, 50026 ^ 0x8000, 1, 0, Hash("crypt"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] =
                [ActionRecord(8, 3, -1, Reference(9, 0), Immediate(3), Immediate(3))]
        });
        File.WriteAllBytes(Path.Combine(arena2, "S0000002.QBN"), program);
        File.WriteAllBytes(Path.Combine(arena2, "S0000002.QRC"),
            DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("Go to _crypt_ and ask the guild."))));
        File.WriteAllBytes(Path.Combine(arena2, "S0000003.QRC"),
            DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("You are expected."))));
        return root;
    }

    private static Task<(int ExitCode, string Output)> RunAsync(params string[] arguments)
    {
        return SemanticTes3CommandInvoker.InvokeAsync(ClassicCommand.Create(), ["text", .. arguments],
            TestContext.Current.CancellationToken);
    }

    /// <summary>How many times <paramref name="part" /> occurs in <paramref name="text" />.</summary>
    private static int Count(string text, string part)
    {
        var count = 0;
        for (var at = text.IndexOf(part, StringComparison.Ordinal); at >= 0;
             at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    /// <summary>Asserts that each part occurs in <paramref name="text" />, each after the one before it.</summary>
    private static void AssertInOrder(string text, params string[] parts)
    {
        var from = 0;
        foreach (var part in parts)
        {
            var at = text.IndexOf(part, from, StringComparison.Ordinal);
            Assert.True(at >= 0, $"'{part}' does not follow position {from} in:\n{text}");
            from = at + part.Length;
        }
    }
}
