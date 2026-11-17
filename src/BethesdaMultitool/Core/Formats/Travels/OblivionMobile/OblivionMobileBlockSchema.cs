using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

/// <summary>How far the audit of 2026-11-13 of the game's block readers stands behind a key's label.</summary>
internal enum OblivionMobileKeyConfidence
{
    /// <summary>The audit holds the label at high confidence.</summary>
    High,

    /// <summary>The audit holds the label at medium confidence (it stood the refuters' check).</summary>
    Medium,

    /// <summary>No build of the game reads the key; its label is "Key N".</summary>
    NotRead
}

/// <summary>One key of a definition block kind: BethesdaMultitool's field key and the audit's label.</summary>
/// <param name="Kind">The block kind.</param>
/// <param name="Key">The key byte.</param>
/// <param name="FieldKey">The field key: the audited label with its words joined and capitalized, punctuation dropped.</param>
/// <param name="Label">The audited label, verbatim.</param>
/// <param name="Confidence">The audit's confidence in the label.</param>
internal sealed record OblivionMobileBlockKey(
    OblivionMobileBlockKind Kind,
    byte Key,
    string FieldKey,
    string Label,
    OblivionMobileKeyConfidence Confidence);

/// <summary>
///     The keys of the nine keyed definition block kinds of Oblivion mobile (J2ME, BIG-endian data): the labels and
///     confidences are those of the audit of 2026-11-13 of the game's ten block readers (the same in the three builds),
///     the field keys are those labels in PascalCase, BethesdaMultitool's. Kind 7 has no keys: its byte pairs are a
///     category and an item.
/// </summary>
internal static class OblivionMobileBlockSchema
{
    /// <summary>The audited label of the first byte of a kind-7 pair.</summary>
    public const string ShopCategoryLabel = "Category";

    /// <summary>The audited label of the second byte of a kind-7 pair.</summary>
    public const string ShopItemLabel = "Item";

