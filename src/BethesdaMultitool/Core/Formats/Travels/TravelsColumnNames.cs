using System.Collections.Immutable;
using System.Globalization;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Travels;

/// <summary>One column of monstersin.dat as both games' code uses it (the same in Stormhold and Dawnstar).</summary>
/// <param name="Index">The column, 0 to 16.</param>
/// <param name="Field">The record field key, also the name a view shows.</param>
/// <param name="IsRead">False when no code of either game reads the column after the load.</param>
/// <param name="Meaning">One line: what the code does with it, in the unit it uses.</param>
internal sealed record TravelsColumn(int Index, string Field, bool IsRead, string Meaning);

/// <summary>
///     The names of the Stormhold and Dawnstar data columns that the games' code settles: the one place the record
///     synthesizer and the actor list take them from.
///     <para>
///         The games' code gives no names (its classes and fields are obfuscated): every name here is this port's,
///         from what the code does with the value. Each meaning is Read in both games' code unless it says otherwise;
///         the evidence, the labels and what stays Open are in docs/formats/reference/travels-mobile.md, section
///         "Stormhold and Dawnstar: table columns". A name one game's code proves is never carried over to the other
///         game by analogy: the item columns D and E are named in Dawnstar only.
///     </para>
/// </summary>
internal static class TravelsColumnNames
{
    /// <summary>The record field of column 11.</summary>
    public const string AfflictionField = "Affliction";

    /// <summary>The record field that names the ailment of column 11 (1 to 8 only).</summary>
    public const string AfflictionNameField = "AfflictionName";

    private const string OtherGame = "Only Stormhold and Dawnstar have these tables.";

    /// <summary>Dawnstar's ailment names, value 1 first, as its status screen shows them.</summary>
    private static readonly string[] DawnstarAilments =
    [
        "Frost Limbs", "Snow Mirage", "Blind", "Troll Thirst", "Glacier Curse", "Grievous Harm", "Terrified",
        "Winter Worn"
    ];

    /// <summary>Stormhold's ailment names, value 1 first, as its status screen shows them.</summary>
    private static readonly string[] StormholdAilments =
    [
        "Stone Blood", "Delusions", "Blind", "Vampirism", "Mana Burn", "Grievous Harm", "Terrified", "Haunted"
    ];

    /// <summary>
    ///     The four people a Gift Item's levels are for, in the order of its bit pairs, the highest bits first: Dawnstar's
    ///     champions 5 to 8 by name; Stormhold's persons 0 to 3 by number (who they are was not read, so they are never
    ///     joined to the camp people's names).
    /// </summary>
    private static readonly string[] DawnstarGiftReceivers = ["Alhavara", "Beatrice", "Chung", "Delacroix"];

    private static readonly string[] StormholdGiftReceivers = ["person 0", "person 1", "person 2", "person 3"];

    /// <summary>monstersin.dat's 17 columns in index order.</summary>
    public static ImmutableArray<TravelsColumn> Monsters { get; } =
    [
        new(0, "Id", false, "Equals the row number plus 1; not read by the game (its type is the row index plus 1)."),
        new(1, "Family", false, "A grouping of the types by fives; not read by the game."),
        new(2, "SkillAdvantageCap", true,
            "The most ranks by which the player's skill rank over the monster's rank counts in a contest (ranks)."),
        new(3, "AttackChance", true,
            "The monster's percentage in its attack contest, less 5 per rank of the player's armor-skill advantage, "
            + "kept within 10 to 95."),
        new(4, "AttackRank", true,
            "The rank the player's armor skill is measured against when the monster attacks; with MagicRank it decides "
            + "whether the three kill items work (ranks)."),
        new(5, "Damage", true,
            "The monster's raw damage before the player's armor rating, at least 4 after it; the player loses that many "
            + "hundredths of maximum health (item power scale)."),
        new(6, "DefenseChance", true,
            "The monster's percentage against the player's melee blow, less 5 per rank of advantage, "
            + "kept within 10 to 95."),
        new(7, "DefenseRank", true, "The rank the player's weapon skill is measured against in melee (ranks)."),
        new(8, "Armor", true,
            "Subtracted from the player's melee damage and from the damage of spells 9, 11 and 20 (item power scale)."),
        new(9, "MagicResistChance", true,
            "The monster's percentage against a spell cast at it, less 5 per rank of advantage, kept within 10 to 95."),
        new(10, "MagicRank", true,
            "The rank the player's spell school is measured against; it also sets the strength of spells 16, 19 and 20 "
            + "and, with AttackRank, whether the three kill items work (ranks)."),
        new(11, AfflictionField, true,
            "The ailment the player gets 30 times in 100 when the monster's attack contest gives 3 (0 none; 1 to 8 the "
            + "game's ailments)."),
        new(12, "Column12", false, "Not read by the game."),
        new(13, "Column13", false, "Not read by the game."),
        new(14, "HitPoints", true,
            "The monster's full hit points; every blow the player deals is first scaled by this value / 100."),
        new(15, "DropChance", true, "The percent chance that the monster drops loot."),
        new(16, "LootRolls", true, "How many 1 to 100 rolls the loot step makes; the highest picks the loot column.")
    ];

