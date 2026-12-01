using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Worlds.Battlespire;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     <c>BSI.BSA</c>'s directory as Battlespire's records analysis read it (<see cref="BattlespireRecordSource" />):
///     the entry names in FILE order, the order GAME.EXE's findfirst walks, and which entries became <c>BIMG</c>
///     records. A texture stem, a drawn flat's sprite and a sky sheet each find their entry by GAME.EXE's own rule
///     (<see cref="BattlespireBsiLookup" />: the first entry <c>STEM*.BSI</c> matches), looked up once per stem.
/// </summary>
internal sealed class BattlespireImageDirectory
{
    private readonly Dictionary<string, int> _found = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<int> _records;

    /// <summary>
    ///     A directory of the given names, in file order, of which the entries at <paramref name="records" /> are
    ///     records.
    /// </summary>
    /// <param name="names">The entry names in file order.</param>
    /// <param name="records">The positions of the entries that became BIMG records.</param>
    public BattlespireImageDirectory(IReadOnlyList<string> names, IEnumerable<int> records)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(records);
        Names = names;
        _records = [.. records];
    }

    /// <summary>No directory: the install holds no BSI.BSA, or it does not open.</summary>
    public static BattlespireImageDirectory None { get; } = new([], []);

    /// <summary>The entry names in file order.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>Whether a directory was read (an archive of no entry counts as none).</summary>
    public bool IsRead => Names.Count > 0;

    /// <summary>
    ///     The position of the entry a stem takes (GAME.EXE's first match), or -1 when none matches or no directory was
    ///     read (<see cref="None" /> is shared, so it caches nothing).
    /// </summary>
    /// <param name="stem">A decoded stem (<see cref="BattlespireTextureName.Decode" />).</param>
    /// <returns>The entry's position, or -1.</returns>
    public int Find(string stem)
    {
        ArgumentException.ThrowIfNullOrEmpty(stem);
        if (!IsRead)
        {
            return -1;
        }

        if (!_found.TryGetValue(stem, out var index))
        {
            index = BattlespireBsiLookup.FindFirst(Names, BattlespireBsiLookup.PatternFor(stem));
            _found[stem] = index;
        }

        return index;
    }

    /// <summary>The BIMG form ID of the entry at a position, or null when that entry is no record.</summary>
    /// <param name="index">The entry's position.</param>
    /// <returns>The form ID, or null.</returns>
    public uint? RecordOf(int index)
    {
        return _records.Contains(index)
            ? ClassicFormIdScheme.Compose(BattlespireRecordSource.ImageDomain, (uint)index)
            : null;
    }

    /// <summary>
    ///     The stem GAME.EXE keys a name by (<c>sub_75154</c>: at most six characters, up to the first '.'), decoded as
    ///     <see cref="BattlespireTextureName" /> decodes a key; null when the name holds a character the key refuses or
    ///     encodes to no name. <c>sky1.bsi</c> is <c>sky1</c>, <c>clarentv</c> is <c>claren</c>. The sky sheet's rule
    ///     (<see cref="BattlespireSkySheet.Stem" />), which a drawn flat's FILN takes too.
    /// </summary>
    /// <param name="name">A FILN or a LEVELS.TXT sky sheet name.</param>
    /// <returns>The stem, or null.</returns>
    public static string? KeyStem(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return BattlespireSkySheet.Stem(name).Stem;
    }
}
