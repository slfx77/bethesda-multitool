using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Travels.Saves;

/// <summary>A cell and facing as a save stores them: the map id (1 is the camp), x, y and 1 north to 4 west.</summary>
internal sealed record TravelsSavePlace(sbyte Map, sbyte X, sbyte Y, sbyte Facing);

/// <summary>One stored value whose meaning the game's code does not settle, named by where it is.</summary>
/// <param name="Record">The record id.</param>
/// <param name="Offset">
///     The byte offset in that record. In record 1 it counts from the end of the character's name, whose length moves
///     every later field, so one field keeps one offset in every save.
/// </param>
/// <param name="Value">The value as stored (signed, as the game reads it).</param>
internal sealed record TravelsSaveOpenValue(int Record, int Offset, long Value);

/// <summary>
///     One monster of a map's table (28 bytes): its serial, type, hit points, cell, map, state and time, plus the bytes
///     whose meaning is Open (byte 6, byte 8, bytes 18 to 27), kept as stored.
/// </summary>
internal sealed record TravelsSaveMonster(
    short Serial,
    sbyte Type,
    sbyte HitPoints,
    sbyte X,
    sbyte Y,
    sbyte Map,
    sbyte State,
    long Time,
    ImmutableArray<byte> OpenBytes);

/// <summary>One chest (8 bytes): its cell, state, lock tier and level, and the item it holds.</summary>
/// <param name="X">The chest's cell x.</param>
/// <param name="Y">The chest's cell y.</param>
/// <param name="State">0 or 1 when the chest is made (1 marks the first chest), 2 once the player opened it.</param>
/// <param name="LockTier">The lock tier (the high two bits of byte 3).</param>
/// <param name="Level">The chest's level (the low six bits of byte 3).</param>
/// <param name="Item">The item number, 1-based as in the inventory.</param>
/// <param name="Serial">The item serial, an identity carried between chest, inventory and bag.</param>
/// <param name="Value">The item's per-instance value: a bonus on weapons and armor, the spell number on a scroll.</param>
internal sealed record TravelsSaveChest(
    sbyte X,
    sbyte Y,
    sbyte State,
    int LockTier,
    int Level,
    byte Item,
    short Serial,
    byte Value);

/// <summary>One dropped bag (7 bytes): its cell, the item it holds and its flags.</summary>
/// <param name="X">The bag's cell x.</param>
/// <param name="Y">The bag's cell y.</param>
/// <param name="Item">The item number, 1-based as in the inventory.</param>
/// <param name="Serial">The item serial.</param>
/// <param name="Value">The item's per-instance value, as in the inventory.</param>
/// <param name="Flags">3 when the player dropped it, 1 when a chest was opened with the inventory full.</param>
internal sealed record TravelsSaveBag(sbyte X, sbyte Y, byte Item, short Serial, byte Value, byte Flags);

/// <summary>The object tables of one map as the save restores them; the camp (map 1) has bags only.</summary>
internal sealed record TravelsSaveMap(
    int Map,
    ImmutableArray<TravelsSaveMonster> Monsters,
    ImmutableArray<TravelsSaveChest> Chests,
    ImmutableArray<TravelsSaveBag> Bags);