    /// <summary>The game's name of ailment 1 to 8, or null for 0 or any other value.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="value">The value of column 11.</param>
    /// <returns>The name the game's status screen shows, or null.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    public static string? AfflictionName(BethesdaGame game, int value)
    {
        var names = game switch
        {
            BethesdaGame.Stormhold => StormholdAilments,
            BethesdaGame.Dawnstar => DawnstarAilments,
            _ => throw new ArgumentOutOfRangeException(nameof(game), game, OtherGame)
        };

        return value is >= 1 and <= 8 ? names[value - 1] : null;
    }

    /// <summary>The record field that shows itemsin.dat's power byte for an item type number.</summary>
    /// <param name="typeIndex">The item's 1-based type number (column A).</param>
    /// <returns>WeaponValue (1 to 4), ArmorValue (5 to 10), GiftAppreciation (11), else Power.</returns>
    public static string PowerField(int typeIndex)
    {
        return typeIndex switch
        {
            >= 1 and <= 4 => "WeaponValue",
            >= 5 and <= 10 => "ArmorValue",
            11 => "GiftAppreciation",
            _ => "Power"
        };
    }

    /// <summary>
    ///     The power byte as the record shows it: types 1 to 10 the SIGNED value the games use (int); type 11 the four
    ///     2-bit levels, highest bits first, as text; any other type the stored byte (int).
    /// </summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="typeIndex">The item's 1-based type number (column A).</param>
    /// <param name="power">The stored byte (column C).</param>
    /// <returns>An <see cref="int" />, or for type 11 a <see cref="string" />.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    public static object PowerValue(BethesdaGame game, int typeIndex, byte power)
    {
        var receivers = game switch
        {
            BethesdaGame.Stormhold => StormholdGiftReceivers,
            BethesdaGame.Dawnstar => DawnstarGiftReceivers,
            _ => throw new ArgumentOutOfRangeException(nameof(game), game, OtherGame)
        };

        if (typeIndex is >= 1 and <= 10)
        {
            return (int)(sbyte)power;
        }

        if (typeIndex != 11)
        {
            return (int)power;
        }

        var levels = new string[receivers.Length];
        for (var i = 0; i < receivers.Length; i++)
        {
            var level = (power >> (6 - (2 * i))) & 0x3;
            levels[i] = string.Create(CultureInfo.InvariantCulture, $"{receivers[i]}: {level}");
        }

        return string.Join(", ", levels);
    }

    /// <summary>The record field of itemsin.dat column D: BuyPrice in Dawnstar, Value in Stormhold.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <returns>The field key.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    public static string BuyField(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Stormhold => "Value",
            BethesdaGame.Dawnstar => "BuyPrice",
            _ => throw new ArgumentOutOfRangeException(nameof(game), game, OtherGame)
        };
    }

    /// <summary>The record field of itemsin.dat column E: SellPrice in Dawnstar, Value35 in Stormhold.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <returns>The field key.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    public static string SellField(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Stormhold => "Value35",
            BethesdaGame.Dawnstar => "SellPrice",
            _ => throw new ArgumentOutOfRangeException(nameof(game), game, OtherGame)
        };
    }
}
