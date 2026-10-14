using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     Builds HMI songs with the layout FALL.EXE reads and every shipped song has: a 0x172-byte header (the
///     NUL-terminated tag, the controller slot map at +0x26, PPQN 480, timer 120 Hz, 256 note-off slots), the
///     track table, the run-time table, a one-entry tempo map (120 BPM) and meter map (4 beats per bar), then
///     each track: a 0xA9-byte header, the state array (one byte per tracked slot, 0xFF as in every shipped
///     track unless the track gives its own), the optional name block, the optional branch table, and the
///     caller's event bytes, which run from the first delta to <c>FF 2F 00</c>.
///     The optional 16-byte source name follows the last track.
///     <para>
///         The layout is the investigator's vector builder's (TestOutput/daggerfall-hmi-re-20261013,
///         scripts/make_vector.py): the two-track vector rebuilt here is byte-identical to its VECTOR.HMI, whose
///         state arrays are zeros. TestOutput/daggerfall-hmi-engine-faithful-20261013/scripts/fixture_mirror.py
///         is this class in Python and produced every expected value of the HMI tests.
///     </para>
/// </summary>
internal static class HmiSongFixture
{
    /// <summary>The tag every shipped song carries.</summary>
    public const string Tag = "HMI-MIDISONG061595";

    /// <summary>A track header's length; its state array starts here.</summary>
    public const int TrackHeaderLength = 0xA9;

    /// <summary>
    ///     D1.HMI's tracked controllers, slots 0 to 6 in ascending controller order: CC 0, 7, 10, 91 and 93, then
    ///     the program (0x68) and pitch bend (0x69) slots.
    /// </summary>
    public static IReadOnlyList<int> D1Controllers { get; } = [0, 7, 10, 91, 93, 0x68, 0x69];

    /// <summary>
    ///     The track's data offset: the header, the state array, then the name block (a count byte, a length byte
    ///     and the name) and the branch table (a count byte and 6 bytes per entry) when present.
    /// </summary>
    public static int DataOffset(int slots, int branches, string? name)
    {
        var end = TrackHeaderLength + slots;
        if (name is not null)
        {
            end += 2 + name.Length;
        }

        if (branches > 0)
        {
            end += 1 + 6 * branches;
        }

        return end;
    }

    /// <summary>Builds a song from its tracks.</summary>
    /// <param name="tracks">The tracks, in index order.</param>
    /// <param name="sourceName">The 16-byte trailer's name, or null to end the file at the last <c>00</c>.</param>
    /// <param name="controllers">The tracked controllers in slot order; <see cref="D1Controllers" /> by default.</param>
    /// <param name="tag">The tag written at offset 0.</param>
    public static byte[] Build(IReadOnlyList<Track> tracks, string? sourceName = "test.mid",
        IReadOnlyList<int>? controllers = null, string tag = Tag)
    {
        controllers ??= D1Controllers;
        var header = new byte[0x172];
        Encoding.ASCII.GetBytes(tag).CopyTo(header, 0);
        header.AsSpan(0x26, 128).Fill(0xFF);
        for (var slot = 0; slot < controllers.Count; slot++)
        {
            header[0x26 + controllers[slot]] = (byte)slot;
        }

        var count = tracks.Count;
        var runtimeTable = 0x172 + 4 * count;
        var tempoMap = runtimeTable + 4 * count;
        var meterMap = tempoMap + 9;
        var first = meterMap + 9;
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(0xD2), 480);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(0xD4), 120);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0xD6), (uint)tempoMap);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0xDA), (uint)meterMap);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(0xE2), 256);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(0xE4), (short)count);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0xE8), 0x172);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0xF4), (uint)runtimeTable);

        var slots = controllers.Count;
        var bodies = tracks.Select((track, index) => BuildTrack(index, track, slots)).ToList();
        var song = new List<byte>(header);
        var at = first;
        foreach (var body in bodies)
        {
            var offset = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(offset, (uint)at);
            song.AddRange(offset);
            at += body.Length;
        }

        song.AddRange(new byte[4 * count]);
        song.AddRange([1, 0, 0, 0, 0, 120, 0, 0, 0]); // tempo map: one entry, the skipped u32, 120 BPM
        song.AddRange([1, 0, 0, 0, 0, 0, 0, 4, 0]); // meter map: one entry at 0, 4 beats per bar (16.16)
        foreach (var body in bodies)
        {
            song.AddRange(body);
        }

        if (sourceName is not null)
        {
            var trailer = new byte[16];
            Encoding.ASCII.GetBytes(sourceName).CopyTo(trailer, 0);
            song.AddRange(trailer);
        }

        return [.. song];
    }

    private static byte[] BuildTrack(int index, Track track, int slots)
    {
        var data = DataOffset(slots, track.Branches.Count, track.Name);
        var nameOffset = TrackHeaderLength + slots;
        var branchOffset = nameOffset + (track.Name is null ? 0 : 2 + track.Name.Length);
        var header = new byte[TrackHeaderLength];
        Encoding.ASCII.GetBytes("HMI-MIDITRACK").CopyTo(header, 0);
        foreach (var program in track.Programs)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x22 + 4 * (program >> 5)), 1);
        }

        foreach (var note in track.DrumNotes)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x22 + 16 + 4 * (note >> 5)), 1);
        }

        header[0x42] = track.InitialStatus;
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(0x47), (short)index);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(0x49), (short)(index + 1));
        if (track.Name is not null)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x4B), (uint)nameOffset);
        }

        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x57), (uint)data);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x5B), (uint)data);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(0x61), track.EventCountField);
        if (track.Branches.Count > 0)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x63), (uint)branchOffset);
        }

        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(0x77), 9);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(0x79), (short)track.Channel);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(0x7B), (short)track.Channel);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x7D), TrackHeaderLength);
        for (var k = 0; k < track.Devices.Count; k++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(0x99 + 2 * k), track.Devices[k]);
        }

        var body = new List<byte>(header);
        if (track.State is { } state)
        {
            if (state.Count != slots)
            {
                throw new ArgumentException($"Track {index} gives {state.Count} state bytes for {slots} slots.", nameof(track));
            }

            body.AddRange(state);
        }
        else
        {
            body.AddRange(Enumerable.Repeat((byte)0xFF, slots));
        }
        if (track.Name is not null)
        {
            body.AddRange([1, (byte)track.Name.Length, .. Encoding.ASCII.GetBytes(track.Name)]);
        }

        if (track.Branches.Count > 0)
        {
            body.Add((byte)track.Branches.Count);
            foreach (var (id, eventOffset) in track.Branches)
            {
                var entry = new byte[6];
                BinaryPrimitives.WriteInt16LittleEndian(entry, id);
                BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(2), (uint)(data + eventOffset));
                body.AddRange(entry);
            }
        }

        body.AddRange(track.Events);
        return [.. body];
    }

    /// <summary>One track of <see cref="Build" />.</summary>
    internal sealed class Track
    {
        /// <summary>The logical channel (+0x79 and +0x7B).</summary>
        public required int Channel { get; init; }

        /// <summary>The event bytes: the first delta, the events with their deltas, <c>FF 2F</c> and its <c>00</c>.</summary>
        public required byte[] Events { get; init; }

        /// <summary>The device list (+0x99); every MIDI.BSA track's by default.</summary>
        public IReadOnlyList<ushort> Devices { get; init; } = [0xA000, 0xA002, 0xA00A];

        /// <summary>A name block (+0x4B), as TEST.HMI has; none by default.</summary>
        public string? Name { get; init; }

        /// <summary>Branch table entries: an id and the offset of its FE 10 within <see cref="Events" />.</summary>
        public IReadOnlyList<(short Id, int EventOffset)> Branches { get; init; } = [];

        /// <summary>Programs for the +0x22 bitmap.</summary>
        public IReadOnlyList<int> Programs { get; init; } = [];

        /// <summary>Drum notes for the +0x22 bitmap.</summary>
        public IReadOnlyList<int> DrumNotes { get; init; } = [];

        /// <summary>The u16 at +0x61 (0 unless set, as in the investigator's vector).</summary>
        public ushort EventCountField { get; init; }

        /// <summary>The initial running status at +0x42 (0 in every shipped track).</summary>
        public byte InitialStatus { get; init; }

        /// <summary>The state array (one byte per tracked slot); null for all 0xFF, as in every shipped track.</summary>
        public IReadOnlyList<byte>? State { get; init; }
    }
}
