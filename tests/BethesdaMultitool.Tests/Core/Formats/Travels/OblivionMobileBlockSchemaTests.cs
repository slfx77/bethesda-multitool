using System.Text;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using Xunit;
using BlockKind = BethesdaMultitool.Core.Formats.Travels.OblivionMobile.OblivionMobileBlockKind;
using Confidence = BethesdaMultitool.Core.Formats.Travels.OblivionMobile.OblivionMobileKeyConfidence;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The audited key table of <see cref="OblivionMobileBlockSchema" /> against an independent transcription of the
///     design's table (TestOutput/mobile-20261111/OM-BLOCKS/design/DESIGN.md section 2.1, itself checked row by row
///     against OBL-BLOCKS/RESULT.md section 2 by the design review), the PascalCase rule, the kind names and the table
///     sizes.
/// </summary>
public sealed class OblivionMobileBlockSchemaTests
{
    /// <summary>Every key of section 2.1: kind, key, field key, audited label, confidence.</summary>
    private static readonly (BlockKind Kind, byte Key, string FieldKey, string Label, Confidence Confidence)[] AuditedKeys =
    [
        (BlockKind.ActorTemplate, 0, "Slot", "Slot", Confidence.High),
        (BlockKind.ActorTemplate, 1, "SpriteSet", "Sprite Set", Confidence.High),
        (BlockKind.ActorTemplate, 2, "Level", "Level", Confidence.High),
        (BlockKind.ActorTemplate, 3, "Strength", "Strength", Confidence.High),
        (BlockKind.ActorTemplate, 4, "Intelligence", "Intelligence", Confidence.High),
        (BlockKind.ActorTemplate, 5, "Willpower", "Willpower", Confidence.High),
        (BlockKind.ActorTemplate, 6, "Agility", "Agility", Confidence.High),
        (BlockKind.ActorTemplate, 7, "Speed", "Speed", Confidence.High),
        (BlockKind.ActorTemplate, 8, "Endurance", "Endurance", Confidence.High),
        (BlockKind.ActorTemplate, 9, "Personality", "Personality", Confidence.High),
        (BlockKind.ActorTemplate, 10, "Weapon", "Weapon", Confidence.High),
        (BlockKind.ActorTemplate, 11, "Armor", "Armor", Confidence.High),
        (BlockKind.ActorTemplate, 12, "Key12", "Key 12", Confidence.NotRead),
        (BlockKind.ActorTemplate, 13, "Team", "Team", Confidence.High),
        (BlockKind.ActorTemplate, 14, "DetectionRange", "Detection Range", Confidence.High),
        (BlockKind.ActorTemplate, 15, "AttackRange", "Attack Range", Confidence.High),
        (BlockKind.ActorTemplate, 16, "Key16", "Key 16", Confidence.NotRead),
        (BlockKind.ActorTemplate, 17, "GrowthProfile", "Growth Profile", Confidence.High),
        (BlockKind.ActorTemplate, 18, "CombatStyle", "Combat Style", Confidence.Medium),
        (BlockKind.ActorTemplate, 19, "Spell", "Spell", Confidence.High),
        (BlockKind.ActorTemplate, 20, "AttackInterval", "Attack Interval", Confidence.High),
        (BlockKind.Armor, 0, "Row", "Row", Confidence.High),
        (BlockKind.Armor, 1, "Name", "Name", Confidence.High),
        (BlockKind.Armor, 2, "ArmorType", "Armor Type", Confidence.High),
        (BlockKind.Armor, 3, "BodySlot", "Body Slot", Confidence.High),
        (BlockKind.Armor, 4, "ArmorRating", "Armor Rating", Confidence.High),
        (BlockKind.Armor, 5, "Key5", "Key 5", Confidence.NotRead),
        (BlockKind.Armor, 6, "Key6", "Key 6", Confidence.NotRead),
        (BlockKind.Armor, 7, "Key7", "Key 7", Confidence.NotRead),
        (BlockKind.Armor, 8, "Key8", "Key 8", Confidence.NotRead),
        (BlockKind.Armor, 9, "Price", "Price", Confidence.High),
        (BlockKind.Potion, 0, "Slot", "Slot", Confidence.High),
        (BlockKind.Potion, 1, "Name", "Name", Confidence.High),
        (BlockKind.Potion, 2, "RestoreHealth", "Restore Health", Confidence.High),
        (BlockKind.Potion, 3, "Magicka", "Magicka", Confidence.High),
        (BlockKind.Potion, 4, "CuresPoison", "Cures Poison", Confidence.High),
        (BlockKind.Potion, 5, "Duration", "Duration", Confidence.High),
        (BlockKind.Potion, 6, "AttackBonus", "Attack Bonus", Confidence.High),
        (BlockKind.Potion, 7, "ArmorBonus", "Armor Bonus", Confidence.High),
        (BlockKind.Potion, 8, "DefenseBonus", "Defense Bonus", Confidence.High),
        (BlockKind.Potion, 9, "Key9", "Key 9", Confidence.NotRead),
        (BlockKind.Potion, 10, "DamageBonus", "Damage Bonus", Confidence.High),
        (BlockKind.Potion, 11, "StrengthBonus", "Strength Bonus", Confidence.Medium),
        (BlockKind.Potion, 12, "Key12", "Key 12", Confidence.NotRead),
        (BlockKind.Potion, 13, "Price", "Price", Confidence.High),
        (BlockKind.Weapon, 0, "Row", "Row", Confidence.High),
        (BlockKind.Weapon, 1, "Name", "Name", Confidence.High),
        (BlockKind.Weapon, 2, "WeaponType", "Weapon Type", Confidence.High),
        (BlockKind.Weapon, 3, "AttackRating", "Attack Rating", Confidence.High),
        (BlockKind.Weapon, 4, "Key4", "Key 4", Confidence.NotRead),
        (BlockKind.Weapon, 5, "Key5", "Key 5", Confidence.NotRead),
        (BlockKind.Weapon, 6, "Key6", "Key 6", Confidence.NotRead),
        (BlockKind.Weapon, 7, "Price", "Price", Confidence.High),
        (BlockKind.PlayerClass, 0, "Slot", "Slot", Confidence.High),
        (BlockKind.PlayerClass, 1, "Name", "Name", Confidence.High),
        (BlockKind.PlayerClass, 2, "Skills", "Skills", Confidence.High),
        (BlockKind.PlayerClass, 3, "Spells", "Spells", Confidence.High),
        (BlockKind.PlayerClass, 4, "StartingWeapon", "Starting Weapon", Confidence.High),
        (BlockKind.PlayerClass, 5, "StartingArmor", "Starting Armor", Confidence.High),
        (BlockKind.PlayerClass, 6, "Speed", "Speed", Confidence.High),
        (BlockKind.PlayerClass, 7, "Strength", "Strength", Confidence.High),
        (BlockKind.PlayerClass, 8, "Intelligence", "Intelligence", Confidence.High),
        (BlockKind.PlayerClass, 9, "Willpower", "Willpower", Confidence.High),
        (BlockKind.PlayerClass, 10, "Agility", "Agility", Confidence.High),
        (BlockKind.PlayerClass, 11, "Endurance", "Endurance", Confidence.High),
        (BlockKind.PlayerClass, 12, "Personality", "Personality", Confidence.High),
        (BlockKind.PlayerClass, 13, "AttackRange", "Attack Range", Confidence.High),
        (BlockKind.PlayerClass, 14, "DetectionRange", "Detection Range", Confidence.Medium),
        (BlockKind.Pickup, 0, "Slot", "Slot", Confidence.High),
        (BlockKind.Pickup, 1, "Key1", "Key 1", Confidence.NotRead),
        (BlockKind.Pickup, 2, "Gold", "Gold", Confidence.High),
        (BlockKind.Pickup, 3, "Weapon", "Weapon", Confidence.High),
        (BlockKind.Pickup, 4, "Armor", "Armor", Confidence.High),
        (BlockKind.Pickup, 5, "Potion", "Potion", Confidence.High),
        (BlockKind.Pickup, 6, "Key6", "Key 6", Confidence.NotRead),
        (BlockKind.Spell, 0, "Slot", "Slot", Confidence.High),
        (BlockKind.Spell, 1, "Name", "Name", Confidence.High),
        (BlockKind.Spell, 2, "Effect", "Effect", Confidence.High),
        (BlockKind.Spell, 3, "NoviceMagnitude", "Novice Magnitude", Confidence.High),
        (BlockKind.Spell, 4, "JourneymanMagnitude", "Journeyman Magnitude", Confidence.High),
        (BlockKind.Spell, 5, "MasterMagnitude", "Master Magnitude", Confidence.High),
        (BlockKind.Spell, 6, "Duration", "Duration", Confidence.High),
        (BlockKind.Spell, 7, "TargetHelpText", "Target (Help Text)", Confidence.High),
        (BlockKind.Spell, 8, "NoviceLevelHelpText", "Novice Level (Help Text)", Confidence.High),
        (BlockKind.Spell, 9, "JourneymanLevel", "Journeyman Level", Confidence.High),
        (BlockKind.Spell, 10, "MasterLevel", "Master Level", Confidence.High),
        (BlockKind.Spell, 11, "NoviceCost", "Novice Cost", Confidence.High),
        (BlockKind.Spell, 12, "JourneymanCost", "Journeyman Cost", Confidence.High),
        (BlockKind.Spell, 13, "MasterCost", "Master Cost", Confidence.High),
        (BlockKind.Spell, 14, "Range", "Range", Confidence.High),
        (BlockKind.LevelGenerator, 0, "Slot", "Slot", Confidence.High),
        (BlockKind.LevelGenerator, 1, "Rows", "Rows", Confidence.High),
        (BlockKind.LevelGenerator, 2, "Columns", "Columns", Confidence.High),
        (BlockKind.LevelGenerator, 3, "WallTile", "Wall Tile", Confidence.High),
        (BlockKind.LevelGenerator, 4, "FloorTile", "Floor Tile", Confidence.High),
        (BlockKind.LevelGenerator, 5, "EdgeTileNEWallOnS1", "Edge Tile NE (wall on s - 1)", Confidence.Medium),
        (BlockKind.LevelGenerator, 6, "EdgeTileSWWallOnS1", "Edge Tile SW (wall on s + 1)", Confidence.Medium),
        (BlockKind.LevelGenerator, 7, "EdgeTileSEWallOnF1", "Edge Tile SE (wall on f + 1)", Confidence.Medium),
        (BlockKind.LevelGenerator, 8, "EdgeTileNWWallOnF1", "Edge Tile NW (wall on f - 1)", Confidence.Medium),
        (BlockKind.LevelGenerator, 9, "CornerTileNWallsOnS1AndF1", "Corner Tile N (walls on s - 1 and f - 1)",
            Confidence.Medium),
        (BlockKind.LevelGenerator, 10, "CornerTileEWallsOnS1AndF1", "Corner Tile E (walls on s - 1 and f + 1)",
            Confidence.Medium),
        (BlockKind.LevelGenerator, 11, "CornerTileWWallsOnS1AndF1", "Corner Tile W (walls on s + 1 and f - 1)",
            Confidence.Medium),
        (BlockKind.LevelGenerator, 12, "CornerTileSWallsOnS1AndF1", "Corner Tile S (walls on s + 1 and f + 1)",
            Confidence.Medium),
        (BlockKind.LevelGenerator, 13, "EntranceAndExitTile", "Entrance and Exit Tile", Confidence.High),
        (BlockKind.LevelGenerator, 14, "CorridorWidth", "Corridor Width", Confidence.High),
        (BlockKind.LevelGenerator, 15, "BranchLimit", "Branch Limit", Confidence.High),
        (BlockKind.LevelGenerator, 16, "BranchChance1InN", "Branch Chance (1 in N)", Confidence.High),
        (BlockKind.LevelGenerator, 17, "SpawnTemplate", "Spawn Template", Confidence.High),
        (BlockKind.LevelGenerator, 18, "SpawnCoordinateLimit", "Spawn Coordinate Limit", Confidence.High),
        (BlockKind.LevelGenerator, 19, "SpawnChance1InN", "Spawn Chance (1 in N)", Confidence.High),
        (BlockKind.LevelGenerator, 20, "ScriptPickupList", "Script Pickup List", Confidence.High),
        (BlockKind.LootDrop, 0, "Slot", "Slot", Confidence.High),
        (BlockKind.LootDrop, 1, "Pickup", "Pickup", Confidence.High),
        (BlockKind.LootDrop, 2, "RollDivisor", "Roll Divisor", Confidence.High),
        (BlockKind.LootDrop, 3, "Stock", "Stock", Confidence.High)
    ];