    private static readonly OblivionMobileBlockKey[] Table =
    [
        High(OblivionMobileBlockKind.ActorTemplate, 0, "Slot", "Slot"),
        High(OblivionMobileBlockKind.ActorTemplate, 1, "SpriteSet", "Sprite Set"),
        High(OblivionMobileBlockKind.ActorTemplate, 2, "Level", "Level"),
        High(OblivionMobileBlockKind.ActorTemplate, 3, "Strength", "Strength"),
        High(OblivionMobileBlockKind.ActorTemplate, 4, "Intelligence", "Intelligence"),
        High(OblivionMobileBlockKind.ActorTemplate, 5, "Willpower", "Willpower"),
        High(OblivionMobileBlockKind.ActorTemplate, 6, "Agility", "Agility"),
        High(OblivionMobileBlockKind.ActorTemplate, 7, "Speed", "Speed"),
        High(OblivionMobileBlockKind.ActorTemplate, 8, "Endurance", "Endurance"),
        High(OblivionMobileBlockKind.ActorTemplate, 9, "Personality", "Personality"),
        High(OblivionMobileBlockKind.ActorTemplate, 10, "Weapon", "Weapon"),
        High(OblivionMobileBlockKind.ActorTemplate, 11, "Armor", "Armor"),
        NotRead(OblivionMobileBlockKind.ActorTemplate, 12, "Key12", "Key 12"),
        High(OblivionMobileBlockKind.ActorTemplate, 13, "Team", "Team"),
        High(OblivionMobileBlockKind.ActorTemplate, 14, "DetectionRange", "Detection Range"),
        High(OblivionMobileBlockKind.ActorTemplate, 15, "AttackRange", "Attack Range"),
        NotRead(OblivionMobileBlockKind.ActorTemplate, 16, "Key16", "Key 16"),
        High(OblivionMobileBlockKind.ActorTemplate, 17, "GrowthProfile", "Growth Profile"),
        Medium(OblivionMobileBlockKind.ActorTemplate, 18, "CombatStyle", "Combat Style"),
        High(OblivionMobileBlockKind.ActorTemplate, 19, "Spell", "Spell"),
        High(OblivionMobileBlockKind.ActorTemplate, 20, "AttackInterval", "Attack Interval"),

        High(OblivionMobileBlockKind.Armor, 0, "Row", "Row"),
        High(OblivionMobileBlockKind.Armor, 1, "Name", "Name"),
        High(OblivionMobileBlockKind.Armor, 2, "ArmorType", "Armor Type"),
        High(OblivionMobileBlockKind.Armor, 3, "BodySlot", "Body Slot"),
        High(OblivionMobileBlockKind.Armor, 4, "ArmorRating", "Armor Rating"),
        NotRead(OblivionMobileBlockKind.Armor, 5, "Key5", "Key 5"),
        NotRead(OblivionMobileBlockKind.Armor, 6, "Key6", "Key 6"),
        NotRead(OblivionMobileBlockKind.Armor, 7, "Key7", "Key 7"),
        NotRead(OblivionMobileBlockKind.Armor, 8, "Key8", "Key 8"),
        High(OblivionMobileBlockKind.Armor, 9, "Price", "Price"),

        High(OblivionMobileBlockKind.Potion, 0, "Slot", "Slot"),
        High(OblivionMobileBlockKind.Potion, 1, "Name", "Name"),
        High(OblivionMobileBlockKind.Potion, 2, "RestoreHealth", "Restore Health"),
        High(OblivionMobileBlockKind.Potion, 3, "Magicka", "Magicka"),
        High(OblivionMobileBlockKind.Potion, 4, "CuresPoison", "Cures Poison"),
        High(OblivionMobileBlockKind.Potion, 5, "Duration", "Duration"),
        High(OblivionMobileBlockKind.Potion, 6, "AttackBonus", "Attack Bonus"),
        High(OblivionMobileBlockKind.Potion, 7, "ArmorBonus", "Armor Bonus"),
        High(OblivionMobileBlockKind.Potion, 8, "DefenseBonus", "Defense Bonus"),
        NotRead(OblivionMobileBlockKind.Potion, 9, "Key9", "Key 9"),
        High(OblivionMobileBlockKind.Potion, 10, "DamageBonus", "Damage Bonus"),
        Medium(OblivionMobileBlockKind.Potion, 11, "StrengthBonus", "Strength Bonus"),
        NotRead(OblivionMobileBlockKind.Potion, 12, "Key12", "Key 12"),
        High(OblivionMobileBlockKind.Potion, 13, "Price", "Price"),

        High(OblivionMobileBlockKind.Weapon, 0, "Row", "Row"),
        High(OblivionMobileBlockKind.Weapon, 1, "Name", "Name"),
        High(OblivionMobileBlockKind.Weapon, 2, "WeaponType", "Weapon Type"),
        High(OblivionMobileBlockKind.Weapon, 3, "AttackRating", "Attack Rating"),
        NotRead(OblivionMobileBlockKind.Weapon, 4, "Key4", "Key 4"),
        NotRead(OblivionMobileBlockKind.Weapon, 5, "Key5", "Key 5"),
        NotRead(OblivionMobileBlockKind.Weapon, 6, "Key6", "Key 6"),
        High(OblivionMobileBlockKind.Weapon, 7, "Price", "Price"),

        High(OblivionMobileBlockKind.PlayerClass, 0, "Slot", "Slot"),
        High(OblivionMobileBlockKind.PlayerClass, 1, "Name", "Name"),
        High(OblivionMobileBlockKind.PlayerClass, 2, "Skills", "Skills"),
        High(OblivionMobileBlockKind.PlayerClass, 3, "Spells", "Spells"),
        High(OblivionMobileBlockKind.PlayerClass, 4, "StartingWeapon", "Starting Weapon"),
        High(OblivionMobileBlockKind.PlayerClass, 5, "StartingArmor", "Starting Armor"),
        High(OblivionMobileBlockKind.PlayerClass, 6, "Speed", "Speed"),
        High(OblivionMobileBlockKind.PlayerClass, 7, "Strength", "Strength"),
        High(OblivionMobileBlockKind.PlayerClass, 8, "Intelligence", "Intelligence"),
        High(OblivionMobileBlockKind.PlayerClass, 9, "Willpower", "Willpower"),
        High(OblivionMobileBlockKind.PlayerClass, 10, "Agility", "Agility"),
        High(OblivionMobileBlockKind.PlayerClass, 11, "Endurance", "Endurance"),
        High(OblivionMobileBlockKind.PlayerClass, 12, "Personality", "Personality"),
        High(OblivionMobileBlockKind.PlayerClass, 13, "AttackRange", "Attack Range"),
        Medium(OblivionMobileBlockKind.PlayerClass, 14, "DetectionRange", "Detection Range"),

        High(OblivionMobileBlockKind.Pickup, 0, "Slot", "Slot"),
        NotRead(OblivionMobileBlockKind.Pickup, 1, "Key1", "Key 1"),
        High(OblivionMobileBlockKind.Pickup, 2, "Gold", "Gold"),
        High(OblivionMobileBlockKind.Pickup, 3, "Weapon", "Weapon"),
        High(OblivionMobileBlockKind.Pickup, 4, "Armor", "Armor"),
        High(OblivionMobileBlockKind.Pickup, 5, "Potion", "Potion"),
        NotRead(OblivionMobileBlockKind.Pickup, 6, "Key6", "Key 6"),

        High(OblivionMobileBlockKind.Spell, 0, "Slot", "Slot"),
        High(OblivionMobileBlockKind.Spell, 1, "Name", "Name"),
        High(OblivionMobileBlockKind.Spell, 2, "Effect", "Effect"),
        High(OblivionMobileBlockKind.Spell, 3, "NoviceMagnitude", "Novice Magnitude"),
        High(OblivionMobileBlockKind.Spell, 4, "JourneymanMagnitude", "Journeyman Magnitude"),
        High(OblivionMobileBlockKind.Spell, 5, "MasterMagnitude", "Master Magnitude"),
        High(OblivionMobileBlockKind.Spell, 6, "Duration", "Duration"),
        High(OblivionMobileBlockKind.Spell, 7, "TargetHelpText", "Target (Help Text)"),
        High(OblivionMobileBlockKind.Spell, 8, "NoviceLevelHelpText", "Novice Level (Help Text)"),
        High(OblivionMobileBlockKind.Spell, 9, "JourneymanLevel", "Journeyman Level"),
        High(OblivionMobileBlockKind.Spell, 10, "MasterLevel", "Master Level"),
        High(OblivionMobileBlockKind.Spell, 11, "NoviceCost", "Novice Cost"),
        High(OblivionMobileBlockKind.Spell, 12, "JourneymanCost", "Journeyman Cost"),
        High(OblivionMobileBlockKind.Spell, 13, "MasterCost", "Master Cost"),
        High(OblivionMobileBlockKind.Spell, 14, "Range", "Range"),

        High(OblivionMobileBlockKind.LevelGenerator, 0, "Slot", "Slot"),
        High(OblivionMobileBlockKind.LevelGenerator, 1, "Rows", "Rows"),
        High(OblivionMobileBlockKind.LevelGenerator, 2, "Columns", "Columns"),
        High(OblivionMobileBlockKind.LevelGenerator, 3, "WallTile", "Wall Tile"),
        High(OblivionMobileBlockKind.LevelGenerator, 4, "FloorTile", "Floor Tile"),
        Medium(OblivionMobileBlockKind.LevelGenerator, 5, "EdgeTileNEWallOnS1", "Edge Tile NE (wall on s - 1)"),
        Medium(OblivionMobileBlockKind.LevelGenerator, 6, "EdgeTileSWWallOnS1", "Edge Tile SW (wall on s + 1)"),
        Medium(OblivionMobileBlockKind.LevelGenerator, 7, "EdgeTileSEWallOnF1", "Edge Tile SE (wall on f + 1)"),
        Medium(OblivionMobileBlockKind.LevelGenerator, 8, "EdgeTileNWWallOnF1", "Edge Tile NW (wall on f - 1)"),
        Medium(OblivionMobileBlockKind.LevelGenerator, 9, "CornerTileNWallsOnS1AndF1",
            "Corner Tile N (walls on s - 1 and f - 1)"),
        Medium(OblivionMobileBlockKind.LevelGenerator, 10, "CornerTileEWallsOnS1AndF1",
            "Corner Tile E (walls on s - 1 and f + 1)"),
        Medium(OblivionMobileBlockKind.LevelGenerator, 11, "CornerTileWWallsOnS1AndF1",
            "Corner Tile W (walls on s + 1 and f - 1)"),
        Medium(OblivionMobileBlockKind.LevelGenerator, 12, "CornerTileSWallsOnS1AndF1",
            "Corner Tile S (walls on s + 1 and f + 1)"),
        High(OblivionMobileBlockKind.LevelGenerator, 13, "EntranceAndExitTile", "Entrance and Exit Tile"),
        High(OblivionMobileBlockKind.LevelGenerator, 14, "CorridorWidth", "Corridor Width"),
        High(OblivionMobileBlockKind.LevelGenerator, 15, "BranchLimit", "Branch Limit"),
        High(OblivionMobileBlockKind.LevelGenerator, 16, "BranchChance1InN", "Branch Chance (1 in N)"),
        High(OblivionMobileBlockKind.LevelGenerator, 17, "SpawnTemplate", "Spawn Template"),
        High(OblivionMobileBlockKind.LevelGenerator, 18, "SpawnCoordinateLimit", "Spawn Coordinate Limit"),
        High(OblivionMobileBlockKind.LevelGenerator, 19, "SpawnChance1InN", "Spawn Chance (1 in N)"),
        High(OblivionMobileBlockKind.LevelGenerator, 20, "ScriptPickupList", "Script Pickup List"),

        High(OblivionMobileBlockKind.LootDrop, 0, "Slot", "Slot"),
        High(OblivionMobileBlockKind.LootDrop, 1, "Pickup", "Pickup"),
        High(OblivionMobileBlockKind.LootDrop, 2, "RollDivisor", "Roll Divisor"),
        High(OblivionMobileBlockKind.LootDrop, 3, "Stock", "Stock")
    ];

