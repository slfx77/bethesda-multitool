using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     One record of a map's script section with the two words the carrier index reads (DESIGN-F12 M1, measured on the
///     two CDs by the design and its review: the record's program word is a 0-BASED <c>SCRIPTS.LST</c> line, equal to
///     its object's +68 word on 1,947 of 1,956 and 3,984 of 4,019 scripted objects; the owner word is the object's id).
///     Both words stand after the type's extra words: 8 bytes later in a spatial record (type 1), 4 in a timer record
///     (type 2). Read here from <see cref="FalloutMapScript.Bytes" />, so <c>FalloutMapFile.cs</c> is not changed.
/// </summary>
/// <param name="Map">The map's stem.</param>
/// <param name="Type">The record's type (its id's high byte): 1 spatial, 2 timer, 3 item, 4 critter.</param>
/// <param name="ScriptId">The record's own id word (an object's +64 word names it).</param>
/// <param name="Line">The program word: the 0-based SCRIPTS.LST line of the record's script.</param>
/// <param name="Owner">The owner word: the id of the object the script runs on.</param>
internal sealed record FalloutMapScriptRecord(string Map, int Type, uint ScriptId, int Line, int Owner)
{
    /// <summary>The program word's offset in a record without extra words.</summary>
    public const int ProgramOffset = 12;

    /// <summary>The owner word's offset in a record without extra words.</summary>
    public const int OwnerOffset = 20;

    /// <summary>The type of a critter's record.</summary>
    public const int CritterType = 4;

    /// <summary>Reads the two words of a record that is not padding.</summary>
    /// <param name="map">The map's stem.</param>
    /// <param name="record">The record.</param>
    /// <returns>The words, or null for padding or a record too short to hold them.</returns>
    public static FalloutMapScriptRecord? Of(string map, FalloutMapScript record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var extra = record.Type switch
        {
            1 => 8,
            2 => 4,
            _ => 0
        };
        var span = record.Bytes.Span;
        if (record.IsPadding || span.Length < OwnerOffset + extra + 4)
        {
            return null;
        }

        return new FalloutMapScriptRecord(map, record.Type, record.ScriptId,
            BinaryPrimitives.ReadInt32BigEndian(span[(ProgramOffset + extra)..]),
            BinaryPrimitives.ReadInt32BigEndian(span[(OwnerOffset + extra)..]));
    }
}
