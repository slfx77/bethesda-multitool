namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One record of an Oblivion PSP <c>rwID_ITEMS</c> table as <see cref="OblivionPspItemReader" /> read it (little-endian
///     on disk), every stored value kept. The storage is the item layout study's (Measured; <see cref="OblivionPspItemLayout" />).
/// </summary>
/// <remarks>
///     The meanings in the member names come from the program reading of the boot files (docs/formats/reference/oblivion-psp.md,
///     "Oblivion PSP: items, rules and icons"), each with the builds it was read for; 2007-1-11 and 2007-2-1 were not read,
///     so for those builds every meaning below is "not read for this build". A meaning holds only for the builds its
///     member names; for any other build it was not read. A family that lacks a field gives null; a family
///     that has it gives the stored value, 0 included.
/// </remarks>
/// <param name="Index">The record's array index (the program addresses an item by it: Read for 2007-1-31; another build numbers it differently).</param>
/// <param name="BlockOffset">The record's block offset.</param>
/// <param name="Name">The item's name (+0x00), its identifier.</param>
/// <param name="Class">The class name (+0x24); the program compares it by its stored hash only (Read for 2007-1-31 and 2007-4-27).</param>
/// <param name="Category">The category name (+0x48); compared by its stored hash only (Read for 2007-1-31 and 2007-4-27).</param>
/// <param name="Asset">
///     The asset string (+0x6C), Latin-1, or null for a null pointer. The shown name is the string-database text under the
///     add fold of this string as stored, case kept (Read for 2006-11-21, 2007-1-31 and 2007-4-27).
/// </param>
/// <param name="Icon">The icon name (+0x70), a name of the icon table.</param>
/// <param name="Element">
///     The element name (+0x94, R212 only; null in R176). No reader of it was found in the item code searched (Measured,
///     a census by both program readers, all three builds read).
/// </param>
/// <param name="Weight">n1, u16: the weight (Read for 2007-1-31: unsigned 16-bit; the heavy armour rule at 126 or more).</param>
/// <param name="Price">n2, u16: the price, scaled in shops (Read for 2007-1-31).</param>
/// <param name="Damage">n3, u16: the damage (Read for 2007-1-31).</param>
/// <param name="ArmourRating">n4, u16: the armour rating (Read for 2007-1-31).</param>
/// <param name="LevelNeeded">
///     n5, u16: the level needed to use it from the inventory (the meaning Read for 2007-1-31; the u16 load and the level
///     test Read for 2006-11-21, 2007-1-31 and 2007-4-27).
/// </param>
/// <param name="Fill">The two unwritten bytes after the numbers, as stored (0xCD 0xCD on every measured record).</param>
/// <param name="RuleOnEnter">rule1, or null: run when the item enters a slot (Read for 2006-11-21, 2007-1-31 and 2007-4-27).</param>
/// <param name="RuleOnLeave">rule2, or null: run when it leaves a slot, before the new item's rule1 (Read for the same three builds).</param>
/// <param name="RuleOnUse">rule3, or null: run on use, a strike, a bow hit or a cast (Read for 2007-1-31).</param>
/// <param name="Tail">
///     The u32 at the record's end (+0xD0, R176 +0xAC): 0 or 1 on every measured record. No reader of it was found in the
///     item code searched (Measured, a census by both program readers).
/// </param>
internal sealed record OblivionPspItem(
    int Index,
    int BlockOffset,
    OblivionPspHashedName Name,
    OblivionPspHashedName Class,
    OblivionPspHashedName Category,
    string? Asset,
    OblivionPspHashedName Icon,
    OblivionPspHashedName? Element,
    ushort Weight,
    ushort Price,
    ushort Damage,
    ushort ArmourRating,
    ushort LevelNeeded,
    ReadOnlyMemory<byte> Fill,
    string? RuleOnEnter,
    string? RuleOnLeave,
    string? RuleOnUse,
    uint Tail);
