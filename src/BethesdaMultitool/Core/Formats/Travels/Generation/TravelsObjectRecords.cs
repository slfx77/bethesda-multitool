using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Travels.Generation;

/// <summary>When the game makes a map's objects, as this port shows them.</summary>
internal enum TravelsObjectState
{
    /// <summary>As a new game places them: Dawnstar's every dungeon (made at load), Stormhold's group 0, the hubs.</summary>
    NewGame,

    /// <summary>
    ///     As the game places them when it opens the dungeon: Stormhold's groups 1 to 8, populated in play when the
    ///     gift points reach a group's threshold. Cells, types, lock bytes and contents are the same whenever that
    ///     happens; the serials depend on play.
    /// </summary>
    OnOpening
}

/// <summary>The texts that say which state a map's objects are shown in.</summary>
internal static class TravelsObjectStates
{
    /// <summary>The label of <see cref="TravelsObjectState.NewGame" />.</summary>
    public const string NewGameLabel = "as a new game places them";

    /// <summary>The label of <see cref="TravelsObjectState.OnOpening" />.</summary>
    public const string OnOpeningLabel =
        "as the game places them when it opens this dungeon (by the same rules; not compared with a running game)";

    /// <summary>What play changes, said wherever the objects are shown.</summary>
    public const string AtStartSentence = "in play monsters move and chests can be emptied";

    /// <summary>The label of a state.</summary>
    /// <param name="state">The state.</param>
    /// <returns>The label.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Not a state.</exception>
    public static string Label(TravelsObjectState state)
    {
        return state switch
        {
            TravelsObjectState.NewGame => NewGameLabel,
            TravelsObjectState.OnOpening => OnOpeningLabel,
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Not an object state.")
        };
    }
}

/// <summary>
///     One monster as the object step creates it (S3-objects-dawnstar 4.2 to 4.4; S3-objects-stormhold 4.2 to 4.4).
/// </summary>
/// <param name="MapId">The map id (record byte 7).</param>
/// <param name="Room">The room index in acceptance order whose point the monster stands on.</param>
/// <param name="X">The column, the room point's x narrowed to a byte (record byte 4).</param>
/// <param name="Y">The row, the room point's y narrowed to a byte (record byte 5).</param>
/// <param name="Type">The monster type, 1-based (record byte 2).</param>
/// <param name="TypeName">The type's name in <c>monstersin.dat</c>.</param>
/// <param name="TableByte">Byte 14 of the type's <c>monstersin.dat</c> row, as stored (record byte 3).</param>
/// <param name="Serial">The monster serial (record bytes 0 and 1), or null when it depends on play.</param>
internal sealed record TravelsMonsterRecord(
    int MapId,
    int Room,
    int X,
    int Y,
    int Type,
    string TypeName,
    byte TableByte,
    short? Serial)
{
    /// <summary>The bytes of the game's monster record.</summary>
    public const int RecordLength = 28;

    /// <summary>
    ///     The game's 28-byte record at creation: the serial big-endian, the type, the table byte, x, y, a flag 0, the
    ///     map id, then 20 zero bytes (two fields never set, a 64-bit field and ten bytes).
    /// </summary>
    /// <returns>The 28 bytes, or null when the serial depends on play.</returns>
    public ImmutableArray<byte>? Bytes()
    {
        if (Serial is not { } serial)
        {
            return null;
        }

        var bytes = new byte[RecordLength];
        bytes[0] = unchecked((byte)(serial >> 8));
        bytes[1] = unchecked((byte)serial);
        bytes[2] = unchecked((byte)Type);
        bytes[3] = TableByte;
        bytes[4] = unchecked((byte)X);
        bytes[5] = unchecked((byte)Y);
        bytes[7] = unchecked((byte)MapId);
        return ImmutableArray.Create(bytes);
    }
}