    /// <summary>Keys per kind, in kind order 0, 1, 2, 4, 5, 6, 8, 9, 10 (kind 7 has none): 115 in all.</summary>
    private static readonly int[] KeysPerKind = [21, 10, 14, 8, 15, 7, 15, 21, 4];

    /// <summary>The 13 keys no build reads (RESULT.md line 33), as (kind, field key), in schema order.</summary>
    private static readonly (int Kind, string FieldKey)[] UnreadKeys =
    [
        (0, "Key12"), (0, "Key16"), (1, "Key5"), (1, "Key6"), (1, "Key7"), (1, "Key8"), (2, "Key9"), (2, "Key12"),
        (4, "Key4"), (4, "Key5"), (4, "Key6"), (6, "Key1"), (6, "Key6")
    ];

    /// <summary>The 11 medium keys, as (kind, key): kind 0 key 18, kind 2 key 11, kind 5 key 14, kind 9 keys 5 to 12.</summary>
    private static readonly (int Kind, int Key)[] MediumKeys =
    [
        (0, 18), (2, 11), (5, 14), (9, 5), (9, 6), (9, 7), (9, 8), (9, 9), (9, 10), (9, 11), (9, 12)
    ];

    /// <summary>The characters the PascalCase rule drops between words.</summary>
    private static readonly char[] LabelSeparators = [' ', '(', ')', '-', '+', ','];

