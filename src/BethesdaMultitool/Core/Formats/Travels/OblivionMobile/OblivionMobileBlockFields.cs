using System.Globalization;
using System.Runtime.CompilerServices;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

/// <summary>One named field of a definition block as BethesdaMultitool shows it.</summary>
/// <param name="Name">The field key: an audited label in PascalCase (<see cref="OblivionMobileBlockSchema" />) or a field of this class.</param>
/// <param name="Value">An int when the value needs no gloss, else a string; never null.</param>
/// <param name="LangId">The lang id a text reference holds, for the listing's lang form; null otherwise.</param>
/// <param name="IsGameText">True for text the block stores itself (a sprite set, an inline name), quoted by the listing.</param>
internal sealed record OblivionMobileBlockField(string Name, object Value, ushort? LangId = null, bool IsGameText = false);

/// <summary>
///     The fields of one Oblivion mobile definition block (J2ME, BIG-endian data, decoded by
///     <see cref="OblivionMobileScript" />), named by the audited labels in PascalCase and glossed with what the readings of
///     the game state (docs/formats/reference/travels-mobile.md, "Oblivion mobile: definition blocks"). Nothing is decoded
///     here: every value is the reader's. The OMSC and block records and the script listing show these fields.
///     <para>
///         Rules kept here (Read in the audit of the game's block readers unless said otherwise): a block replaces its whole
///         row and the LAST key 0, read signed, selects the row; a key the block does not name is 0; a keyed block without
///         key 0 is copied over row 0; kind 9 key 20 entries join ONE list per script; kind 7 holds (category, item) byte
///         pairs. A value with no gloss is an int; every number is written with the invariant culture.
///     </para>
/// </summary>
internal static class OblivionMobileBlockFields
{
    /// <summary>The note after the value of a key that no build of the game reads.</summary>
    public const string NotReadNote = "not read by any build";

    /// <summary>Entries of the game's one kind-9 key-20 list per script.</summary>
    public const int ScriptPickupCapacity = 10;

    /// <summary>Rows of the game's kind-6 (pickup) table.</summary>
    public const int PickupRows = 25;

    /// <summary>The field that holds the kind-9 key-20 entries (a level generator record and the OMSC record).</summary>
    public const string ScriptPickupListField = "ScriptPickupList";

    /// <summary>The field of a block whose string the game cannot load (128 bytes or more).</summary>
    public const string StringLoadErrorField = "StringLoadError";

    /// <summary>The field of a kind-7 block with more data bytes than the game's list holds.</summary>
    public const string ShopStockLoadErrorField = "ShopStockLoadError";

    /// <summary>The field of a second or later kind-7 block of one script.</summary>
    public const string ReplacesShopListField = "ReplacesShopList";

    private const string LoadErrorField = "LoadError";
    private const string RewrittenByField = "RewrittenBy";
    private const string RepeatedKeysField = "RepeatedKeys";
    private const string AuditConfidenceField = "AuditConfidence";
    private const string UseField = "Use";
    private const string CharacterSheetNameField = "CharacterSheetName";
    private const string GivesField = "Gives";
    private const string RanksField = "Ranks";
    private const string PairCountField = "PairCount";
    private const string CategoryItemField = "CategoryItem";
    private const string ReachedField = "Reached";

    /// <summary>The lang id whose text a potion name is compared with (Vicar Herb in the English build).</summary>
    private const int UsedAtOnceLangId = 158;

    /// <summary>The first lang id of the skill names: a class skill entry n names lang 523 + n.</summary>
    private const int SkillLangBase = 523;

    /// <summary>The first lang id of the character sheet names: class row r names lang 8 + r.</summary>
    private const int CharacterSheetLangBase = 8;

    /// <summary>Spell key 1 of the Lightning Storm branch of effect 3 (text 0xF0B2).</summary>
    private const int AreaDamageLangId = 0xB2;

    /// <summary>Spell key 1 of the Restore Health branch of effect 3 (text 0xF0B3).</summary>
    private const int HealLangId = 0xB3;

    private const string NoRowText = "0 (the block names no row; the game copies it over row 0)";

    private const string CombatStyleTwoText =
        "2 (casts at each attack; when its timer has run out it vanishes at an attack, and once the timer has fallen 1000 "
        + "further it reappears, at a later attack, at a random open spot within 499 world units of the player on each "
        + "axis; a successful reappearance restarts the timer at 2000 to 3999)";

    private const string NeverExpiresTail =
        ", so it never expires on its own: the bonuses end when a self spell of the drinker expires, when a save is "
        + "loaded, or are overwritten by the next timed potion; the raised maximum magicka is never lowered by an expiry";

    private const string SpellDurationNote =
        "the caster's spell timer for effects 0, 1 and 5; the poison duration given to each enemy within Range for "
        + "effects 2 and 4; not read for effects 3 and 6";

    private const string RanksText =
        "the caster's level picks one rank: Master from key 10, Journeyman from key 9, else Novice; a player cast below "
        + "that rank's cost is refused";

    private const string ClassDetectionZeroText =
        "0 (the game cannot tell it from an absent key; at the player's first spawn the game replaces a detection range "
        + "of 0 by its default of 300)";

    private const string GeneratorListTail =
        "of the script's one list, which every GENLEVEL of the script places from its start (the list: the script "
        + "record's ScriptPickupList)";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>One block index per parsed script, dropped with the script.</summary>
    private static readonly ConditionalWeakTable<OblivionMobileScript, ScriptIndex> Indexes = new();