/// <summary>
///     One chest as the object step creates it (S3-objects-dawnstar 5.2 to 5.4; S3-objects-stormhold 5.3 to 5.6).
/// </summary>
/// <param name="MapId">The map id.</param>
/// <param name="Position">The chest's position 0 to 4 in the sorted order of the rooms; position 0 holds the gift.</param>
/// <param name="Room">The room index in acceptance order.</param>
/// <param name="X">The column (record byte 0).</param>
/// <param name="Y">The row (record byte 1).</param>
/// <param name="LockTier">The lock draw, 0 to 2.</param>
/// <param name="Level">The map's level, 1 to 36.</param>
/// <param name="Contents">The contents value as the draw returns it (record bytes 4 and 7 come from it).</param>
/// <param name="ContentsName">The name of the item whose id is record byte 4, or "no item".</param>
/// <param name="Serial">The item serial (record bytes 5 and 6), or null when it depends on play.</param>
/// <param name="CellAttempts">The cells drawn for this chest, the accepted one included.</param>
internal sealed record TravelsChestRecord(
    int MapId,
    int Position,
    int Room,
    int X,
    int Y,
    int LockTier,
    int Level,
    int Contents,
    string ContentsName,
    short? Serial,
    int CellAttempts)
{
    /// <summary>The bytes of the game's chest record.</summary>
    public const int RecordLength = 8;

    /// <summary>The item whose amount the record's byte 7 carries (S3-objects-dawnstar 5.2 step 6).</summary>
    public const int SecondByteItem = 86;

    /// <summary>Record byte 3: (tier shifted left 6) OR level, narrowed to a byte, kept as its 8 bits.</summary>
    public byte LockByte => unchecked((byte)TravelsObjectMath.ToSignedByte((LockTier << 6) | Level));

    /// <summary>Record byte 4: the contents AND 255.</summary>
    public byte ContentsByte => unchecked((byte)(Contents & 255));

    /// <summary>
    ///     Record byte 7: when byte 4, read as a signed byte, is 86, the contents shifted right 8 without sign AND 255;
    ///     else 0.
    /// </summary>
    public byte SecondByte => TravelsObjectMath.ToSignedByte(Contents & 255) == SecondByteItem
        ? unchecked((byte)((Contents >>> 8) & 255))
        : (byte)0;

    /// <summary>
    ///     The game's 8-byte record: x, y, 0 (the first-chest flag, cleared before it is written), the lock byte, the
    ///     contents' low byte, the serial big-endian, the second byte.
    /// </summary>
    /// <returns>The 8 bytes, or null when the serial depends on play.</returns>
    public ImmutableArray<byte>? Bytes()
    {
        if (Serial is not { } serial)
        {
            return null;
        }

        var bytes = new byte[RecordLength];
        bytes[0] = unchecked((byte)X);
        bytes[1] = unchecked((byte)Y);
        bytes[3] = LockByte;
        bytes[4] = ContentsByte;
        bytes[5] = unchecked((byte)(serial >> 8));
        bytes[6] = unchecked((byte)serial);
        bytes[7] = SecondByte;
        return ImmutableArray.Create(bytes);
    }
}

/// <summary>One person the game's code places: a hub person or a Dawnstar champion.</summary>
/// <param name="MapId">The map id.</param>
/// <param name="Row">The row of the game's people table.</param>
/// <param name="Name">The name.</param>
/// <param name="SlotName">The string the game offers to its view slots for this person.</param>
/// <param name="X">The column.</param>
/// <param name="Y">The row of the grid.</param>
internal sealed record TravelsPersonRecord(int MapId, int Row, string Name, string SlotName, int X, int Y);

/// <summary>How a map's objects were placed, or why they were not.</summary>
/// <param name="RuleId">The rule set (<see cref="TravelsObjectRules.RuleId" />, or the hub rule's id for a hub).</param>
/// <param name="DrawCount">The object draws made; at a refusal, the draws made until then.</param>
/// <param name="CellAttempts">The chest cells drawn over the five chests.</param>
/// <param name="Refusal">Why the map has no monsters and chests, or null.</param>
internal sealed record TravelsObjectProvenance(string RuleId, int DrawCount, int CellAttempts, string? Refusal);

/// <summary>One map's objects: its monsters, chests and people, and its grid with the object bits.</summary>
/// <param name="MapId">The map id.</param>
/// <param name="State">When the game makes these objects.</param>
/// <param name="Monsters">The monsters in creation order (a replaced Dawnstar monster dropped).</param>
/// <param name="Chests">The chests in position order.</param>
/// <param name="People">The people the game's code places in this map (hub people, a Dawnstar champion).</param>
/// <param name="Grid">
///     The grid with bits 2 and 16 when placed; the walls-only grid when not, and for a hub; null when the walls were
///     refused.
/// </param>
/// <param name="Provenance">How the objects were placed.</param>
internal sealed record TravelsMapObjects(
    int MapId,
    TravelsObjectState State,
    ImmutableArray<TravelsMonsterRecord> Monsters,
    ImmutableArray<TravelsChestRecord> Chests,
    ImmutableArray<TravelsPersonRecord> People,
    TravelsInteriorGrid? Grid,
    TravelsObjectProvenance Provenance)
{
    /// <summary>Whether the monsters and chests were placed (people are always listed).</summary>
    public bool IsPlaced => Provenance.Refusal is null;
}
