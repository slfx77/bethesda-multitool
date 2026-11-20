using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     One game's opcode table: the 340 values its executable registers, by value. There is one per game and never a
///     shared one: 7 values (0x80B2, 0x80CF, 0x80E1, 0x80E2, 0x80E5, 0x80E6, 0x8109) name a different function in each
///     game, and the Fallout 2 table read over a Fallout script is a SILENT error (18 call sites misnamed, no check
///     fires: VERIFY.md V7). The game is chosen from the install a script came from, never from the script, which
///     has no magic and no version: <see cref="For" /> takes it as an argument and has no default.
/// </summary>
internal sealed class FalloutScriptOpcodeTable
{
    /// <summary>How many values each executable registers (0x8000 to 0x8155 without 0x807D and 0x807E).</summary>
    public const int RegisteredCount = 340;

    /// <summary>The dispatch mask: an instruction word selects its handler by its low ten bits.</summary>
    public const int DispatchMask = 0x3FF;

    private const string UnusedHandlerSlot = "none_x_bad";

    private static readonly Lazy<IReadOnlySet<int>> GameBound = new(FindGameBoundValues);

    private readonly FalloutScriptOpcode?[] _byIndex = new FalloutScriptOpcode?[DispatchMask + 1];
    private readonly HashSet<string> _sharedNames = new(StringComparer.Ordinal);

