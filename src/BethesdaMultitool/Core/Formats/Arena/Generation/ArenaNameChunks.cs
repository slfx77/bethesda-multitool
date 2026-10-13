using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     NAMECHNK.DAT, the syllable lists Arena's name generator (1194:080B, <see cref="ArenaNameGenerator" />) draws
///     from: lists back to back, each a u16 SIZE that counts its own two bytes, a u8 COUNT, then COUNT NUL-terminated
///     strings. 1194:08DE skips a list by its size; 1194:0901 reads one and appends string <c>r % COUNT</c>.
///     <para>
///         The game opens the file by the name the executable stores (<see cref="ArenaNameGeneratorTables.FileName" />)
///         through 0000:6B22, the plain file first and then GLOBAL.BSA. The retail file is loose only: 3,496 bytes, 58
///         lists consuming it exactly, no empty string, byte-identical on the CD, and the size the v1.04 installer lists
///         (TestOutput/arena-building-names-re-20261012, SPEC 2.3; the verifier's own reader agrees).
///     </para>
///     <para>
///         Refused: a file that does not tile into whole lists, an empty list or string, a string with a control
///         character, a string holding '%' (the token expander 2DA2:000A rescans every replacement, so a syllable with a
///         token would expand again, which <see cref="ArenaBuildingNames" /> does not model), and a list count other than
///         the retail <see cref="ListCount" />: the generator's later families (races 17 and up, which no building name
///         uses) read lists whose extents nothing here measures.
///     </para>
/// </summary>
internal sealed class ArenaNameChunks
{
    /// <summary>Lists in the retail file.</summary>
    public const int ListCount = 58;

    /// <summary>Bytes of a list header: the u16 size and the u8 count.</summary>
    public const int ListHeaderLength = 3;

    private ArenaNameChunks(string name, IReadOnlyList<IReadOnlyList<string>> lists)
    {
        Name = name;
        Lists = lists;
    }

    /// <summary>The file name the lists were read from.</summary>
    public string Name { get; }

    /// <summary>The lists in file order, each its strings in file order.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Lists { get; }

    /// <summary>Parses and validates NAMECHNK.DAT.</summary>
    /// <param name="data">The whole file.</param>
    /// <param name="name">The file name, for messages.</param>
    /// <exception cref="InvalidDataException">The file fails validation (see the type remarks).</exception>
    public static ArenaNameChunks Parse(ReadOnlySpan<byte> data, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var lists = new List<IReadOnlyList<string>>(ListCount);
        var at = 0;
        while (at < data.Length)
        {
            if (data.Length - at < ListHeaderLength)
            {
                throw Fail(name, $"list {lists.Count} at byte {at} has no whole header");
            }

            var size = BinaryPrimitives.ReadUInt16LittleEndian(data[at..]);
            int count = data[at + 2];
            if (size < ListHeaderLength || size > data.Length - at)
            {
                throw Fail(name, $"list {lists.Count} at byte {at} declares {size} bytes");
            }

            if (count == 0)
            {
                throw Fail(name, $"list {lists.Count} is empty");
            }

            var end = at + size;
            var cursor = at + ListHeaderLength;
            var strings = new string[count];
            for (var i = 0; i < count; i++)
            {
                var terminator = data[cursor..end].IndexOf((byte)0);
                if (terminator <= 0)
                {
                    throw Fail(name, $"string {i} of list {lists.Count} is empty or runs past the list");
                }

                var text = data.Slice(cursor, terminator);
                foreach (var b in text)
                {
                    if (b is < 0x20 or > 0x7E || b == (byte)'%')
                    {
                        throw Fail(name, $"string {i} of list {lists.Count} holds byte 0x{b:X2}");
                    }
                }

                strings[i] = Encoding.Latin1.GetString(text);
                cursor += terminator + 1;
            }

            if (cursor != end)
            {
                throw Fail(name, $"list {lists.Count} declares {size} bytes but its strings end {end - cursor} bytes before that");
            }

            lists.Add(strings);
            at = end;
        }

        if (lists.Count != ListCount)
        {
            throw Fail(name, $"the file holds {lists.Count} lists, not the retail {ListCount}");
        }

        return new ArenaNameChunks(name, lists);
    }

    private static InvalidDataException Fail(string name, string detail)
    {
        return new InvalidDataException($"{name} is not a name chunk file ({detail}).");
    }
}
