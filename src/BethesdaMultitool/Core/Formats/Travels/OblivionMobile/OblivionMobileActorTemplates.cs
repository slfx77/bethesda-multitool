namespace BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

/// <summary>
///     One actor template of Oblivion mobile: a row of the kind-0 table of <c>startup.scr</c>, as the game holds it once
///     that script has loaded (docs/formats/reference/travels-mobile.md, "Oblivion mobile: actor templates").
/// </summary>
/// <param name="Row">The row, 0 to 24: the value of the LAST key-0 field of the row's last block.</param>
/// <param name="SpriteSet">
///     The <c>.cml</c> the game spawns the template with: entry <see cref="StringIndex" /> of the block string table, or
///     null when that table is empty.
/// </param>
/// <param name="StringIndex">
///     The index the row's key 1 holds: the position of the last key-1 string of the row's last block in the table, or 0
///     when that block names no key 1; null only when the table is empty.
/// </param>
/// <param name="SpriteSetFromKey1">False when the row's last block names no key 1 (the row then takes index 0).</param>
/// <param name="BlockOffset">The byte offset of the row's last block in <c>startup.scr</c>.</param>
/// <param name="Fields">That block's fields, in file order.</param>
internal sealed record OblivionMobileActorTemplate(
    byte Row,
    string? SpriteSet,
    int? StringIndex,
    bool SpriteSetFromKey1,
    int BlockOffset,
    IReadOnlyList<OblivionMobileScriptField> Fields)
{
    /// <summary>The sprite set, or "no string at index 0" when the table holds no string.</summary>
    public string SpriteSetText => SpriteSet ?? "no string at index 0";

    /// <summary>The value of a key: its last field's, 0 when the row does not name the key (a block replaces its row).</summary>
    /// <param name="key">The key.</param>
    /// <returns>The value.</returns>
    public int Value(byte key)
    {
        return Fields.LastOrDefault(field => field.Key == key)?.Value ?? 0;
    }

    /// <summary>Whether the row's block names a key.</summary>
    /// <param name="key">The key.</param>
    /// <returns>True when it does.</returns>
    public bool Names(byte key)
    {
        return Fields.Any(field => field.Key == key);
    }
}

/// <summary>One SPAWN instruction (opcode 15) of a script: the slot, the template and the optional name.</summary>
/// <param name="Script">The script's file name.</param>
/// <param name="Offset">The instruction's byte offset.</param>
/// <param name="Slot">The slot operand.</param>
/// <param name="Template">The template operand (a row of <see cref="OblivionMobileActorTemplates.Read" />).</param>
/// <param name="Name">The name operand: none, a lang id or inline text.</param>
internal sealed record OblivionMobileTemplateSpawn(
    string Script,
    int Offset,
    byte Slot,
    byte Template,
    OblivionMobileScriptOperand Name);

/// <summary>
///     Reads Oblivion mobile's actor templates from <c>startup.scr</c> and the SPAWN instructions that name them. The bytes
///     are BIG-endian, decoded by <see cref="OblivionMobileScript" />.
///     <para>
///         The rules (docs/formats/reference/travels-mobile.md, "Oblivion mobile: actor templates"). Read in the game's
///         block reader: a kind-0 block replaces its whole row, keys it does not name become 0, and the last key 0 of a
///         block selects the row; key 1 of a kind-0 block, and key 1 of a kind 1, 2, 4, 5 or 8 block when it is inline
///         text rather than a lang id, is stored at the next index of one block string table, the row keeping that
///         index; SPAWN takes the atlas as the table's entry at the row's key 1. Inferred from those: the atlas of a row
///         is <c>table[k]</c>, k being the position of the last key-1 string of the row's last block, or 0 when that
///         block names no key 1. Measured on the three builds: only <c>startup.scr</c> carries these kinds, and each
///         template's key 1 points to its own string.
///     </para>
/// </summary>
internal static class OblivionMobileActorTemplates
{
    /// <summary>The script whose kind-0 blocks are the templates in force during play.</summary>
    public const string StartupScript = "startup.scr";

    /// <summary>The SPAWN opcode.</summary>
    public const byte SpawnOpcode = 15;

    /// <summary>Rows of the template table: 0 to 24.</summary>
    public const int RowCount = 25;

    /// <summary>
    ///     The template keys a row names, with their audited names (key 0 is the row, key 1 the sprite set; keys 12 and 16
    ///     are not read): the field names of the OMAC records and the names the script listing gives SETATTR's keys.
    /// </summary>
    public static IReadOnlyList<(byte Key, string Name)> KeyNames { get; } =
    [
        (2, "Level"),
        (3, "Strength"),
        (4, "Intelligence"),
        (5, "Willpower"),
        (6, "Agility"),
        (7, "Speed"),
        (8, "Endurance"),
        (9, "Personality"),
        (10, "Weapon"),
        (11, "Armor"),
        (12, "Key12"),
        (13, "Team"),
        (14, "DetectionRange"),
        (15, "AttackRange"),
        (16, "Key16"),
        (17, "GrowthProfile"),
        (18, "CombatStyle"),
        (19, "Spell"),
        (20, "AttackInterval")
    ];

