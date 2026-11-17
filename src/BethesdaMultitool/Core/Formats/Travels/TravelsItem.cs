namespace BethesdaMultitool.Core.Formats.Travels;

/// <summary>
///     One row of <c>itemsin.dat</c>, assembled from the file's six parallel columns and joined
///     with its type name.
/// </summary>
/// <param name="Id">
///     1-based item id — what every other table references (the loot table's item columns, a
///     scroll's packed <c>item | spell &lt;&lt; 8</c>), so it is the item's identity, not an
///     enumeration artefact.
/// </param>
/// <param name="Name">Item name from the file's second string list.</param>
/// <param name="TypeIndex">Column A: 1-based index into the type-name list.</param>
/// <param name="TypeName">The resolved type name, joined by <paramref name="TypeIndex" />.</param>
/// <param name="Tier">
///     Column B: the level band loot and trainer gifts draw from, 1..5, and 0 for the types that
///     are never rolled for (Scroll, Special, Magic Weapon).
/// </param>
/// <param name="Power">
///     Column C, kept here as stored (0 to 255); both games read it as a SIGNED byte. Its meaning is by item type number:
///     types 1 to 4 (weapons) the raw damage of the equipped weapon in every melee blow; types 5 to 10 (armor and shield)
///     a value weighted into the armor rating (body 4, boots 2, gloves 2, helmet 1, shield 1, the sum divided by 10);
///     type 11 (Gift Item) four 2-bit appreciation levels, one per receiving person, the first in the highest bits;
///     Stormhold's type 15 (Hollow Crystal) an amount subtracted from a counter of the person who receives it, whose
///     meaning is not known. No code of either game reads it for any other type.
/// </param>
/// <param name="Value">
///     Column D: in Dawnstar the buy price, the gold a merchant takes for the item and shows beside its name; Stormhold
///     never reads it (retail 0..6,580).
/// </param>
/// <param name="Value35">
///     Column E: in Dawnstar the sell price, the gold the player receives and the shop shows; Stormhold never reads it.
///     Exactly <c>floor(Value * 7 / 20)</c> on all 109 Stormhold rows and 100 of Dawnstar's 101 (Troll War Axe
///     2209 -&gt; 683, not the 773 the ratio predicts).
/// </param>
/// <param name="Slot">
///     Column F: equipment slot, a pure function of the type — weapon hand 0, body 1, boots 2,
///     gloves 3, helmet 4, shield 5, lock pick 6, and −1 for everything that cannot be equipped.
/// </param>
internal sealed record TravelsItem(
    int Id,
    string Name,
    sbyte TypeIndex,
    string TypeName,
    sbyte Tier,
    byte Power,
    short Value,
    short Value35,
    sbyte Slot);