    /// <summary>The field keys every block record carries or may carry (DESIGN.md section 2.2).</summary>
    private static readonly string[] CommonKeys =
    [
        "Script", "Offset", "Length", "Kind", "LoadError", "StringLoadError", "RewrittenBy", "RepeatedKeys",
        "AuditConfidence"
    ];

    /// <summary>The derived field keys of each of the nine record kinds (DESIGN.md section 2.2).</summary>
    private static readonly Dictionary<BlockKind, string[]> DerivedKeys = new()
    {
        [BlockKind.Armor] = [],
        [BlockKind.Potion] = ["Use"],
        [BlockKind.Weapon] = [],
        [BlockKind.PlayerClass] = ["CharacterSheetName"],
        [BlockKind.Pickup] = ["Gives"],
        [BlockKind.ShopStock] = ["PairCount", "CategoryItem", "ShopStockLoadError", "ReplacesShopList"],
        [BlockKind.Spell] = ["Ranks"],
        [BlockKind.LevelGenerator] = [],
        [BlockKind.LootDrop] = ["Reached"]
    };

    /// <summary>The enum's member values, ascending.</summary>
    private static readonly int[] KindNumbers = [0, 1, 2, 4, 5, 6, 7, 8, 9, 10];

    /// <summary>The audit's kind names as enum members.</summary>
    private static readonly string[] KindNames =
    [
        "ActorTemplate", "Armor", "Potion", "Weapon", "PlayerClass", "Pickup", "ShopStock", "Spell", "LevelGenerator",
        "LootDrop"
    ];