    private static readonly Dictionary<(OblivionMobileBlockKind Kind, byte Key), OblivionMobileBlockKey> ByKey =
        Table.ToDictionary(static row => (row.Kind, row.Key));

    /// <summary>
    ///     Every key of the nine keyed kinds, kind then key: 115 rows (91 high, 11 medium, 13 read by no build). The kind 9
    ///     keys 5 to 12 are medium for their compass words only; the wall-side rule of each is high.
    /// </summary>
    public static IReadOnlyList<OblivionMobileBlockKey> Keys => Table;

    /// <summary>The audited key of a kind, or null when the audit lists none (kind 7, or a key past the kind's keys).</summary>
    /// <param name="kind">The block kind.</param>
    /// <param name="key">The key byte.</param>
    /// <returns>The key, or null.</returns>
    public static OblivionMobileBlockKey? Find(OblivionMobileBlockKind kind, byte key)
    {
        return ByKey.GetValueOrDefault((kind, key));
    }

    /// <summary>The field key of a kind's key, or <c>KeyN</c> when the audit lists none.</summary>
    /// <param name="kind">The block kind.</param>
    /// <param name="key">The key byte.</param>
    /// <returns>The field key.</returns>
    public static string FieldKey(OblivionMobileBlockKind kind, byte key)
    {
        return Find(kind, key)?.FieldKey ?? string.Create(CultureInfo.InvariantCulture, $"Key{key}");
    }