    private static readonly string[] ArmorTypes = ["Light", "Medium", "Heavy"];

    private static readonly string[] BodySlots = ["Arms", "Body", "Feet", "Hands", "Legs", "Shield", "Neck", "Finger"];

    private static readonly string[] WeaponTypes = ["Axe", "Blunt", "Long Blade", "Short Blade", "Bow"];

    private static readonly string[] SpellTargets = ["Enemy", "Self", "None", "Projectile", "AOE"];

    private static readonly string[] ShopCategories = ["weapon", "armor", "potion"];

    private static readonly OblivionMobileBlockKind[] ShopTables =
        [OblivionMobileBlockKind.Weapon, OblivionMobileBlockKind.Armor, OblivionMobileBlockKind.Potion];

    /// <summary>The kind-6 keys the game tries before armor (key 4): gold.</summary>
    private static readonly byte[] BeforeArmor = [2];

    /// <summary>The kind-6 keys the game tries before a weapon (key 3): gold, armor.</summary>
    private static readonly byte[] BeforeWeapon = [2, 4];

    /// <summary>The kind-6 keys the game tries before a potion (key 5): gold, armor, weapon.</summary>
    private static readonly byte[] BeforePotion = [2, 4, 3];

    /// <summary>A kind-6 row's item keys after gold (key 2), in the order the game tries them.</summary>
    private static readonly (byte Key, OblivionMobileBlockKind Kind, string Word)[] PickupItems =
    [
        (4, OblivionMobileBlockKind.Armor, "armor"),
        (3, OblivionMobileBlockKind.Weapon, "weapon"),
        (5, OblivionMobileBlockKind.Potion, "potion")
    ];

    /// <summary>
    ///     The row a keyed block fills: its LAST key-0 field's byte read signed; 0 for a keyed block with no key 0 (the
    ///     game copies it over row 0); null for kind 7, which has no rows.
    /// </summary>
    /// <param name="block">The block.</param>
    /// <returns>The row, or null for kind 7.</returns>
    public static int? SelectedRow(OblivionMobileScriptBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (block.Kind == OblivionMobileBlockKind.ShopStock)
        {
            return null;
        }

        var key0 = block.Fields.LastOrDefault(static field => field.Key == 0);
        return key0 is null ? 0 : (sbyte)(key0.Value & 0xFF);
    }

    /// <summary>Whether a keyed block names key 0 (never true for kind 7).</summary>
    /// <param name="block">The block.</param>
    /// <returns>True when it does.</returns>
    public static bool HasKeyZero(OblivionMobileScriptBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        return block.Kind != OblivionMobileBlockKind.ShopStock && block.Fields.Any(static field => field.Key == 0);
    }

