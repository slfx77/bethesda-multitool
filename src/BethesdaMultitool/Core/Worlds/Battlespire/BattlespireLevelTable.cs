using System.Text;
using BethesdaMultitool.Core.Formats.Battlespire;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     One line of <c>GAMEDATA\LEVELS.TXT</c>, the level table GAME.EXE reads at startup (sub_69311, called from main at
///     0x105F1; <c>docs/formats/battlespire-bsi-lighting-20261008.md</c> section 3).
/// </summary>
/// <remarks>
///     <para>
///         BMT splits a line on runs of tabs. Retail lines hold twelve fields: the level file, a short code (Lv1 to Lv7,
///         Dm1 to Dm7, Cf1, Cf2), eight numbers and names, and a display name with spaces (The Weir Gate). Read from
///         GAME.EXE (lighting doc sections 6 and 10): column 3 is the fog's far distance (record +0x40), column 4 the flags
///         whose third letter C sets the fog start to 8 (record +0x13), column 6 the haze table number (haze.%03d, record
///         +0x21) and column 7 the level ambient (record +0x23). How GAME.EXE tokenizes a line, and whether it reads the
///         code and the name, was not traced: the viewer uses them as labels only.
///     </para>
///     <para>
///         Read for the frame clear (docs/formats/classic-frame-clears-20261022.md section 1): the level load compares the
///         haze word with 444 (0x26385) to choose the color it clears the 3D view to, and a column 5 name not starting with
///         'x' (record +0x14, 0x262DC) turns on the sky sheet drawn above the player (<see cref="SkySheet" />). GAME.EXE
///         reads level L's settings from line L (level 8 from line 7; 0x22F44..0x22F8C), so the two DMKK lines are two
///         levels that load one file, each with its own haze.
///     </para>
/// </remarks>
/// <param name="Line">The 1-based line number in LEVELS.TXT.</param>
/// <param name="Fields">The line's non-empty tab-separated fields, trimmed; at least the file and the code.</param>
internal sealed record BattlespireLevelRow(int Line, IReadOnlyList<string> Fields)
{
    /// <summary>Column 3: the fog's far distance.</summary>
    public const int FarColumn = 3;

    /// <summary>Column 4: the flags.</summary>
    public const int FlagsColumn = 4;

    /// <summary>Column 5: the sky sheet's texture name, or a name starting with 'x' for none.</summary>
    public const int SkyColumn = 5;

    /// <summary>Column 6: the haze table number.</summary>
    public const int HazeColumn = 6;

    /// <summary>Column 7: the level ambient.</summary>
    public const int AmbientColumn = 7;

    /// <summary>
    ///     Column 8, the first of the four columns between the ambient and the display name (<c>nodes.l1</c>, 1500,
    ///     4096, 80 on line 1): a GAMEDATA file name (NODES.L1) or <c>xxxx</c>. The parser sub_69311 stores columns 9
    ///     to 11 at record +0x34, +0x38 and +0x3C (docs/formats/battlespire-bsi-lighting-20261008.md section 6); what
    ///     reads column 8, 9 or 11 is not traced.
    /// </summary>
    public const int NodesColumn = 8;

    /// <summary>
    ///     Column 10: the size of the collision cells GAME.EXE tests the 3 x 3 around the player in (sub_3de15;
    ///     docs/formats/battlespire-game-exe-walk-20261010.md section 5).
    /// </summary>
    public const int CellSizeColumn = 10;

    /// <summary>Column 12: the display name.</summary>
    public const int NameColumn = 12;

    /// <summary>The level file the line names (column 1), as written (<c>l1.bs6</c>).</summary>
    public string FileName => Fields[0];

    /// <summary>The short code (column 2), such as <c>Lv1</c>.</summary>
    public string Code => Fields[1];

    /// <summary>The display name (column 12), or null when the line has none.</summary>
    public string? Name => Column(NameColumn);

    /// <summary>The upper-case stem of the level file, the level's identity.</summary>
    public string Stem => BattlespireWorldIds.Stem(FileName);

    /// <summary>The catalog label: the code and the name (<c>Lv1 The Weir Gate</c>), or the code alone.</summary>
    public string Label => Name is { Length: > 0 } name ? Code + " " + name : Code;

    /// <summary>
    ///     The haze table number as GAME.EXE keeps it, the word at record +0x21: column 6 read as C <c>atoi</c>
    ///     (<see cref="BattlespireLevelLight.ParseAmbientToken" />; that sub_69311 reads this token with <c>atoi</c>, as it
    ///     reads the 7th, is Assumed: every retail line writes exactly 444 or 555) and kept to 16 bits; 0 when the line has
    ///     no column 6.
    /// </summary>
    public int Haze => BattlespireLevelLight.ParseAmbientToken(Column(HazeColumn)) & 0xFFFF;

    /// <summary>
    ///     The sky sheet's texture name (column 5) when it turns the sheet on, a name not starting with 'x' (GAME.EXE's test
    ///     at 0x262DC); null for <c>xxxx</c> or a line with no column 5.
    /// </summary>
    public string? SkySheet => Column(SkyColumn) is { Length: > 0 } sky && sky[0] != 'x' ? sky : null;

    /// <summary>A field by its 1-based column, or null past the line's end.</summary>
    /// <param name="column">The 1-based column.</param>
    /// <returns>The field, or null.</returns>
    public string? Column(int column)
    {
        return column >= 1 && column <= Fields.Count ? Fields[column - 1] : null;
    }

    /// <summary>The settings GAME.EXE is known to read: <c>far 1336, flags NNF, haze 555, ambient 1024</c>.</summary>
    /// <returns>The settings the line holds, comma-separated; empty when it holds none.</returns>
    public string DescribeSettings()
    {
        var parts = new List<string>(4);
        Add(parts, "far", FarColumn);
        Add(parts, "flags", FlagsColumn);
        Add(parts, "haze", HazeColumn);
        Add(parts, "ambient", AmbientColumn);
        return string.Join(", ", parts);
    }

    private void Add(List<string> parts, string label, int column)
    {
        if (Column(column) is { } value)
        {
            parts.Add(label + " " + value);
        }
    }
}

/// <summary>
///     An install's <c>GAMEDATA\LEVELS.TXT</c> (<see cref="BattlespireLevelRow" />): its level lines in file order, or why
///     there are none. A line whose first field does not name a <c>.BS6</c> file, or that has fewer than two fields, is not
///     a level line and is skipped (retail has none).
/// </summary>
internal sealed class BattlespireLevelTable
{
    /// <summary>The table's file name.</summary>
    public const string FileName = "LEVELS.TXT";

    /// <summary>The largest table read: 64 KiB (Assumed; the retail file is 1,369 bytes).</summary>
    public const int MaximumBytes = 64 * 1024;

    private BattlespireLevelTable(IReadOnlyList<BattlespireLevelRow> rows, string? reason)
    {
        Rows = rows;
        Reason = reason;
    }

    /// <summary>The level lines, in file order.</summary>
    public IReadOnlyList<BattlespireLevelRow> Rows { get; }

    /// <summary>Why the install has no table, or null.</summary>
    public string? Reason { get; }

    /// <summary>A table with no lines, and why.</summary>
    /// <param name="reason">Why there is no table.</param>
    /// <returns>The empty table.</returns>
    public static BattlespireLevelTable None(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new BattlespireLevelTable([], reason);
    }

    /// <summary>Parses a table's bytes (Latin-1, as the DOS game stores its text).</summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <returns>The table.</returns>
    public static BattlespireLevelTable Parse(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return Parse(Encoding.Latin1.GetString(bytes));
    }

    /// <summary>Parses a table's text (see the type remarks).</summary>
    /// <param name="text">The file's text.</param>
    /// <returns>The table.</returns>
    public static BattlespireLevelTable Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var rows = new List<BattlespireLevelRow>();
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var fields = lines[i].Split('\t', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (fields.Length < 2 || fields[0].Length <= BattlespireWorldInstall.LevelExtension.Length ||
                !fields[0].EndsWith(BattlespireWorldInstall.LevelExtension, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            rows.Add(new BattlespireLevelRow(i + 1, fields));
        }

        return new BattlespireLevelTable(rows, null);
    }
}