    /// <summary>Builds a table; the generated per-game classes build theirs once.</summary>
    /// <param name="game">Fallout1 or Fallout2.</param>
    /// <param name="label">The table's name as a listing states it ("Fallout (FALLOUTW.EXE 1997)").</param>
    /// <param name="opcodes">The rows, one per value.</param>
    /// <param name="handlerNames">The engine's table of handler procedure names, in slot order.</param>
    /// <param name="handlerSource">Where the handler names were read (the executable and the table's address).</param>
    public FalloutScriptOpcodeTable(
        BethesdaGame game, string label, IReadOnlyList<FalloutScriptOpcode> opcodes, IReadOnlyList<string> handlerNames,
        string handlerSource)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(opcodes);
        ArgumentNullException.ThrowIfNull(handlerNames);
        ArgumentException.ThrowIfNullOrWhiteSpace(handlerSource);
        Game = game;
        Label = label;
        Opcodes = opcodes;
        HandlerNames = handlerNames;
        HandlerSource = handlerSource;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var opcode in opcodes)
        {
            if (!seen.Add(opcode.Name))
            {
                _sharedNames.Add(opcode.Name);
            }
        }

        foreach (var opcode in opcodes)
        {
            if ((opcode.Value & ~DispatchMask) != 0x8000)
            {
                throw new ArgumentException($"0x{opcode.Value:X4} is not an opcode value.", nameof(opcodes));
            }

            if (_byIndex[opcode.Value & DispatchMask] is not null)
            {
                throw new ArgumentException($"0x{opcode.Value:X4} is listed twice.", nameof(opcodes));
            }

            _byIndex[opcode.Value & DispatchMask] = opcode;
        }
    }

    /// <summary>The game whose executable this table is read from.</summary>
    public BethesdaGame Game { get; }

    /// <summary>The table's name as a listing's first lines state it.</summary>
    public string Label { get; }

    /// <summary>The rows in value order.</summary>
    public IReadOnlyList<FalloutScriptOpcode> Opcodes { get; }

    /// <summary>
    ///     The engine's own table of standard handler procedure names, in slot order (unused slots as stored,
    ///     <c>none_x_bad</c>): 24 in Fallout (FALLOUTW 0x507658), 28 in Fallout 2 (FALLOUT2 0x51c588), each read from
    ///     that game's own executable (REPORT.md part 6), so their evidence is <see cref="HandlerNamesEvidence" />.
    ///     Fallout's table has no <c>description_p_proc</c> although 90 Fallout scripts define one.
    /// </summary>
    public IReadOnlyList<string> HandlerNames { get; }

    /// <summary>Where <see cref="HandlerNames" /> were read: the executable and the table's address.</summary>
    public string HandlerSource { get; }

    /// <summary>The evidence of <see cref="HandlerNames" />: read in this game's own executable.</summary>
    public static FalloutOpcodeEvidence HandlerNamesEvidence => FalloutOpcodeEvidence.OneExecutable;

    /// <summary>
    ///     The values bound to another function in each game, found by comparing the two tables' rows (name or effect):
    ///     0x80B2, 0x80CF, 0x80E1, 0x80E2, 0x80E5, 0x80E6 and 0x8109. Every other value (the interpreter's own moves,
    ///     the comparisons and arithmetic, the dialogue and message calls) is the same function in both games
    ///     (VERIFY.md V3).
    /// </summary>
    public static IReadOnlySet<int> GameBoundValues => GameBound.Value;

    /// <summary>
    ///     The name a listing writes for a value: the row's name, or the name and the value (<c>spawn_800A</c>) where
    ///     another value of this table carries the same name (8005 and 8006 both read "call", 8008 and 800A "spawn",
    ///     80CC and 80CD "animate_stand_obj", 80D0 and 80DD "attack"), so the two stay apart.
    /// </summary>
    /// <param name="word">An instruction word or an opcode value.</param>
    /// <returns>The name.</returns>
    public string DisplayName(int word)
    {
        if (Find(word) is not { } opcode)
        {
            return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"op_{word:X4}");
        }

        return _sharedNames.Contains(opcode.Name)
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{opcode.Name}_{opcode.Value:X4}")
            : opcode.Name;
    }

    /// <summary>
    ///     The game's table. Throws for any game but Fallout (1997) and Fallout 2 (1998): never a shared table.
    /// </summary>
    /// <param name="game">The game of the install the script came from.</param>
    /// <returns>That game's table.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The game is neither Fallout1 nor Fallout2.</exception>
    public static FalloutScriptOpcodeTable For(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Fallout1 => Fallout1ScriptOpcodes.Table,
            BethesdaGame.Fallout2 => Fallout2ScriptOpcodes.Table,
            _ => throw new ArgumentOutOfRangeException(
                nameof(game), game, "Fallout scripts are read with the table of Fallout1 or Fallout2 only.")
        };
    }

    /// <summary>The game's name as a listing states it: "Fallout (1997)" or "Fallout 2 (1998)".</summary>
    /// <param name="game">Fallout1 or Fallout2.</param>
    /// <returns>The name.</returns>
    public static string GameName(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Fallout1 => "Fallout (1997)",
            BethesdaGame.Fallout2 => "Fallout 2 (1998)",
            _ => throw new ArgumentOutOfRangeException(nameof(game), game, "Not a Fallout game with .INT scripts.")
        };
    }

    /// <summary>
    ///     The row an instruction word dispatches to, or null: a word with bit 15 clear ("Bad opcode") or an empty slot
    ///     ("Undefined opcode") has none.
    /// </summary>
    /// <param name="word">An instruction word or an opcode value.</param>
    /// <returns>The row, or null.</returns>
    public FalloutScriptOpcode? Find(int word)
    {
        return (word & 0x8000) == 0 ? null : _byIndex[word & DispatchMask];
    }

    private static HashSet<int> FindGameBoundValues()
    {
        var bound = new HashSet<int>();
        foreach (var row in Fallout1ScriptOpcodes.Table.Opcodes)
        {
            var other = Fallout2ScriptOpcodes.Table.Find(row.Value);
            if (other is null || other.Name != row.Name || other.Pops != row.Pops || other.Pushes != row.Pushes)
            {
                bound.Add(row.Value);
            }
        }

        return bound;
    }

    /// <summary>Whether a procedure name is one of this engine's handler names (its unused slots excepted).</summary>
    /// <param name="name">The procedure's name.</param>
    /// <returns>True for a handler.</returns>
    public bool IsHandlerName(string? name)
    {
        return name is not null && !string.Equals(name, UnusedHandlerSlot, StringComparison.Ordinal)
                                && HandlerNames.Contains(name, StringComparer.Ordinal);
    }
}
