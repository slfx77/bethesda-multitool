using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The first state of an Oblivion PSP character's state list (<c>rwID_STATETRANSITION</c>): its name and the clip it
///     names. The rest of the list is not read. Little-endian.
/// </summary>
/// <remarks>
///     Layout read here: a chunk <c>0xC01</c> with its 12-byte header; the four letters ANIM at 0x14; an i32 at 0x18 (15,
///     and 16 in 2007-4-27); an i32 state count at 0x1C; the first state's name in 32 bytes at 0x24 and its clip's in 32 bytes at
///     0x50, each ending at a zero byte. Measured (TestOutput/mobile-20261111/PSP-ACTORS/stage2/resolve.py): in every one
///     of the six builds' 168 characters with a list the first state's name begins with Idle.
/// </remarks>
/// <param name="State">The state's name.</param>
/// <param name="Clip">The clip's resource name.</param>
internal sealed record OblivionPspStateList(string State, string Clip)
{
    /// <summary>The wrapper type of a state list.</summary>
    public const string ResourceType = "rwID_STATETRANSITION";

    private const uint StateListChunk = 0xC01;
    private const int NameLength = 32;
    private const int StateNameOffset = 0x24;
    private const int ClipNameOffset = 0x50;

    /// <summary>Reads a list's first state.</summary>
    /// <param name="payload">The resource's payload.</param>
    /// <returns>The state, or null when the payload is no list or names no clip first.</returns>
    public static OblivionPspStateList? TryRead(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < ClipNameOffset + NameLength ||
            BinaryPrimitives.ReadUInt32LittleEndian(payload) != StateListChunk ||
            !payload.Slice(0x14, 4).SequenceEqual("ANIM"u8) ||
            BinaryPrimitives.ReadInt32LittleEndian(payload[0x1C..]) <= 0)
        {
            return null;
        }

        var state = Name(payload.Slice(StateNameOffset, NameLength));
        var clip = Name(payload.Slice(ClipNameOffset, NameLength));
        return state.Length == 0 || clip.Length == 0 ? null : new OblivionPspStateList(state, clip);
    }

    private static string Name(ReadOnlySpan<byte> field)
    {
        var end = field.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? field : field[..end]);
    }
}
