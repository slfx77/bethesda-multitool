using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Travels;

/// <summary>
///     One row of <c>monstersin.dat</c>: a name plus the row's
///     <see cref="TravelsMonsterTable.StatColumnCount" /> stat bytes, kept in file order.
///     <para>
///         Stored as <see cref="byte" />, as Dawnstar's column accessor returns them (0 to 255); its attack, loot and
///         construction code reads columns 2 to 5, 11, 14, 15 and 16 SIGNED instead. Stormhold's accessor and the
///         same reads were located but not checked for the sign (taken to be the same). No shipped value reaches
///         128, so both readings give the same values for the retail tables (docs/formats/reference/travels-mobile.md,
///         "Stormhold and Dawnstar: table columns"). The record names every column
///         (<see cref="TravelsColumnNames.Monsters" />); the properties below are the columns other code of this app
///         reads.
///     </para>
/// </summary>
/// <param name="Id">Column 0, a 1-based id that equals the row ordinal plus one in both games.</param>
/// <param name="Name">Monster name from the file's string list.</param>
/// <param name="Stats">All 17 stat bytes, column 0 included, in file order.</param>
internal sealed record TravelsMonster(int Id, string Name, ImmutableArray<byte> Stats)
{
    /// <summary>
    ///     Column 1: a grouping of the types by fives (1 for types 1 to 5 up to 8 for 36 to 40, then 9 for type 41 and,
    ///     in Dawnstar, 10 for type 42). No code of either game reads it: a dungeon takes its monster types from a
    ///     per-level table, not from this column (docs/formats/reference/travels-mobile.md, "Stormhold and Dawnstar:
    ///     table columns").
    /// </summary>
    public byte Family => Stats[1];

    /// <summary>Column 14: hit points, copied onto the instance when the monster spawns.</summary>
    public byte HitPoints => Stats[14];

    /// <summary>Column 15: percentage chance of dropping loot on death (retail 40 / 80 / 100).</summary>
    public byte DropChance => Stats[15];

    /// <summary>
    ///     Column 16: how many loot-quality rolls the drop gets, best result winning (retail 1..5).
    /// </summary>
    public byte LootRolls => Stats[16];
}
