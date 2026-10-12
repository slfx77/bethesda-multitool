using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;
using Placement = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneFixture.Placement;
using SceneFixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneFixture;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic vectors for <see cref="BosPlacementList" /> (docs/formats/bos-level-worlds.md section 14; BoS level plan
///     S4): the stored layout, the special and light names compared ordinally, the name-hash resolution against the level
///     file in directory order, and every refusal. Each rule carries the rival reading it rules out.
/// </summary>
public sealed class BosPlacementListTests
{
    private static readonly string[] NoProperties = [];

    /// <summary>
    ///     The fixture's four entries read as stored: names, angle, x, y, z, properties (a bare <c>}</c> kept), and their
    ///     kinds: Player1 special, charAmbient_Light a light, the class-0 record resolved (one home), the last unresolved.
    /// </summary>
    [Fact]
    public void TryParse_ReadsTheEntriesAndResolvesTheirNames()
    {
        var list = Parse(SceneFixture.PlacementList(SceneFixture.Placements));

        Assert.Equal(4, list.Entries.Count);
        Assert.Equal(3, list.PropertyCount);
        Assert.Equal((ushort)1, list.Flags);
        var player = list.Entries[0];
        Assert.Equal(("Player1", (short)1024, 10f, 20f, 30f), (player.Name, player.Angle, player.X, player.Y, player.Z));
        Assert.Equal(["team=1"], player.Properties);
        Assert.Equal(BosPlacementKind.Special, player.Kind);
        Assert.Equal(BosPlacementKind.Light, list.Entries[1].Kind);
        var actor = list.Entries[2];
        Assert.Equal(BosPlacementKind.Record, actor.Kind);
        Assert.Equal(SceneFixture.ActorKey, Assert.NotNull(actor.Record).Hash);
        Assert.Equal(1, actor.RecordHomes);
        Assert.Equal(["weapon=none", "}"], actor.Properties);
        Assert.Equal((short)-2048, actor.Angle);
        Assert.Equal(BosPlacementKind.Unresolved, list.Entries[3].Kind);
        Assert.True(player.IsPosition && actor.IsPosition);
        Assert.False(list.Entries[1].IsPosition || list.Entries[3].IsPosition);
    }

    /// <summary>
    ///     The special and light names are compared ordinally: "player1" is no special name and, keying no record, stays
    ///     unresolved. Control: an ordinal-ignore-case comparison would make it special.
    /// </summary>
    [Fact]
    public void TryParse_ComparesSpecialNamesOrdinally()
    {
        var list = Parse(SceneFixture.PlacementList([new Placement("player1", 0, 0, 0, 0, NoProperties)]));

        Assert.Equal(BosPlacementKind.Unresolved, Assert.Single(list.Entries).Kind);
        Assert.Contains(BosPlacementList.SpecialNames, name => string.Equals(name, "player1",
            StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     A name keying two records resolves to the first in directory order and reports two homes. Control: the last
    ///     record is the other one.
    /// </summary>
    [Fact]
    public void TryParse_ResolvesToTheFirstRecordInDirectoryOrder()
    {
        var key = BosNameHash.Compute("twice");
        var file = BosDataFile.Parse(BosLevelFixture.DataFile(
            BosLevelFixture.Record(BosLevelFixture.Plain(2, key, 24)),
            BosLevelFixture.Record(BosLevelFixture.Plain(3, key, 24))), "TWICE.DDF");

        var entry = Assert.Single(BosPlacementList.Parse(
            SceneFixture.PlacementList([new Placement("twice", 0, 0, 0, 0, NoProperties)]), file, "list").Entries);

        var record = Assert.NotNull(entry.Record);
        Assert.Equal((0, 2u, 2), (record.Index, record.Type, entry.RecordHomes));
        Assert.NotEqual(file.Records[^1].Index, record.Index);
    }

    /// <summary>A negative name offset is an unnamed entry, kept with its position.</summary>
    [Fact]
    public void TryParse_KeepsAnUnnamedEntry()
    {
        var list = Parse(SceneFixture.PlacementList([new Placement(null, 0, 1, 2, 3, NoProperties)]));

        var entry = Assert.Single(list.Entries);
        Assert.Equal((BosPlacementKind.Unnamed, (string?)null, -1), (entry.Kind, entry.Name, entry.NameOffset));
    }

    /// <summary>A stored size other than 20 + 4 x (properties + 1) is refused (the walk would desynchronize).</summary>
    [Fact]
    public void TryParse_RefusesAWrongEntrySize()
    {
        var bytes = SceneFixture.PlacementList(SceneFixture.Placements);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(8 + 4), 24);

        Assert.False(TryParse(bytes, out var error));
        Assert.Contains("the stored size 24 is not 20 + 4 x (1 properties + 1) = 28", error, StringComparison.Ordinal);
    }

    /// <summary>A pool that does not end with a NUL as the section's last byte is refused.</summary>
    [Fact]
    public void TryParse_RefusesAPoolWithoutItsFinalNul()
    {
        var bytes = SceneFixture.PlacementList(SceneFixture.Placements);
        bytes[^1] = (byte)'x';

        Assert.False(TryParse(bytes, out var error));
        Assert.Contains("does not end with a NUL", error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     An offset that lands inside a string, not on its start, is refused. Control: the same offset minus one, the
    ///     string's start, reads.
    /// </summary>
    [Fact]
    public void TryParse_RefusesAnOffsetInsideAString()
    {
        var bytes = SceneFixture.PlacementList([new Placement("Player1", 0, 0, 0, 0, ["a=1"])]);
        var property = 8 + 20;
        var start = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(property));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(property), start + 1);

        Assert.False(TryParse(bytes, out var error));
        Assert.Contains("lands on no string of the pool", error, StringComparison.Ordinal);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(property), start);
        Assert.True(TryParse(bytes, out _));
    }

    /// <summary>A count whose entries end before the pool is refused: the walk must end exactly at the pool.</summary>
    [Fact]
    public void TryParse_RefusesAWalkThatEndsBeforeThePool()
    {
        var bytes = SceneFixture.PlacementList(SceneFixture.Placements);
        BinaryPrimitives.WriteInt16LittleEndian(bytes, 3);

        Assert.False(TryParse(bytes, out var error));
        Assert.Contains("not at the string pool", error, StringComparison.Ordinal);
    }

    private static BosDataFile LevelFile()
    {
        return BosDataFile.Parse(SceneFixture.DataFile(), SceneFixture.Code + ".DDF");
    }

    private static BosPlacementList Parse(byte[] bytes)
    {
        return BosPlacementList.Parse(bytes, LevelFile(), "list");
    }

    private static bool TryParse(byte[] bytes, out string error)
    {
        return BosPlacementList.TryParse(bytes, LevelFile(), "list", out _, out error);
    }
}
