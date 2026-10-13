namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The option that makes a random dungeon the active main-quest target, which only a save game knows: the province and
///     local of one of the two targets the quest chooser drew among the undiscovered locals 34 to 47 (26F7:0C0A and
///     26F7:0D32 fill [FE2]/[FE3] and [FE4]/[FE5]). For such a dungeon 2294:0ED4 sets four levels (the count draw still
///     happens, so the base seed, the chunks and the planes of the first levels do not change), and on the last level
///     2294:0E90 calls 2294:0F11, which takes the last TARG off the level's list and writes the chest flat there
///     (<see cref="ArenaRandomDungeonQuestChest" />). Without the option, the default, a dungeon is generated as no
///     quest's target.
/// </summary>
/// <param name="ChestFlat">
///     ITEM[7] of the level's .INF (DGROUP:C93B, the ITEM table at DGROUP:C934): the @FLATS index of <c>chestc.img</c> in
///     RD1.INF. <see cref="ArenaInfMenuTables.Items" /> holds it.
/// </param>
internal sealed record ArenaRandomDungeonQuestTarget(byte ChestFlat)
{
    /// <summary>The ITEM entry 2294:0F24 reads (<c>mov al, [0xc93b]</c>, ITEM base DGROUP:C934).</summary>
    public const int ChestItem = 7;

    /// <summary>The option with ITEM[7] of the level's .INF.</summary>
    /// <param name="tables">The MENU and ITEM tables of RD1.INF.</param>
    /// <returns>The option.</returns>
    public static ArenaRandomDungeonQuestTarget FromInf(ArenaInfMenuTables tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        return new ArenaRandomDungeonQuestTarget(tables.Items[ChestItem]);
    }
}