    /// <summary>
    ///     The block's fields after the four common ones (Script, Offset, Length, Kind), in this order: LoadError,
    ///     StringLoadError or ShopStockLoadError, RewrittenBy or ReplacesShopList, RepeatedKeys, one field per key the block
    ///     names in ascending key order (a list key once), the derived fields of its kind, AuditConfidence. Never throws for
    ///     a parsed block.
    /// </summary>
    /// <param name="block">The block, one of <paramref name="script" />'s.</param>
    /// <param name="script">The script that holds it (later blocks, other rows, the level list).</param>
    /// <param name="context">The text lookup, startup.scr and its templates, as the listing resolves them.</param>
    /// <returns>The fields.</returns>
    public static IReadOnlyList<OblivionMobileBlockField> Describe(OblivionMobileScriptBlock block,
        OblivionMobileScript script, OblivionMobileListingContext context)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(context);
        return block.Kind == OblivionMobileBlockKind.ShopStock
            ? DescribeShopStock(block, script, context)
            : DescribeKeyed(block, script, context);
    }

    /// <summary>Every kind-9 key-20 entry of the script, in block and file order, zeros included.</summary>
    /// <param name="script">The script.</param>
    /// <returns>The entries.</returns>
    public static IReadOnlyList<int> ScriptPickupEntries(OblivionMobileScript script)
    {
        ArgumentNullException.ThrowIfNull(script);
        var entries = new List<int>();
        foreach (var block in script.Blocks)
        {
            if (block.Kind == OblivionMobileBlockKind.LevelGenerator)
            {
                entries.AddRange(ListEntries(block, 20));
            }
        }

        return entries;
    }

    /// <summary>
    ///     The OMSC <c>ScriptPickupList</c> text: every entry of the script's one list as a pickup reference, or null when
    ///     the script has no entry.
    /// </summary>
    /// <param name="script">The script.</param>
    /// <param name="context">The text lookup and startup.scr.</param>
    /// <returns>The text, or null.</returns>
    public static string? ScriptPickupListText(OblivionMobileScript script, OblivionMobileListingContext context)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(context);
        var entries = ScriptPickupEntries(script);
        if (entries.Count == 0)
        {
            return null;
        }

        var parts = new List<string>(entries.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            var text = entries[i] == 0 ? "0 (stops the pickups)" : PickupReference(script, entries[i], context);
            if (i >= ScriptPickupCapacity)
            {
                text = text[..^1] + "; past the game's 10-entry list: the game's script loader fails on this entry)";
            }

            parts.Add(text);
        }

        return string.Join(", ", parts);
    }

    /// <summary>The Gives text of the script's last kind-6 block of a row, or null without one.</summary>
    /// <param name="script">The script.</param>
    /// <param name="row">The pickup row.</param>
    /// <param name="context">The text lookup and startup.scr.</param>
    /// <returns>The text, or null.</returns>
    public static string? PickupGives(OblivionMobileScript script, int row, OblivionMobileListingContext context)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(context);
        return LastBlock(script, OblivionMobileBlockKind.Pickup, row) is { } block ? Gives(block, context) : null;
    }

    private static List<OblivionMobileBlockField> DescribeShopStock(OblivionMobileScriptBlock block,
        OblivionMobileScript script, OblivionMobileListingContext context)
    {
        var fields = new List<OblivionMobileBlockField>();
        var count = block.Fields.Count;
        if (count > OblivionMobileScript.ShopStockDataCapacity)
        {
            fields.Add(new OblivionMobileBlockField(ShopStockLoadErrorField, string.Create(Invariant,
                $"the block holds {count} data bytes; the game's {OblivionMobileScript.RawListCapacity}-entry list keeps {OblivionMobileScript.ShopStockDataCapacity} and then writes a -1 terminator, which overruns it (the load fails: Inferred from the array size)")));
        }

        if (IndexOf(script).FirstShopStockOffset < block.Offset)
        {
            fields.Add(new OblivionMobileBlockField(ReplacesShopListField,
                "replaces this script's earlier shop list from its first entry (the game keeps only the last block's list)"));
        }

        var pairs = new List<string>();
        for (var i = 0; i + 1 < count; i += 2)
        {
            pairs.Add(PairText(block.Fields[i].Value, block.Fields[i + 1].Value, context));
        }

        fields.Add(new OblivionMobileBlockField(PairCountField, count / 2));
        fields.Add(new OblivionMobileBlockField(CategoryItemField, string.Join(", ", pairs)));
        return fields;
    }

    private static string PairText(int category, int item, OblivionMobileListingContext context)
    {
        if (category is >= 0 and <= 2)
        {
            var name = ItemName(ShopTables[category], item, context);
            return name is null
                ? string.Create(Invariant, $"({category} {ShopCategories[category]}, {item})")
                : string.Create(Invariant, $"({category} {ShopCategories[category]}, {item} {name})");
        }

        return category switch
        {
            3 => string.Create(Invariant, $"(3: the Buy page throws, {item})"),
            -1 => string.Create(Invariant, $"(-1: the Buy page stops reading here, {item})"),
            > 3 => string.Create(Invariant, $"({category}: the Buy page's walk misaligns from here, {item})"),
            _ => string.Create(Invariant, $"({category}, {item})")
        };
    }

    private static List<OblivionMobileBlockField> DescribeKeyed(OblivionMobileScriptBlock block,
        OblivionMobileScript script, OblivionMobileListingContext context)
    {
        var kind = block.Kind;
        var row = SelectedRow(block) ?? 0;
        var fields = new List<OblivionMobileBlockField>();

        var rows = OblivionMobileBlockSchema.TableRows(kind);
        if (row < 0 || row >= rows)
        {
            fields.Add(new OblivionMobileBlockField(LoadErrorField, string.Create(Invariant,
                $"row {row} is outside the {rows} rows of the {OblivionMobileBlockSchema.DisplayName(kind)} table: the game's loader throws here")));
        }

        var strings = StringErrors(block);
        if (strings.Count > 0)
        {
            fields.Add(new OblivionMobileBlockField(StringLoadErrorField, string.Join("; ", strings)));
        }

        if (IndexOf(script).NextInRow(block.Offset) is { } later)
        {
            fields.Add(new OblivionMobileBlockField(RewrittenByField, string.Create(Invariant,
                $"the block at {later} (it fills the same row; the game copies each block's whole row at its 0x1F)")));
        }

        if (RepeatedKeys(block) is { } repeated)
        {
            fields.Add(new OblivionMobileBlockField(RepeatedKeysField, repeated));
        }

        if (!HasKeyZero(block))
        {
            fields.Add(new OblivionMobileBlockField(OblivionMobileBlockSchema.FieldKey(kind, 0), NoRowText));
        }

        foreach (var key in block.Fields.Select(static field => field.Key).Distinct().Order())
        {
            fields.Add(KeyField(block, script, context, key));
        }

        AddDerived(fields, block, script, context, row);

        if (Confidence(block) is { } confidence)
        {
            fields.Add(new OblivionMobileBlockField(AuditConfidenceField, confidence));
        }

        return fields;
    }

    private static List<string> StringErrors(OblivionMobileScriptBlock block)
    {
        var errors = new List<string>();
        foreach (var field in block.Fields)
        {
            if (field.ValueKind is not (OblivionMobileValueKind.Text or OblivionMobileValueKind.InlineText)
                || field.Value <= OblivionMobileScript.MaximumBlockTextLength)
            {
                continue;
            }

            var label = OblivionMobileBlockSchema.Find(block.Kind, field.Key)?.Label
                        ?? string.Create(Invariant, $"Key {field.Key}");
            errors.Add(string.Create(Invariant,
                $"{label} (key {field.Key}) holds a string of {field.Value} bytes; the game reads its length as a signed byte, so its own load of this block fails here"));
        }

        return errors;
    }

    private static string? RepeatedKeys(OblivionMobileScriptBlock block)
    {
        var parts = new List<string>();
        foreach (var group in block.Fields
                     .Where(static field => !IsList(field))
                     .GroupBy(static field => field.Key)
                     .Where(static group => group.Count() > 1)
                     .OrderBy(static group => group.Key))
        {
            parts.Add(group.Key == 0
                ? string.Create(Invariant, $"key 0 ({group.Count()} times; the last value selects the row)")
                : string.Create(Invariant, $"key {group.Key} ({group.Count()} times; the last value counts)"));
        }

        return parts.Count == 0 ? null : string.Join("; ", parts);
    }

    private static bool IsList(OblivionMobileScriptField field)
    {
        return field.ValueKind is OblivionMobileValueKind.ListItem or OblivionMobileValueKind.SignedListItem;
    }

    private static OblivionMobileBlockField KeyField(OblivionMobileScriptBlock block, OblivionMobileScript script,
        OblivionMobileListingContext context, byte key)
    {
        var kind = block.Kind;
        var name = OblivionMobileBlockSchema.FieldKey(kind, key);
        var field = block.Fields.Last(candidate => candidate.Key == key);

        if (IsList(field))
        {
            return new OblivionMobileBlockField(name, ListText(block, script, context, key));
        }

        switch (field.ValueKind)
        {
            case OblivionMobileValueKind.LangId when field.LangId is { } id:
                return new OblivionMobileBlockField(name,
                    context.Text(id) ?? string.Create(Invariant, $"lang {id} (no text in force)"), id);
            case OblivionMobileValueKind.Text or OblivionMobileValueKind.InlineText:
                return new OblivionMobileBlockField(name, field.Text ?? string.Empty, null, true);
        }

        if (OblivionMobileBlockSchema.Find(kind, key)?.Confidence == OblivionMobileKeyConfidence.NotRead)
        {
            return new OblivionMobileBlockField(name, field.ValueKind == OblivionMobileValueKind.Flag
                ? "set (" + NotReadNote + ")"
                : string.Create(Invariant, $"{field.Value} ({NotReadNote})"));
        }

        // Key 0 is the row the engine fills: the byte read signed, whatever the kind's default (Read in the audit).
        var value = key == 0 ? (sbyte)(field.Value & 0xFF) : field.Value;
        var shown = kind switch
        {
            OblivionMobileBlockKind.ActorTemplate => TemplateValue(block, context, key, value),
            OblivionMobileBlockKind.Armor => ArmorValue(key, value),
            OblivionMobileBlockKind.Potion => PotionValue(block, key, value),
            OblivionMobileBlockKind.Weapon => WeaponValue(key, value),
            OblivionMobileBlockKind.PlayerClass => ClassValue(context, key, value),
            OblivionMobileBlockKind.Pickup => PickupValue(block, context, key, value),
            OblivionMobileBlockKind.Spell => SpellValue(block, key, value),
            OblivionMobileBlockKind.LevelGenerator => GeneratorValue(block, context, key, value),
            OblivionMobileBlockKind.LootDrop => LootValue(script, context, key, value),
            _ => value
        };
        return new OblivionMobileBlockField(name, shown);
    }

    private static string ListText(OblivionMobileScriptBlock block, OblivionMobileScript script,
        OblivionMobileListingContext context, byte key)
    {
        var entries = ListEntries(block, key);
        if (block.Kind == OblivionMobileBlockKind.LevelGenerator)
        {
            return GeneratorListText(block, script, entries);
        }

        var parts = new List<string>(entries.Count);
        foreach (var entry in entries)
        {
            parts.Add(key == 2 ? SkillText(entry, context) : SpellListText(entry, context));
        }

        return string.Join(", ", parts);
    }

    private static List<int> ListEntries(OblivionMobileScriptBlock block, byte key)
    {
        return [.. block.Fields.Where(field => field.Key == key && IsList(field)).Select(static field => field.Value)];
    }

    private static string SkillText(int entry, OblivionMobileListingContext context)
    {
        if (entry < 0)
        {
            return entry.ToString(Invariant);
        }

        var lang = SkillLangBase + entry;
        return context.Text(lang) is { } text
            ? Glossed(entry, text)
            : string.Create(Invariant, $"{entry} (lang {lang}: no text in force)");
    }

    private static string SpellListText(int entry, OblivionMobileListingContext context)
    {
        return ItemName(OblivionMobileBlockKind.Spell, entry, context) is { } name
            ? Glossed(entry, name)
            : entry.ToString(Invariant);
    }

    private static string GeneratorListText(OblivionMobileScriptBlock block, OblivionMobileScript script,
        List<int> entries)
    {
        var before = IndexOf(script).EntriesBefore(block.Offset);
        var first = before + 1;
        var last = before + entries.Count;
        var joined = string.Join(", ", entries.Select(static entry => entry.ToString(Invariant)));
        var text = entries.Count == 1
            ? string.Create(Invariant, $"appends {joined}: entry {first} ") + GeneratorListTail
            : string.Create(Invariant, $"appends {joined}: entries {first} to {last} ") + GeneratorListTail;
        return last > ScriptPickupCapacity
            ? text + "; past the game's 10-entry list: the game's script loader fails on entry 11"
            : text;
    }

    private static object TemplateValue(OblivionMobileScriptBlock block, OblivionMobileListingContext context, byte key,
        int value)
    {
        return key switch
        {
            3 or 4 or 5 or 6 or 8 or 9 => ShownTimesThree(value),
            7 => Glossed(value, "world units per second"),
            10 => ItemReference(OblivionMobileBlockKind.Weapon, value, context),
            11 => ItemReference(OblivionMobileBlockKind.Armor, value, context),
            14 => value == 0 ? "0 (300 in the game)" : Glossed(value, "world units"),
            15 => value == 0 ? "0 (200 in the game)" : Glossed(value, "world units"),
            17 => value > 2 ? Glossed(value, "above 2: SETLEVEL throws") : (object)value,
            18 => CombatStyleText(value),
            19 => TemplateSpell(block, context, value),
            20 => AttackIntervalText(value),
            _ => value
        };
    }

    private static object CombatStyleText(int value)
    {
        return value switch
        {
            0 => "0 (melee)",
            1 => "1 (casts every attack)",
            2 => CombatStyleTwoText,
            3 => "3 (casts once, then melee)",
            4 => "4 (bow)",
            _ => (object)value
        };
    }

    private static object TemplateSpell(OblivionMobileScriptBlock block, OblivionMobileListingContext context, int value)
    {
        var style = FieldValue(block, 18);
        var note = value != 0 && style is not (1 or 2 or 3)
            ? string.Create(Invariant, $"ignored: Combat Style is {style}")
            : null;
        return ItemReference(OblivionMobileBlockKind.Spell, value, context, note);
    }

    private static string AttackIntervalText(int value)
    {
        if (value == 0)
        {
            return "0 (1 s in the game)";
        }

        return value <= 32
            ? Glossed(value, "seconds between attacks")
            : Glossed(value, "x 1000 overflows the game's 16-bit field");
    }

    private static object ArmorValue(byte key, int value)
    {
        return key switch
        {
            2 => Gloss(value, ArmorTypes),
            3 => value is >= 0 and <= 7
                ? Glossed(value, BodySlots[value])
                : Glossed(value, "8 or more, or negative: the game throws at equip"),
            9 => PriceText(value),
            _ => value
        };
    }

    private static object WeaponValue(byte key, int value)
    {
        return key switch
        {
            2 => Gloss(value, WeaponTypes),
            7 => PriceText(value),
            _ => value
        };
    }

    private static object PotionValue(OblivionMobileScriptBlock block, byte key, int value)
    {
        var timed = FieldValue(block, 5) != 0;
        return key switch
        {
            2 => timed ? Glossed(value, "ignored: the potion is timed") : (object)value,
            3 => timed
                ? string.Create(Invariant, $"{value} (maximum magicka raised by {value} and refilled)")
                : Glossed(value, "magicka restored"),
            4 => "yes",
            5 => PotionDuration(value),
            6 or 7 or 8 or 10 or 11 => timed ? (object)value : Glossed(value, "ignored: the potion is instant"),
            13 => PriceText(value),
            _ => (object)value
        };
    }

    private static string PotionDuration(int value)
    {
        if (value == 0)
        {
            return "0 ms (not timed; the Help page shows no duration)";
        }

        var seconds = value / 1000;
        var stored = (short)value;
        if (stored <= 0)
        {
            return string.Create(Invariant,
                $"{value} ms (the Help page shows {seconds} seconds; the game keeps it in 16 bits as {stored}") + NeverExpiresTail + ")";
        }

        return value > short.MaxValue
            ? string.Create(Invariant, $"{value} ms (the Help page shows {seconds} seconds; the game keeps it in 16 bits as {stored})")
            : string.Create(Invariant, $"{value} ms (the Help page shows {seconds} seconds)");
    }

    private static object ClassValue(OblivionMobileListingContext context, byte key, int value)
    {
        return key switch
        {
            0 => value > 0 ? Glossed(value, "a selectable class: above 0") : Glossed(value, "not listed in the New Game menu"),
            4 => ItemReference(OblivionMobileBlockKind.Weapon, value, context),
            5 => ItemReference(OblivionMobileBlockKind.Armor, value, context),
            6 => Glossed(value, "world units per second"),
            7 or 8 or 9 or 10 or 11 or 12 => ShownTimesThree(value),
            13 => Glossed(value, "world units"),
            14 => value == 0 ? ClassDetectionZeroText : Glossed(value, "world units"),
            _ => value
        };
    }

    private static object PickupValue(OblivionMobileScriptBlock block, OblivionMobileListingContext context, byte key,
        int value)
    {
        return key switch
        {
            // An item key of 0 is skipped and the next one tried, so the weapon-row-0 rule does not apply here.
            3 or 4 or 5 when value == 0 => "0 (not set)",
            3 => ItemReference(OblivionMobileBlockKind.Weapon, value, context, NotGiven(block, value, BeforeWeapon)),
            4 => ItemReference(OblivionMobileBlockKind.Armor, value, context, NotGiven(block, value, BeforeArmor)),
            5 => ItemReference(OblivionMobileBlockKind.Potion, value, context, NotGiven(block, value, BeforePotion)),
            _ => value
        };
    }

    /// <summary>Why an item key of a pickup gives nothing: the first earlier key, in the game's order, that is set.</summary>
    private static string? NotGiven(OblivionMobileScriptBlock block, int value, byte[] earlier)
    {
        if (value == 0)
        {
            return null;
        }

        foreach (var key in earlier)
        {
            if (FieldValue(block, key) == 0)
            {
                continue;
            }

            return key switch
            {
                2 => "not given: Gold is set",
                4 => "not given: Armor is tested first",
                _ => "not given: Weapon is tested first"
            };
        }

        return null;
    }

    private static object SpellValue(OblivionMobileScriptBlock block, byte key, int value)
    {
        return key switch
        {
            2 => EffectText(block, value),
            3 or 4 or 5 => MagnitudeText(block, value),
            6 => value > short.MaxValue
                ? string.Create(Invariant, $"{value} ms (the game keeps it in 16 bits as {(short)value}; {SpellDurationNote})")
                : string.Create(Invariant, $"{value} ms ({SpellDurationNote})"),
            7 => value is >= 0 and <= 4
                ? string.Create(Invariant, $"{value} ({SpellTargets[value]}; Help page only, no effect in the game)")
                : Glossed(value, "Help page only"),
            8 => Glossed(value, "Help page only; casting does not test it"),
            9 or 10 => value == 127 ? "127 (never)" : (object)value,
            14 => Glossed(value, "world units around the caster, for area effects"),
            _ => value
        };
    }

    private static object EffectText(OblivionMobileScriptBlock block, int effect)
    {
        return effect switch
        {
            0 => "0 (armor bonus)",
            1 => "1 (weapon damage bonus)",
            2 => "2 (summons a scamp, then poisons every enemy within Range as effect 4)",
            3 => KeyOneLang(block) switch
            {
                AreaDamageLangId => "3 (area damage: key 1 is text 0xF0B2)",
                HealLangId => "3 (heal: key 1 is text 0xF0B3)",
                _ => "3 (projectile)"
            },
            4 => "4 (area poison)",
            5 => "5 (dodge bonus)",
            6 => "6 (cures poison)",
            _ => (object)effect
        };
    }

    private static object MagnitudeText(OblivionMobileScriptBlock block, int value)
    {
        string? unit = FieldValue(block, 2) switch
        {
            0 => "armor rating points while the spell lasts",
            1 => "weapon damage points per hit while the spell lasts, on attacks made without a readied spell",
            2 or 4 => "poison damage per tick to every enemy within Range, and one hit at once",
            3 => KeyOneLang(block) switch
            {
                AreaDamageLangId => "damage per hit to every enemy within Range",
                HealLangId => "health restored; the sign is ignored",
                _ => "projectile damage, taken when it hits from the caster's readied spell at that moment, by the "
                     + "caster's level then; halved when the caster is not the player"
            },
            5 => "percent added to the caster's dodge factor of 100",
            6 => "not used by the effect",
            _ => null
        };
        return unit is null ? (object)value : Glossed(value, unit);
    }

    private static int KeyOneLang(OblivionMobileScriptBlock block)
    {
        return block.Fields.LastOrDefault(static field => field.Key == 1)?.LangId ?? -1;
    }

    private static object GeneratorValue(OblivionMobileScriptBlock block, OblivionMobileListingContext context, byte key,
        int value)
    {
        return key switch
        {
            1 or 2 => (sbyte)(value & 0xFF) >= 0 && value <= 127 ? (object)value : MapSizeText(block, value),
            >= 3 and <= 13 => value <= 127
                ? (object)value
                : string.Create(Invariant,
                    $"{value} (the game narrows it to a byte, {(sbyte)(value & 0xFF)}, and draws the frame with that id; a frame the set lacks makes the draw fail)"),
            14 => Glossed(value, "cells"),
            15 => value <= 1
                ? Glossed(value, "no branches")
                : string.Create(Invariant, $"{value} (at most {value - 1} branches)"),
            16 => value == 0 ? "0 (the game throws)" : string.Create(Invariant, $"{value} (1 in {value} per step)"),
            17 => SpawnTemplateText(value, context),
            18 => SpawnPointsText(value),
            19 => value == 0
                ? "0 (the game throws)"
                : string.Create(Invariant, $"{value} (1 in {value} per corridor step after the tenth, up to 25 spots)"),
            _ => value
        };
    }

    /// <summary>
    ///     The text of a map size the generator does not take as written (above 127); the caller keeps a plain size
    ///     as its number.
    /// </summary>
    private static string MapSizeText(OblivionMobileScriptBlock block, int value)
    {
        var narrowed = (sbyte)(value & 0xFF);
        var rows = (sbyte)(FieldValue(block, 1) & 0xFF);
        var columns = (sbyte)(FieldValue(block, 2) & 0xFF);
        var fails = narrowed < 0 && (rows < 0) != (columns < 0);
        var text = string.Create(Invariant, $"{value} (the generator uses its low byte as a signed byte, {narrowed}");
        return fails ? text + "; the game's generator fails on this size)" : text + ")";
    }

    private static string SpawnTemplateText(int value, OblivionMobileListingContext context)
    {
        if (context.Startup is null)
        {
            return Glossed(value, "no startup.scr in this install");
        }

        foreach (var template in context.Templates)
        {
            if (template.Row == value)
            {
                return string.Create(Invariant,
                    $"{value} ({template.SpriteSetText} in startup.scr; the live row, which SETLEVEL and SETATTR may change)");
            }
        }

        return Glossed(value, "no row in startup.scr");
    }

    private static string SpawnPointsText(int value)
    {
        if (value == 0)
        {
            return "0 (no spawn point used)";
        }

        var used = (value + 1) / 2;
        return used == 1
            ? Glossed(value, "at most 1 spawn point used")
            : string.Create(Invariant, $"{value} (at most {used} spawn points used)");
    }

    private static object LootValue(OblivionMobileScript script, OblivionMobileListingContext context, byte key,
        int value)
    {
        return key switch
        {
            1 => value switch
            {
                0 => "0 (ends the table)",
                >= 128 => string.Create(Invariant,
                    $"{value} (the drop list reads it back as {value - 256}: only 1 to 127 work)"),
                _ => PickupReference(script, value, context)
            },
            2 => value == 0
                ? "0 (the game divides by zero when it tests this row)"
                : string.Create(Invariant,
                    $"{value} (taken when the death's one random number is a multiple of {value} and its stock is above 0, unless an earlier row was taken)"),
            3 => Glossed(value, "drops left before the next script load"),
            _ => (object)value
        };
    }

    /// <summary>
    ///     A reference to a pickup row (kind 10 key 1, a kind 9 key 20 entry): a negative row, then a row of 25 or more,
    ///     then the script's own last block of that row, then the row it does not define.
    /// </summary>
    private static string PickupReference(OblivionMobileScript script, int row, OblivionMobileListingContext context)
    {
        if (row < 0)
        {
            return Glossed(row, "the game's row lookup returns nothing");
        }

        if (row >= PickupRows)
        {
            return string.Create(Invariant,
                $"{row} (outside the 25 pickup rows: the game returns loot row {row} (25 to 29) or nothing (30 and up))");
        }

        return LastBlock(script, OblivionMobileBlockKind.Pickup, row) is { } block
            ? Glossed(row, "gives " + Gives(block, context))
            : string.Create(Invariant,
                $"{row} (this script defines no pickup row {row}; a row an earlier script left may be in force)");
    }

    private static void AddDerived(List<OblivionMobileBlockField> fields, OblivionMobileScriptBlock block,
        OblivionMobileScript script, OblivionMobileListingContext context, int row)
    {
        switch (block.Kind)
        {
            case OblivionMobileBlockKind.Potion:
                fields.Add(new OblivionMobileBlockField(UseField, UseText(block, context)));
                break;
            case OblivionMobileBlockKind.PlayerClass:
                fields.Add(new OblivionMobileBlockField(CharacterSheetNameField, CharacterSheetText(row, context)));
                break;
            case OblivionMobileBlockKind.Pickup:
                fields.Add(new OblivionMobileBlockField(GivesField, Gives(block, context)));
                break;
            case OblivionMobileBlockKind.Spell:
                fields.Add(new OblivionMobileBlockField(RanksField, RanksText));
                break;
            case OblivionMobileBlockKind.LootDrop:
                fields.Add(new OblivionMobileBlockField(ReachedField, ReachedText(script, row)));
                break;
        }
    }

    private static string UseText(OblivionMobileScriptBlock block, OblivionMobileListingContext context)
    {
        var timed = FieldValue(block, 5) != 0;
        var text = timed ? "timed (key 5 set)" : "instant (key 5 not set)";
        var name = block.Fields.LastOrDefault(static field => field.Key == 1) switch
        {
            { LangId: { } id } => context.Text(id),
            { ValueKind: OblivionMobileValueKind.InlineText } inline => inline.Text,
            _ => null
        };
        var usedAtOnce = context.Text(UsedAtOnceLangId);
        if (name is null || usedAtOnce is null || !string.Equals(name, usedAtOnce, StringComparison.Ordinal))
        {
            return text;
        }

        return timed
            ? text + "; its name text equals lang 158's (the game tests that for an instant potion; for a timed one: Open)"
            : text + "; its name text equals lang 158's, so the game uses it at once with both restores (the game compares texts)";
    }

    private static string CharacterSheetText(int row, OblivionMobileListingContext context)
    {
        var lang = CharacterSheetLangBase + row;
        var text = lang >= 0 ? context.Text(lang) : null;
        return text is null
            ? string.Create(Invariant, $"lang {lang} (no text in force)")
            : string.Create(Invariant, $"{text} (lang {lang}: 8 + row {row})");
    }

    private static string Gives(OblivionMobileScriptBlock block, OblivionMobileListingContext context)
    {
        var gold = FieldValue(block, 2);
        if (gold != 0)
        {
            return gold.ToString(Invariant) + " " + (context.Text(OblivionMobileLevelStart.GoldLangId) ?? "Gold");
        }

        foreach (var (key, kind, word) in PickupItems)
        {
            var item = FieldValue(block, key);
            if (item == 0)
            {
                continue;
            }

            var name = ItemName(kind, item, context);
            return name is null
                ? string.Create(Invariant, $"{word} row {item}")
                : string.Create(Invariant, $"{word} row {item}, {name}");
        }

        return "nothing";
    }

    private static string ReachedText(OblivionMobileScript script, int slot)
    {
        if (slot <= 0)
        {
            return string.Create(Invariant, $"no: row {slot} is never tested");
        }

        for (var row = 1; row < slot; row++)
        {
            if (LastBlock(script, OblivionMobileBlockKind.LootDrop, row) is not { } earlier)
            {
                return string.Create(Invariant,
                    $"no: loot row {row} has no block in this script, so its Pickup is 0, which ends the table");
            }

            if (FieldValue(earlier, 1) == 0)
            {
                return string.Create(Invariant, $"no: loot row {row} has Pickup 0, which ends the table");
            }

            if (FieldValue(earlier, 2) == 0)
            {
                return string.Create(Invariant, $"no: loot row {row} has Roll Divisor 0, so the game divides by zero there");
            }
        }

        return "yes";
    }

    private static string? Confidence(OblivionMobileScriptBlock block)
    {
        var parts = new List<string>();
        var compass = false;
        foreach (var key in block.Fields.Select(static field => field.Key).Distinct().Order())
        {
            if (OblivionMobileBlockSchema.Find(block.Kind, key) is not { Confidence: OblivionMobileKeyConfidence.Medium } medium)
            {
                continue;
            }

            if (block.Kind == OblivionMobileBlockKind.LevelGenerator)
            {
                if (!compass)
                {
                    parts.Add("the compass words of keys 5 to 12: medium (the wall-side rule is high)");
                    compass = true;
                }

                continue;
            }

            var text = string.Create(Invariant, $"{medium.Label} (key {key}): medium");
            if (block.Kind == OblivionMobileBlockKind.ActorTemplate && key == 18 && FieldValue(block, 18) == 2)
            {
                text += "; the value 2 has since been read in all three builds";
            }

            parts.Add(text);
        }

        return parts.Count == 0 ? null : string.Join("; ", parts);
    }

    /// <summary>
    ///     A reference to a row of startup.scr's weapon, armor, potion or spell table: <c>0 (none)</c> (weapon row 0: the
    ///     game gives nothing), the row and its name, or the row alone as an int; <paramref name="note" /> joins the
    ///     parentheses.
    /// </summary>
    private static object ItemReference(OblivionMobileBlockKind table, int row, OblivionMobileListingContext context,
        string? note = null)
    {
        if (row == 0)
        {
            var none = table == OblivionMobileBlockKind.Weapon
                ? "none: the game gives nothing for weapon row 0"
                : "none";
            return Glossed(0, note is null ? none : none + "; " + note);
        }

        var name = ItemName(table, row, context);
        if (name is null)
        {
            return note is null ? (object)row : Glossed(row, note);
        }

        return Glossed(row, note is null ? name : name + "; " + note);
    }

    private static string? ItemName(OblivionMobileBlockKind table, int row, OblivionMobileListingContext context)
    {
        return context.Startup is { } startup
            ? OblivionMobileActorTemplates.ItemName(startup, table, row, context.StartupText)
            : null;
    }

    private static OblivionMobileScriptBlock? LastBlock(OblivionMobileScript script, OblivionMobileBlockKind kind, int row)
    {
        return IndexOf(script).Last(kind, row);
    }

    /// <summary>The script's block index, built once per parsed script and kept while the script lives.</summary>
    private static ScriptIndex IndexOf(OblivionMobileScript script)
    {
        return Indexes.GetValue(script, static parsed => new ScriptIndex(parsed));
    }

    /// <summary>
    ///     What a block's fields look up in the rest of its script, gathered in one pass over the blocks so that describing
    ///     every block of a script costs time in proportion to its blocks (a crafted 64 KB script holds about 13,000).
    /// </summary>
    private sealed class ScriptIndex
    {
        private readonly Dictionary<(OblivionMobileBlockKind Kind, int Row), OblivionMobileScriptBlock> _last = new();
        private readonly Dictionary<int, int> _nextInRow = new();
        private readonly Dictionary<int, int> _entriesBefore = new();

        public ScriptIndex(OblivionMobileScript script)
        {
            var entries = 0;
            foreach (var block in script.Blocks)
            {
                if (block.Kind == OblivionMobileBlockKind.ShopStock)
                {
                    FirstShopStockOffset ??= block.Offset;
                    continue;
                }

                var key = (block.Kind, SelectedRow(block) ?? 0);
                if (_last.TryGetValue(key, out var previous))
                {
                    _nextInRow[previous.Offset] = block.Offset;
                }

                _last[key] = block;
                if (block.Kind == OblivionMobileBlockKind.LevelGenerator)
                {
                    _entriesBefore[block.Offset] = entries;
                    entries += ListEntries(block, 20).Count;
                }
            }
        }

        /// <summary>The offset of the script's first kind-7 block, or null without one.</summary>
        public int? FirstShopStockOffset { get; private set; }

        /// <summary>The script's last block of a kind and row, or null.</summary>
        public OblivionMobileScriptBlock? Last(OblivionMobileBlockKind kind, int row)
        {
            return _last.GetValueOrDefault((kind, row));
        }

        /// <summary>The offset of the next block of the same kind and row as the block at an offset, or null.</summary>
        public int? NextInRow(int offset)
        {
            return _nextInRow.TryGetValue(offset, out var next) ? next : null;
        }

        /// <summary>The kind-9 key-20 entries of the script before the generator block at an offset.</summary>
        public int EntriesBefore(int offset)
        {
            return _entriesBefore.GetValueOrDefault(offset);
        }
    }

    private static int FieldValue(OblivionMobileScriptBlock block, byte key)
    {
        return block.Fields.LastOrDefault(field => field.Key == key)?.Value ?? 0;
    }

    private static string PriceText(int value)
    {
        return string.Create(Invariant, $"{value} gold (sells for {value >> 2})");
    }

    private static string ShownTimesThree(int value)
    {
        return string.Create(Invariant, $"{value} (shown as {value * 3})");
    }

    private static object Gloss(int value, string[] glosses)
    {
        return value >= 0 && value < glosses.Length ? Glossed(value, glosses[value]) : (object)value;
    }

    private static string Glossed(int value, string gloss)
    {
        return string.Create(Invariant, $"{value} ({gloss})");
    }
}
