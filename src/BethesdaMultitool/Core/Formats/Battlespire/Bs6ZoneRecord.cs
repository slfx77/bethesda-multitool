using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     One door zone record of a Battlespire level (Z-1 in docs/formats/battlespire-game-exe-sky-water-20261027.md; read,
///     emulated and independently verified 2026-10-27): a STRU record of kind 100 under an OBJD, whose 30-byte RAWD names the
///     sub-level the door leads to and the environment GAME.EXE applies while the player is in it.
/// </summary>
/// <remarks>
///     <para>
///         <b>Layout</b> [Read: <c>sub_2475b</c> 0x24817..0x248DB]: the RAWD's +0 is the sub-level's name, NUL-terminated
///         within 18 bytes; +0x12 the ambient code, +0x16 the water level, +0x1A the haze flag, each a little-endian i32. The
///         loader keeps a 38-byte record (+0x1E the owner object, +0x22 a link, both run-time fields). The RAWD is 30 bytes
///         on all 56 retail records, all under GNRL/OBJS/OBJD/STRU [Measured].
///     </para>
///     <para>
///         <b>A zone is a door state, not a containment test.</b> The player's sub-level [0x16C1AC] is set by the door
///         function <c>sub_4d153</c>, at load from the start marker's parent when it is a type-6 object, by a saved game
///         and by resets; <c>sub_2672d</c> takes the LAST record whose owner equals it. In a zone <c>sub_1109a</c> applies
///         far 1500, start 988, HAZE.555 and the clear 0x0421 (HAZE.444 and 0x3DEF when +0x1A != 0), the ambient
///         (+0x12) &lt;&lt; 8 and the water level at +0x16, and the sky sheet is off. Retail +0x1A is 0 on all 56 records.
///     </para>
///     <para>
///         BMT lists the records in the Inspection panel; the world view shows the main area's state, so no record is
///         applied (owner call O-6: sub-level environments are a follow-up after RE item O-Z3). Records are read in file
///         order, a RAWD under its group's latest IDNB, the walk <see cref="Bs6StartMarker" /> uses for FLADs; a RAWD
///         shorter than 30 bytes is not taken (no retail record is shorter).
///     </para>
/// </remarks>
/// <param name="ObjectOrdinal">The OBJD's ordinal in OBJS order (<see cref="Bs6File.Objects" />).</param>
/// <param name="ObjectId">The OBJD's IDNB.</param>
/// <param name="SubLevel">The sub-level the door leads to, as stored (Latin-1, up to the first NUL).</param>
/// <param name="AmbientCode">+0x12: the ambient code; GAME.EXE's ambient is this shifted left 8.</param>
/// <param name="WaterLevel">+0x16: the water level; <see cref="NoWater" /> for none.</param>
/// <param name="HazeFlag">+0x1A: nonzero selects HAZE.444 and the gray clear.</param>
/// <param name="PayloadLength">The RAWD's length in bytes.</param>
internal sealed record Bs6ZoneRecord(
    int ObjectOrdinal,
    int ObjectId,
    string SubLevel,
    int AmbientCode,
    int WaterLevel,
    int HazeFlag,
    int PayloadLength)
{
    /// <summary>The STRU record kind of a zone: 100.</summary>
    public const int Kind = 100;

    /// <summary>The RAWD bytes a zone record needs: 30.</summary>
    public const int PayloadBytes = 30;

    /// <summary>The bytes the sub-level's name may take: 18.</summary>
    public const int NameBytes = 18;

    /// <summary>The ambient code's offset: 0x12.</summary>
    public const int AmbientOffset = 0x12;

    /// <summary>The water level's offset: 0x16.</summary>
    public const int WaterOffset = 0x16;

    /// <summary>The haze flag's offset: 0x1A.</summary>
    public const int HazeFlagOffset = 0x1A;

    /// <summary>The water level that means no water: 10,000.</summary>
    public const int NoWater = 10_000;

    /// <summary>The clear word of a zone whose haze flag is set (0x111A3): (123, 123, 123).</summary>
    public const ushort GrayClearWord = 0x3DEF;

    /// <summary>The clear word of a zone whose haze flag is 0 (0x111B9): (8, 8, 8), every retail zone.</summary>
    public const ushort DarkClearWord = 0x0421;

    /// <summary>GAME.EXE's ambient in the zone: the code shifted left 8.</summary>
    public int Ambient => AmbientCode << 8;

    /// <summary>The zone's clear word: 0x3DEF when the haze flag is set, else 0x0421.</summary>
    public ushort ClearWord => HazeFlag != 0 ? GrayClearWord : DarkClearWord;

    /// <summary>The zone's haze table: 444 when the haze flag is set, else 555.</summary>
    public int Haze => HazeFlag != 0 ? 444 : 555;

    /// <summary>Every zone record of a level, in file order (see the type remarks).</summary>
    /// <param name="file">The parsed level.</param>
    /// <returns>The records.</returns>
    public static IReadOnlyList<Bs6ZoneRecord> Find(Bs6File file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var objects = file.Root.Children.FirstOrDefault(static chunk => chunk.Tag == "OBJS")?.Children
            .Where(static chunk => chunk.Tag == "OBJD").ToList() ?? [];
        var records = new List<Bs6ZoneRecord>();
        for (var ordinal = 0; ordinal < objects.Count; ordinal++)
        {
            var id = ordinal < file.Objects.Count ? file.Objects[ordinal].Id : 0;
            foreach (var group in objects[ordinal].Children.Where(static child => child.Tag == "STRU"))
            {
                int? kind = null;
                foreach (var chunk in group.Children)
                {
                    var payload = chunk.Payload.Span;
                    if (chunk.Tag == "IDNB")
                    {
                        kind = payload.Length >= 4 ? BinaryPrimitives.ReadInt32LittleEndian(payload) : null;
                    }
                    else if (chunk.Tag == "RAWD" && kind == Kind && payload.Length >= PayloadBytes)
                    {
                        records.Add(Read(ordinal, id, payload));
                    }
                }
            }
        }

        return records;
    }

    private static Bs6ZoneRecord Read(int ordinal, int id, ReadOnlySpan<byte> payload)
    {
        var name = payload[..NameBytes];
        var end = name.IndexOf((byte)0);
        return new Bs6ZoneRecord(ordinal, id, Encoding.Latin1.GetString(end < 0 ? name : name[..end]),
            BinaryPrimitives.ReadInt32LittleEndian(payload[AmbientOffset..]),
            BinaryPrimitives.ReadInt32LittleEndian(payload[WaterOffset..]),
            BinaryPrimitives.ReadInt32LittleEndian(payload[HazeFlagOffset..]), payload.Length);
    }
}
