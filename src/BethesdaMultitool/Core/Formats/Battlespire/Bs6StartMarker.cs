using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     The FLAD GAME.EXE's LoadMap copies into the player before the start drop: the object its BS6 loader leaves at
///     [0x3C338C] (docs/formats/battlespire-game-exe-walk-20261010.md section 1, read and verified 2026-10-10).
/// </summary>
/// <param name="FlatOrdinal">The FLAD's ordinal in FLAS order (<see cref="Bs6File.Flats" />).</param>
/// <param name="IsFirstStart">Whether the FLAD is the level's first <c>start</c> marker.</param>
/// <param name="RecordValue">
///     The value of the STRU record (kind <see cref="RecordKind" />) that stored the FLAD last, 0 or 666; null when only the
///     start test stored it.
/// </param>
/// <remarks>
///     <para>
///         <b>Two writers</b> [read; verified]. The FLAS loader's start test (<c>sub_870A9(FILN, "start", 5)</c> at 0x256AF)
///         stores the FLAD at [0x3C338C] only while the slot is empty (0x256D1..0x256DD), so it keeps the FIRST start
///         marker. The STRU loader <c>sub_2475b</c>, which a FLAD's STRU group passes through with the FLAD's object
///         (0x25443), stores that object unconditionally when a record of kind 0x65 holds 0 or 666 (0x248E6..0x24911). The
///         loader reads the level in file order, so the last such record wins, and once one has stored, a later start
///         marker finds the slot taken. Retail: four records hold 0 (verifier census v01); on L8OLD, FIXIT and L6 they name
///         the first start marker anyway, and on L5 the user marker IDNB 635, loaded after the first start marker (IDNB
///         518), so L5 is the one level whose start the record moves.
///     </para>
///     <para>
///         <b>Records.</b> A STRU group holds IDNB chunks (a record's kind, an i32) and RAWD chunks (its payload); a RAWD is
///         read under the latest IDNB of its group, as the loader keeps the kind in a local. The value is the RAWD's first
///         four bytes, little-endian; a RAWD shorter than four bytes is not taken (GAME.EXE would compare stack bytes it
///         never wrote; no retail record is shorter). An OBJD's STRU passes through the same loader (0x244CD) and would
///         store an OBJD; no retail OBJD carries kind 0x65, and this reads FLADs only.
///     </para>
/// </remarks>
internal readonly record struct Bs6StartMarker(int FlatOrdinal, bool IsFirstStart, int? RecordValue)
{
    /// <summary>The STRU record kind whose value 0 or 666 makes its FLAD the start (0x248E6: <c>cmp kind, 0x65</c>).</summary>
    public const int RecordKind = 0x65;

    /// <summary>The first record value that stores the FLAD (0x24908: <c>cmp value, 0</c>).</summary>
    public const int StartValue = 0;

    /// <summary>The second record value that stores the FLAD (0x248FF: <c>cmp value, 0x29A</c>).</summary>
    public const int AlternateStartValue = 666;

    /// <summary>The start test's name (the string at 0xD58DF).</summary>
    public const string StartName = "start";

    /// <summary>How many characters the start test compares (<c>mov ebx, 5</c> at 0x256A0).</summary>
    public const int StartTestLength = 5;

    /// <summary>The marker GAME.EXE's loader leaves at [0x3C338C] (see the type remarks), or null when it leaves none.</summary>
    /// <param name="file">The parsed level.</param>
    /// <returns>The marker, or null.</returns>
    public static Bs6StartMarker? Find(Bs6File file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var chunks = file.Root.Children.FirstOrDefault(static chunk => chunk.Tag == "FLAS")?.Children
            .Where(static chunk => chunk.Tag == "FLAD").ToList() ?? [];
        var firstStart = -1;
        for (var k = 0; k < file.Flats.Count; k++)
        {
            if (Bs6FlatRules.NamesMatch(file.Flats[k].FileName, StartName, StartTestLength))
            {
                firstStart = k;
                break;
            }
        }

        var slot = -1;
        int? value = null;
        var count = Math.Min(chunks.Count, file.Flats.Count);
        for (var k = 0; k < count; k++)
        {
            if (slot < 0 && k == firstStart)
            {
                slot = k;
            }

            if (StoredValue(chunks[k]) is { } stored)
            {
                slot = k;
                value = stored;
            }
        }

        return slot < 0 ? null : new Bs6StartMarker(slot, slot == firstStart, value);
    }

    /// <summary>Whether a STRU record makes its FLAD the start: kind 0x65 holding 0 or 666.</summary>
    /// <param name="kind">The record's kind (its group's latest IDNB).</param>
    /// <param name="value">The RAWD's first four bytes, little-endian.</param>
    /// <returns>True when the loader stores the FLAD at [0x3C338C].</returns>
    public static bool StoresStart(int kind, int value)
    {
        return kind == RecordKind && value is StartValue or AlternateStartValue;
    }

    /// <summary>The value of a FLAD's last STRU record that stores it, or null when none does.</summary>
    private static int? StoredValue(Bs6Chunk flat)
    {
        int? stored = null;
        foreach (var group in flat.Children.Where(static child => child.Tag == "STRU"))
        {
            int? kind = null;
            foreach (var chunk in group.Children)
            {
                var payload = chunk.Payload.Span;
                if (chunk.Tag == "IDNB")
                {
                    kind = payload.Length >= 4 ? BinaryPrimitives.ReadInt32LittleEndian(payload) : null;
                }
                else if (chunk.Tag == "RAWD" && kind is { } current && payload.Length >= 4 &&
                         StoresStart(current, BinaryPrimitives.ReadInt32LittleEndian(payload)))
                {
                    stored = BinaryPrimitives.ReadInt32LittleEndian(payload);
                }
            }
        }

        return stored;
    }
}