    /// <summary>The display names (DESIGN.md section 2 item 6).</summary>
    private static readonly string[] DisplayNames =
    [
        "Actor Template", "Armor", "Potion", "Weapon", "Player Class", "Pickup", "Shop Stock", "Spell",
        "Level Generator", "Loot Drop"
    ];

    /// <summary>The game's table rows per kind (RESULT.md line 317; kind 7 has no rows).</summary>
    private static readonly int[] TableRowCounts = [25, 42, 11, 37, 9, 25, 0, 10, 10, 30];

    /// <summary>
    ///     The schema holds exactly the 115 audited keys, each with its field key, its label verbatim and its confidence;
    ///     the per-kind counts, the 13 unread and the 11 medium keys are pinned apart; every field key is its label in
    ///     PascalCase by the rule worked here (words split on spaces, parentheses, signs and commas, each word's first
    ///     letter capitalized, joined). Near misses: a proposal label the audit replaced (Armor Weight, Chance (1 in N));
    ///     a field key with a space or a parenthesis; a missing or an extra key; a medium key held as high.
    /// </summary>
    [Fact]
    public void Schema_HoldsTheAuditedLabels()
    {
        var keys = OblivionMobileBlockSchema.Keys;

        Assert.Equal(115, keys.Count);
        Assert.Equal(AuditedKeys, keys.Select(static k => (k.Kind, k.Key, k.FieldKey, k.Label, k.Confidence)));
        Assert.Equal(KeysPerKind, keys.GroupBy(static k => k.Kind).Select(static g => g.Count()));
        Assert.Equal(
            UnreadKeys,
            keys.Where(static k => k.Confidence == Confidence.NotRead).Select(static k => ((int)k.Kind, k.FieldKey)));
        Assert.Equal(
            MediumKeys,
            keys.Where(static k => k.Confidence == Confidence.Medium).Select(static k => ((int)k.Kind, (int)k.Key)));
        Assert.All(keys, static k => Assert.Equal(PascalCase(k.Label), k.FieldKey));
    }

