namespace BethesdaMultitool.Core.Formats.Tactics;

/// <summary>
///     The mode byte of a <c>&lt;speech_node&gt;</c> (+0): the editor's Speech Setup writes it as "Floating radio not
///     checked" (<c>FUN_00436070</c>), so 0 is Floating and 1 Windowed. All 1,248 retail nodes hold 0 (941) or 1 (307).
/// </summary>
internal enum TacticsSpeechMode : byte
{
    /// <summary>
    ///     0: the chosen line floats over the unit (<c>FUN_004fb020</c> calls <c>FUN_005e6d20</c>); no voice, no
    ///     window, no log; the only mode an idle unit's Random Speech plays (<c>0x4faf3a</c>).
    /// </summary>
    Floating = 0,

    /// <summary>
    ///     1: the speech window (<c>WSpeech</c>) with the line and the unit's voice file, the line logged in the
    ///     Pip-Boy, the game paused until DONE (<c>FUN_004fb2b0</c>).
    /// </summary>
    Windowed = 1
}

/// <summary>
///     One of a node's six rows: the dictionary key of its line (+5 + 4i) and the editor's "Event" column (+0x1d + 4i).
/// </summary>
/// <param name="Key">The key; the editor writes <c>None</c> in an unused row.</param>
/// <param name="Event">The event; empty for none.</param>
internal sealed record TacticsSpeechRow(string Key, string Event);

/// <summary>
///     One <c>&lt;speech_node&gt;</c> of a mission's speech list (<c>FUN_004ff080</c>; TAC-SPEECH,
///     TestOutput/matrix-plan-20261116/TAC-SPEECH read and verify): a mode byte, a name, six rows of (key, event) and a
///     default event, and nothing else: no speaker, sound, chance or condition. A unit's Click Speech or Random Speech,
///     or a trigger's Force Speech, names it; the game then plays ONE row, chosen at random among the rows whose key
///     has a line, and posts an event (<see cref="PostedEvent" />).
/// </summary>
internal sealed class TacticsSpeechNode
{
    /// <summary>Rows per node: the editor's "Random 1" to "Random 6".</summary>
    public const int RowCount = 6;

    /// <summary>What the editor writes in an unused row's key; no shipped speech file defines it.</summary>
    public const string EditorNone = "None";

    /// <summary>Builds a node.</summary>
    /// <param name="version">The chunk's version (3 on all 1,248 retail nodes).</param>
    /// <param name="mode">The mode byte as stored.</param>
    /// <param name="name">The name units and triggers name it by.</param>
    /// <param name="rows">The six rows.</param>
    /// <param name="defaultEvent">The default event; empty for none.</param>
    public TacticsSpeechNode(int version, byte mode, string name, IReadOnlyList<TacticsSpeechRow> rows,
        string defaultEvent)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(defaultEvent);
        if (rows.Count != RowCount)
        {
            throw new ArgumentException($"A speech node holds {RowCount} rows, not {rows.Count}.", nameof(rows));
        }

        Version = version;
        ModeByte = mode;
        Name = name;
        Rows = rows;
        DefaultEvent = defaultEvent;
    }

    /// <summary>The chunk's version.</summary>
    public int Version { get; }

    /// <summary>The mode byte as stored.</summary>
    public byte ModeByte { get; }

    /// <summary>The mode, or null for a byte no play path is read for (no retail node holds one).</summary>
    public TacticsSpeechMode? Mode => ModeByte switch
    {
        0 => TacticsSpeechMode.Floating,
        1 => TacticsSpeechMode.Windowed,
        _ => null
    };

    /// <summary>The name (compared case-sensitively by the click, Force Speech and Set Speech paths).</summary>
    public string Name { get; }

    /// <summary>The six rows in slot order.</summary>
    public IReadOnlyList<TacticsSpeechRow> Rows { get; }

    /// <summary>The default event (+0x35); empty for none.</summary>
    public string DefaultEvent { get; }

    /// <summary>
    ///     The slots (0 to 5) of the rows the game chooses among, in slot order: a non-empty key whose line is
    ///     non-empty (<c>0x4fb0f7</c>..<c>0x4fb15b</c> Floating, <c>0x4fb3ad</c>..<c>0x4fb419</c> Windowed). The game
    ///     picks one uniformly (<c>(x = x * 214013 + 2531011) &gt;&gt; 16 &amp; 0x7fff</c> modulo the count); none
    ///     plays nothing.
    /// </summary>
    /// <param name="lineOf">The line of a key, or null when no file defines it.</param>
    /// <returns>The slots.</returns>
    public List<int> CandidateSlots(Func<string, string?> lineOf)
    {
        ArgumentNullException.ThrowIfNull(lineOf);
        var slots = new List<int>(RowCount);
        for (var slot = 0; slot < RowCount; slot++)
        {
            var key = Rows[slot].Key;
            if (key.Length > 0 && lineOf(key) is { Length: > 0 })
            {
                slots.Add(slot);
            }
        }

        return slots;
    }

    /// <summary>
    ///     The event the game posts when it chooses the candidate at <paramref name="position" /> (its place among <see
    ///     cref="CandidateSlots" />): the event of SLOT <paramref name="position" />, not the chosen row's own slot
    ///     (both play paths read <c>node + 0x1d + 4j</c>, <c>0x4fb236</c> and <c>0x4fb7c8</c>), else the default event;
    ///     empty for none. On retail no shift changes an event (28 nodes shift, 0 rows differ).
    /// </summary>
    /// <param name="position">The candidate's place, from 0.</param>
    /// <returns>The event, or empty.</returns>
    public string PostedEvent(int position)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(position, RowCount);
        var slotEvent = Rows[position].Event;
        return slotEvent.Length > 0 ? slotEvent : DefaultEvent;
    }

    /// <summary>
    ///     The event a row's own slot names, else the default event: what a reader would expect it to post.
    /// </summary>
    /// <param name="slot">The slot, from 0.</param>
    /// <returns>The event, or empty.</returns>
    public string OwnEvent(int slot)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slot, RowCount);
        var slotEvent = Rows[slot].Event;
        return slotEvent.Length > 0 ? slotEvent : DefaultEvent;
    }
}