    /// <summary>The kind's name for people, with spaces; a value outside the enum prints as its number.</summary>
    /// <param name="kind">The block kind.</param>
    /// <returns>The display name.</returns>
    public static string DisplayName(OblivionMobileBlockKind kind)
    {
        return kind switch
        {
            OblivionMobileBlockKind.ActorTemplate => "Actor Template",
            OblivionMobileBlockKind.Armor => "Armor",
            OblivionMobileBlockKind.Potion => "Potion",
            OblivionMobileBlockKind.Weapon => "Weapon",
            OblivionMobileBlockKind.PlayerClass => "Player Class",
            OblivionMobileBlockKind.Pickup => "Pickup",
            OblivionMobileBlockKind.ShopStock => "Shop Stock",
            OblivionMobileBlockKind.Spell => "Spell",
            OblivionMobileBlockKind.LevelGenerator => "Level Generator",
            OblivionMobileBlockKind.LootDrop => "Loot Drop",
            _ => ((int)kind).ToString(CultureInfo.InvariantCulture)
        };
    }

    /// <summary>
    ///     Rows of the game's table of a keyed kind (a row at or past it, or a negative one, makes the game's loader
    ///     throw); 0 for kind 7, which has no rows, and for a value outside the enum.
    /// </summary>
    /// <param name="kind">The block kind.</param>
    /// <returns>The row count.</returns>
    public static int TableRows(OblivionMobileBlockKind kind)
    {
        return kind switch
        {
            OblivionMobileBlockKind.ActorTemplate => 25,
            OblivionMobileBlockKind.Armor => 42,
            OblivionMobileBlockKind.Potion => 11,
            OblivionMobileBlockKind.Weapon => 37,
            OblivionMobileBlockKind.PlayerClass => 9,
            OblivionMobileBlockKind.Pickup => 25,
            OblivionMobileBlockKind.Spell => 10,
            OblivionMobileBlockKind.LevelGenerator => 10,
            OblivionMobileBlockKind.LootDrop => 30,
            _ => 0
        };
    }

    private static OblivionMobileBlockKey High(OblivionMobileBlockKind kind, byte key, string fieldKey, string label)
    {
        return new OblivionMobileBlockKey(kind, key, fieldKey, label, OblivionMobileKeyConfidence.High);
    }

    private static OblivionMobileBlockKey Medium(OblivionMobileBlockKind kind, byte key, string fieldKey, string label)
    {
        return new OblivionMobileBlockKey(kind, key, fieldKey, label, OblivionMobileKeyConfidence.Medium);
    }

    private static OblivionMobileBlockKey NotRead(OblivionMobileBlockKind kind, byte key, string fieldKey, string label)
    {
        return new OblivionMobileBlockKey(kind, key, fieldKey, label, OblivionMobileKeyConfidence.NotRead);
    }
}
