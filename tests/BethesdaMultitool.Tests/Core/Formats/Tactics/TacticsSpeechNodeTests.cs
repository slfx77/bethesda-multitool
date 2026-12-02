using BethesdaMultitool.Core.Formats.Tactics;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tactics;

/// <summary>
///     A mission's speech list as TacticsMissionWorld keeps it (TAC-SPEECH: the walk of <c>FUN_004ff080</c>, its rows
///     kept) and a node's play rules (TacticsSpeechNode): the rows the game picks among and the slot j event. The
///     worlds are the independent world writer's (<see cref="TacticsMissionWorldBuilder" />); every expected value is
///     worked by hand from the read and VERIFY's correction.
/// </summary>
public sealed class TacticsSpeechNodeTests
{
    private static readonly (string Key, string Event)[] Rows =
    [
        ("T_A", "E1"), ("None", ""), ("T_Missing", "E3"), ("T_B", ""), ("", ""), ("T_C", "E6")
    ];

    private static readonly string[] Thirds = ["t1", "t2", "t3", "t4", "t5", "t6"];

    private static readonly int[] Candidates = [0, 3, 5];

    /// <summary>
    ///     Each node keeps its mode byte, name, six rows and default event in stored order: version 3 its trailing
    ///     string; version 2 the LAST row's third string (each is read into the same field, 0x4ff1a4); version 1 none
    ///     (the writer never writes its "never written"). A mode byte other than 0 and 1 is kept as stored, with no
    ///     mode. The count stays the list's. Near misses: version 2's first third ("t1"), an empty default, the rows
    ///     dropped, version 1 reading a default past its rows, mode byte 2 taken as Floating or Windowed.
    /// </summary>
    [Fact]
    public void TheWorldKeepsEachNodesRows()
    {
        var world = Parse(
            new TacticsMissionWorldBuilder.SpeechNodeEntry("3", 0, "Guard_A00_F", Rows, "E_Default"),
            new TacticsMissionWorldBuilder.SpeechNodeEntry("2", 1, "Old_W", Rows, "unused", Thirds),
            new TacticsMissionWorldBuilder.SpeechNodeEntry("1", 2, "Odd_X", Rows, "never written"));

        Assert.Equal(3, world.SpeechNodeCount);
        var guard = world.SpeechNodes[0];
        Assert.Equal((3, (byte)0, "Guard_A00_F", "E_Default"),
            (guard.Version, guard.ModeByte, guard.Name, guard.DefaultEvent));
        Assert.Equal(TacticsSpeechMode.Floating, guard.Mode);
        Assert.Equal(Rows.Select(static row => new TacticsSpeechRow(row.Key, row.Event)), guard.Rows);
        var old = world.SpeechNodes[1];
        Assert.Equal(TacticsSpeechMode.Windowed, old.Mode);
        Assert.Equal("t6", old.DefaultEvent);
        var odd = world.SpeechNodes[2];
        Assert.Equal((1, (byte)2, "Odd_X", string.Empty), (odd.Version, odd.ModeByte, odd.Name, odd.DefaultEvent));
        Assert.Null(odd.Mode);
        Assert.Equal(guard.Rows, odd.Rows);
    }

    /// <summary>
    ///     The game picks among the rows whose key is non-empty and has a non-empty line: slots 0, 3 and 5 (the
    ///     editor's None, a key no file defines, an empty key and a key defined empty all drop out). Near miss: slot 2
    ///     kept.
    /// </summary>
    [Fact]
    public void OnlyRowsWithALineAreCandidates()
    {
        var node = new TacticsSpeechNode(3, 0, "N", Rows.Select(static row => new TacticsSpeechRow(row.Key, row.Event))
            .ToList(), "E_Default");
        var lines = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["T_A"] = "a",
            ["T_B"] = "b",
            ["T_C"] = "c",
            ["T_Missing2"] = string.Empty
        };

        Assert.Equal(Candidates, node.CandidateSlots(key => lines.GetValueOrDefault(key)));
        Assert.Empty(new TacticsSpeechNode(3, 0, "N", Enumerable.Repeat(new TacticsSpeechRow("T_Missing2", "E"), 6)
            .ToList(), string.Empty).CandidateSlots(key => lines.GetValueOrDefault(key)));
    }

    /// <summary>
    ///     The posted event is SLOT j's, j the chosen row's place among the candidates (VERIFY section 2): T_A (j 0)
    ///     posts E1; T_B (j 1) finds slot 1's event empty and posts the default; T_C (j 2) posts E3, slot 2's event,
    ///     though its own slot holds E6. Near miss: E6, the row's own.
    /// </summary>
    [Fact]
    public void ThePostedEventIsSlotJs()
    {
        var node = new TacticsSpeechNode(3, 0, "N", Rows.Select(static row => new TacticsSpeechRow(row.Key, row.Event))
            .ToList(), "E_Default");

        Assert.Equal("E1", node.PostedEvent(0));
        Assert.Equal("E_Default", node.PostedEvent(1));
        Assert.Equal("E3", node.PostedEvent(2));
        Assert.Equal("E6", node.OwnEvent(5));
        Assert.Equal("E_Default", node.OwnEvent(3));
    }

    /// <summary>A node holds six rows: five are refused.</summary>
    [Fact]
    public void ANodeHoldsSixRows()
    {
        var five = Enumerable.Repeat(new TacticsSpeechRow("K", string.Empty), 5).ToList();

        Assert.Throws<ArgumentException>(() => new TacticsSpeechNode(3, 0, "N", five, string.Empty));
    }

    private static TacticsMissionWorld Parse(params TacticsMissionWorldBuilder.SpeechNodeEntry[] nodes)
    {
        var bytes = TacticsMissionWorldBuilder.Build(new TacticsMissionWorldBuilder.Options { SpeechNodes = nodes });
        Assert.True(TacticsMissionWorld.TryParse(bytes, "test.mis", TacticsMissionWorldBuilder.ContainerVersion,
            out var world, out var error), error);
        return world;
    }
}
