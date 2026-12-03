using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     One row of a Shadowkey sound list (<see cref="ShadowkeySoundList" />): <c>slot name</c>.
/// </summary>
/// <param name="Slot">Column 1, the row's slot; contiguous from 0 in every retail list.</param>
/// <param name="Name">
///     Column 2, verbatim: a file name relative to the application directory (<c>door_open.wav</c>, one retail row
///     <c>Sounds\CreatureSound\sr_ishit.wav</c>), or <see cref="EmptyName" /> for a slot the list leaves empty.
/// </param>
internal sealed record ShadowkeySoundSlot(int Slot, string Name)
{
    /// <summary>The name a list writes into a slot it leaves empty; no file of this name ships.</summary>
    public const string EmptyName = "NULL.wav";

    /// <summary>
    ///     True when the row is <see cref="EmptyName" />, compared without case (BMT's reading: the name is the list's
    ///     placeholder, as <c>NULL.bin</c> is the model lists'; the retail install holds no such file).
    /// </summary>
    public bool IsEmpty => string.Equals(Name, EmptyName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     True when the name ends in <c>.ogg</c>, compared without case: the music rows (6r51.app holds the literal
    ///     <c>ogg</c> beside the list's row format; that such a row takes a music path is Inferred, not read).
    /// </summary>
    public bool IsMusic => Name.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase);

    /// <summary>The name with <c>/</c> as <c>\</c>: the path below the application directory the row names.</summary>
    public string RelativePath => Name.Replace('/', '\\');

    /// <summary>The part of <see cref="RelativePath" /> before its last <c>\</c>, or null when the name holds none.</summary>
    public string? Folder
    {
        get
        {
            var slash = RelativePath.LastIndexOf('\\');
            return slash < 0 ? null : RelativePath[..slash];
        }
    }

    /// <summary>The part of <see cref="RelativePath" /> after its last <c>\</c> (the whole name when it holds none).</summary>
    public string FileName
    {
        get
        {
            var slash = RelativePath.LastIndexOf('\\');
            return slash < 0 ? RelativePath : RelativePath[(slash + 1)..];
        }
    }
}

/// <summary>
///     A Shadowkey (2004, N-Gage) sound list, <c>&lt;zone&gt;_sounds.txt</c> or <c>menu_sounds.txt</c>: one
///     <c>slot name</c> row per sound slot. Plain ASCII text, so no byte order applies (the install's binary files are
///     LITTLE-endian, the N-Gage's ARM); read Latin-1 so a stray high byte never throws. 6r51.app opens it by the pattern
///     <c>%s\%s_sounds.txt</c> and holds the row format <c>%d %s</c> beside it (file offsets 0xa6000 and 0xa6018); how the
///     game fills its slot array from the rows is not read.
///     <para>
///         Parse rules (BMT's, after the models lists): fields are separated by runs of white space; a blank line is
///         skipped; every other row has exactly two fields, a non-negative decimal slot and a name; the slots run from 0
///         without a gap, so a row's slot is its ordinal (a gap or a repeat is refused rather than renumbered); at most
///         <see cref="MaximumSlots" /> rows (more is refused rather than cut). A malformed row throws
///         <see cref="InvalidDataException" /> naming the file and the 1-based line.
///     </para>
///     <para>
///         Retail (measured 2026-12-02 by reading the 22 files row by row): 21 zone lists and <c>menu_sounds.txt</c>, 102
///         rows each (slots 0 to 101), 2,244 rows: 683 name a file and 1,561 are <c>NULL.wav</c>; 49 distinct names in
///         49 slots, and no slot holds two different names across the lists, so the slot space is install-wide and each
///         list a residency mask over it; each list names exactly one <c>.ogg</c>. See
///         docs/formats/reference/shadowkey.md.
///     </para>
/// </summary>
internal sealed class ShadowkeySoundList
{
    /// <summary>The most rows a list may hold.</summary>
    public const int MaximumSlots = 4096;

    private const int FieldCount = 2;

    internal ShadowkeySoundList(IReadOnlyList<ShadowkeySoundSlot> slots)
    {
        Slots = slots;
    }

    /// <summary>The rows, in file order; row i is slot i.</summary>
    public IReadOnlyList<ShadowkeySoundSlot> Slots { get; }

    /// <summary>The rows that name a file (every row but <see cref="ShadowkeySoundSlot.EmptyName" />).</summary>
    public int NamedCount => Slots.Count(static slot => !slot.IsEmpty);

    /// <summary>The row of <paramref name="slot" />, or null when the list does not reach it.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>The row, or null.</returns>
    public ShadowkeySoundSlot? Find(long slot)
    {
        return slot >= 0 && slot < Slots.Count ? Slots[(int)slot] : null;
    }

    /// <summary>Parses a sound list from its raw bytes (decoded Latin-1).</summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <param name="name">The file's name, for the errors.</param>
    /// <returns>The list.</returns>
    /// <exception cref="InvalidDataException">A row breaks the rules of the type summary.</exception>
    public static ShadowkeySoundList Parse(byte[] bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return Parse(Encoding.Latin1.GetString(bytes), name);
    }

    /// <summary>Parses a sound list from its text (see the type summary).</summary>
    /// <param name="text">The file's text.</param>
    /// <param name="name">The file's name, for the errors.</param>
    /// <returns>The list.</returns>
    /// <exception cref="InvalidDataException">A row breaks the rules of the type summary.</exception>
    public static ShadowkeySoundList Parse(string text, string name)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(name);

        var slots = new List<ShadowkeySoundSlot>();
        var lineNumber = 0;
        foreach (var line in text.Split('\n'))
        {
            lineNumber++;
            var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length == 0)
            {
                continue;
            }

            if (fields.Length != FieldCount)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{name}' line {lineNumber}: a sounds row needs {FieldCount} whitespace-separated fields (slot name) but has {fields.Length}."));
            }

            if (!int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var slot))
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{name}' line {lineNumber}: the slot field reads '{fields[0]}', not a non-negative number."));
            }

            if (slot != slots.Count)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{name}' line {lineNumber}: slot {slot} breaks the run; slot {slots.Count} was expected, and the row's ordinal is its slot."));
            }

            if (slots.Count == MaximumSlots)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{name}' line {lineNumber}: the list holds more than {MaximumSlots} rows; refused rather than cut."));
            }

            slots.Add(new ShadowkeySoundSlot(slot, fields[1]));
        }

        return new ShadowkeySoundList(slots);
    }
}