    /// <summary>
    ///     The schema agrees with what the tree already holds: each keyed kind's keys are 0 to
    ///     <see cref="OblivionMobileScriptBlock.SlotCount" /> - 1 of the reader; kind 0's keys 2 to 20 carry the names of
    ///     <see cref="OblivionMobileActorTemplates.KeyNames" /> (the OMAC fields and the listing's SETATTR names); the
    ///     template table's rows equal <see cref="OblivionMobileActorTemplates.RowCount" />. Near miss: an edit to one of
    ///     the two copies that the other does not follow.
    /// </summary>
    [Fact]
    public void Schema_AgreesWithTheReaderAndTheTemplates()
    {
        var keys = OblivionMobileBlockSchema.Keys;
        foreach (var kind in Enum.GetValues<BlockKind>().Where(static k => k != BlockKind.ShopStock))
        {
            Assert.Equal(
                Enumerable.Range(0, OblivionMobileScriptBlock.SlotCount(kind)),
                keys.Where(k => k.Kind == kind).Select(static k => (int)k.Key));
        }

        Assert.Equal(
            OblivionMobileActorTemplates.KeyNames,
            keys.Where(static k => k.Kind == BlockKind.ActorTemplate && k.Key >= 2).Select(static k => (k.Key, k.FieldKey)));
        Assert.Equal(OblivionMobileActorTemplates.RowCount, OblivionMobileBlockSchema.TableRows(BlockKind.ActorTemplate));
    }

    /// <summary>
    ///     Within each of the nine record kinds, the schema's field keys, the common keys and the kind's derived keys are
    ///     all different (Ordinal). Near miss: a derived key equal to a label key, which would overwrite a field.
    /// </summary>
    [Fact]
    public void FieldKeys_AreDistinctWithinEachRecord()
    {
        Assert.Equal(9, DerivedKeys.Count);
        var duplicates = new List<string>();
        foreach (var (kind, derived) in DerivedKeys)
        {
            var names = OblivionMobileBlockSchema.Keys
                .Where(k => k.Kind == kind)
                .Select(static k => k.FieldKey)
                .Concat(CommonKeys)
                .Concat(derived);
            duplicates.AddRange(names
                .GroupBy(static name => name, StringComparer.Ordinal)
                .Where(static group => group.Count() > 1)
                .Select(group => kind + ": " + group.Key));
        }

        Assert.Empty(duplicates);
    }

    /// <summary>
    ///     The enum members carry the audit's names at their kind bytes; each has its display name and its table rows.
    ///     Near misses: the old names TileAttribute, RawByteList, LevelParameters or LootEntry; "LootDrop" displayed
    ///     without its space; a row count off by one (the loader's bound is the table's row count).
    /// </summary>
    [Fact]
    public void DisplayNamesAndTableRows()
    {
        var kinds = Enum.GetValues<BlockKind>();

        Assert.Equal(KindNumbers, kinds.Select(static k => (int)k));
        Assert.Equal(KindNames, kinds.Select(static k => k.ToString()));
        Assert.Equal(DisplayNames, kinds.Select(OblivionMobileBlockSchema.DisplayName));
        Assert.Equal(TableRowCounts, kinds.Select(OblivionMobileBlockSchema.TableRows));
        Assert.Equal("3", OblivionMobileBlockSchema.DisplayName((BlockKind)3));
        Assert.Equal(0, OblivionMobileBlockSchema.TableRows((BlockKind)3));
    }

    /// <summary>
    ///     A key the audit lists gives its entry; a key it does not list is <c>KeyN</c> and has no entry; kind 7 has no
    ///     keys, only the two pair labels. Near miss: a fallback that prints "Key N" with a space.
    /// </summary>
    [Fact]
    public void Find_AndFieldKey_FallBackToKeyN()
    {
        Assert.Equal("Target (Help Text)", OblivionMobileBlockSchema.Find(BlockKind.Spell, 7)?.Label);
        Assert.Equal("Key5", OblivionMobileBlockSchema.FieldKey(BlockKind.Armor, 5));
        Assert.Equal("Key7", OblivionMobileBlockSchema.FieldKey(BlockKind.Pickup, 7));
        Assert.Null(OblivionMobileBlockSchema.Find(BlockKind.Pickup, 7));
        Assert.Null(OblivionMobileBlockSchema.Find(BlockKind.ShopStock, 0));
        Assert.Equal("Category", OblivionMobileBlockSchema.ShopCategoryLabel);
        Assert.Equal("Item", OblivionMobileBlockSchema.ShopItemLabel);
    }

    /// <summary>The PascalCase rule of DESIGN.md section 2 item 1, worked independently of the schema.</summary>
    private static string PascalCase(string label)
    {
        var builder = new StringBuilder();
        foreach (var word in label.Split(LabelSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            builder.Append(char.ToUpperInvariant(word[0])).Append(word, 1, word.Length - 1);
        }

        return builder.ToString();
    }
}