    /// <summary>The templates <paramref name="startup" /> defines, ascending by row, each its last block.</summary>
    /// <param name="startup">The parsed <c>startup.scr</c>.</param>
    /// <returns>The templates.</returns>
    public static IReadOnlyList<OblivionMobileActorTemplate> Read(OblivionMobileScript startup)
    {
        ArgumentNullException.ThrowIfNull(startup);

        var table = new List<string>();
        var rows = new SortedDictionary<byte, (OblivionMobileScriptBlock Block, int LastKey1)>();
        foreach (var block in startup.Blocks)
        {
            var lastKey1 = -1;
            foreach (var field in block.Fields)
            {
                if (IsBlockString(block.Kind, field))
                {
                    if (block.Kind == OblivionMobileBlockKind.ActorTemplate)
                    {
                        lastKey1 = table.Count;
                    }

                    table.Add(field.Text!);
                }
            }

            if (block.Kind != OblivionMobileBlockKind.ActorTemplate || RowOf(block) is not { } row || row >= RowCount)
            {
                continue;
            }

            rows[(byte)row] = (block, lastKey1);
        }

        var templates = new List<OblivionMobileActorTemplate>(rows.Count);
        foreach (var (row, (block, lastKey1)) in rows)
        {
            var fromKey1 = lastKey1 >= 0;
            var index = fromKey1 ? lastKey1 : 0;
            var spriteSet = index < table.Count ? table[index] : null;
            int? stringIndex = table.Count == 0 ? null : index;
            templates.Add(new OblivionMobileActorTemplate(row, spriteSet, stringIndex, fromKey1, block.Offset,
                block.Fields));
        }

        return templates;
    }

    /// <summary>Every SPAWN instruction of every chunk of <paramref name="scripts" />, in script and file order.</summary>
    /// <param name="scripts">The parsed scripts.</param>
    /// <returns>The spawns.</returns>
    public static IReadOnlyList<OblivionMobileTemplateSpawn> Spawns(IEnumerable<OblivionMobileScript> scripts)
    {
        ArgumentNullException.ThrowIfNull(scripts);

        var spawns = new List<OblivionMobileTemplateSpawn>();
        foreach (var script in scripts)
        {
            foreach (var chunk in script.Chunks)
            {
                foreach (var instruction in chunk.Instructions)
                {
                    if (instruction.Opcode != SpawnOpcode || instruction.Operands.Count < 3)
                    {
                        continue;
                    }

                    var operands = instruction.Operands;
                    spawns.Add(new OblivionMobileTemplateSpawn(script.Name, instruction.Offset, (byte)operands[1].Value,
                        (byte)operands[2].Value, operands[0]));
                }
            }
        }

        return spawns;
    }

    /// <summary>
    ///     The scripts other than <c>startup.scr</c> that carry a block string; loading one would overwrite the table from
    ///     index 0 (the counter restarts at every script load, Read). None in retail (Measured).
    /// </summary>
    /// <param name="scripts">The parsed scripts.</param>
    /// <returns>Their names, in the order given.</returns>
    public static IReadOnlyList<string> BlockStringWriters(IEnumerable<OblivionMobileScript> scripts)
    {
        ArgumentNullException.ThrowIfNull(scripts);

        var writers = new List<string>();
        foreach (var script in scripts)
        {
            if (string.Equals(script.Name, StartupScript, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (script.Blocks.Any(block => block.Fields.Any(field => IsBlockString(block.Kind, field))))
            {
                writers.Add(script.Name);
            }
        }

        return writers;
    }

    /// <summary>
    ///     The name of a row of one of <c>startup.scr</c>'s tables (weapon, armor, potion, spell): key 1 of the last block
    ///     of that kind whose row (<see cref="RowOf" />) it is, through <paramref name="text" /> when it is a lang id, or
    ///     its inline text; null when no block has the row or its key 1 is neither.
    /// </summary>
    /// <param name="startup">The parsed <c>startup.scr</c>.</param>
    /// <param name="kind">The table.</param>
    /// <param name="row">The row.</param>
    /// <param name="text">A lang id to its text, or null.</param>
    /// <returns>The name, or null.</returns>
    public static string? ItemName(
        OblivionMobileScript startup, OblivionMobileBlockKind kind, int row, Func<int, string?> text)
    {
        ArgumentNullException.ThrowIfNull(startup);
        ArgumentNullException.ThrowIfNull(text);

        var block = startup.Blocks.LastOrDefault(candidate => candidate.Kind == kind && RowOf(candidate) == row);
        var field = block?.Fields.LastOrDefault(static candidate => candidate.Key == 1);
        if (field is { ValueKind: OblivionMobileValueKind.LangId, LangId: { } id })
        {
            return text(id);
        }

        return field is { ValueKind: OblivionMobileValueKind.InlineText } ? field.Text : null;
    }

    /// <summary>The row a keyed block selects: its LAST key-0 field's value, or null without one (or for a raw list).</summary>
    /// <param name="block">The block.</param>
    /// <returns>The row, or null.</returns>
    public static int? RowOf(OblivionMobileScriptBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        return block.Kind == OblivionMobileBlockKind.RawByteList
            ? null
            : block.Fields.LastOrDefault(static field => field.Key == 0)?.Value;
    }

    /// <summary>Whether a field is stored in the block string table: a key-1 string of kind 0, or inline text of 1, 2, 4, 5, 8.</summary>
    private static bool IsBlockString(OblivionMobileBlockKind kind, OblivionMobileScriptField field)
    {
        if (field.Key != 1 || field.Text is null)
        {
            return false;
        }

        if (kind == OblivionMobileBlockKind.ActorTemplate)
        {
            return field.ValueKind == OblivionMobileValueKind.Text;
        }

        return field.ValueKind == OblivionMobileValueKind.InlineText
               && kind is OblivionMobileBlockKind.Armor
                   or OblivionMobileBlockKind.Potion
                   or OblivionMobileBlockKind.Weapon
                   or OblivionMobileBlockKind.PlayerClass
                   or OblivionMobileBlockKind.Spell;
    }
}
