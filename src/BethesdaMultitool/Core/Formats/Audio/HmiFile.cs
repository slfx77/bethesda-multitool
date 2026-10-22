using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     A Human Machine Interfaces music file (<c>HMI-MIDISONG061595</c>), the format of Daggerfall's
///     <c>MIDI.BSA</c> (131 songs) and the loose <c>DAGGER\TEST.HMI</c>, read and decoded the way FALL.EXE's
///     linked HMI player reads it. Reverse engineered from FALL.EXE 1.07 and verified independently on
///     2026-10-13 (docs/formats/daggerfall-hmi-20261013.md); the 1.0 CD build's player is instruction-identical
///     and its MIDI.BSA has the same md5. HMIMDRV.386 is only the output driver: it receives finished MIDI
///     messages and never sees the song file.
///     <para>
///         <b>Song header</b> (0x172 bytes): the NUL-terminated tag, compared with strcmp; a 128-byte controller to
///         state-slot map at <c>+0x26</c> (0xFF = untracked; its entries 0x68 to 0x6B are the slots of program,
///         pitch bend, poly aftertouch and channel pressure); <c>+0xD2</c> the declared PPQN (480);
///         <c>+0xD4</c> the timer rate in Hz (120); <c>+0xD6</c> and <c>+0xDA</c> the tempo and meter maps;
///         <c>+0xE2</c> the note-off slot count (256); <c>+0xE4</c> the track count; <c>+0xE8</c> the track
///         table (0x172). <c>+0xF4</c> points at a run-time table of one zero dword per track right after the
///         track table: that table is what an earlier reading took for a zero terminator. The header, that
///         table, the tempo map, the meter map and track 0 tile end to end in every shipped song.
///     </para>
///     <para>
///         <b>Events</b> (FALL.EXE's dispatcher <c>sub_a77eb</c> and tick <c>sub_a07f7</c>): a VLQ delta, then an
///         event, until <c>FF 2F</c>. Any byte at or above 0x80 sets the running status, F0, FE and FF included;
///         it starts as the track header's <c>+0x42</c> byte. A note-on carries a VLQ DURATION after its
///         velocity and the stream holds no note-off: the engine releases the note at tick + duration + 1, as a
///         note-on of velocity 0. Every channel message plays on its track's output channel (the one its channel
///         group claims from the driver, channel 9 for the drums; see <see cref="HmiPlayer" />), whatever the
///         stream's low nibble says. <c>FE 10</c> to <c>FE 16</c> are HMI's branch and loop events, with fixed
///         lengths per subtype (FE 10: 9 + its restore byte count).
///     </para>
///     <para>
///         <b>Strict decode.</b> Every track is decoded eagerly, and anything the engine would freeze or lose sync
///         on is refused (<see cref="InvalidDataException" />, naming the track and the file offset): an 8n
///         note-off; an FF other than FF 2F; F1 to FD; an FE subtype outside 0x10 to 0x16; an FE reached by
///         running status; an event with no status; a VLQ longer than 4 bytes; truncation; a track that does not
///         end with exactly <c>FF 2F 00</c> at the next track (or, for the last, <c>00</c> plus the 16-byte
///         source name at the end of the file); a branch table entry that does not land on an <c>FE 10</c> with
///         its id. All 1,286 MIDI.BSA tracks and the 13 of TEST.HMI decode.
///     </para>
/// </summary>
internal sealed class HmiFile
{
    /// <summary>The prefix every song file opens with.</summary>
    public const string SongTag = "HMI-MIDISONG";

    /// <summary>The whole NUL-terminated tag FALL.EXE compares (strcmp at 0xA0237): the prefix plus a build stamp.</summary>
    public const string SongVersionTag = "HMI-MIDISONG061595";

    /// <summary>The tag every track starts with.</summary>
    public const string TrackTag = "HMI-MIDITRACK";

    /// <summary>Offset of the u16 track count (0xE4).</summary>
    public const int TrackCountOffset = 228;

    /// <summary>Offset of the u32 track-offset table (0x172), which the u32 at 0xE8 must name.</summary>
    public const int TrackTableOffset = 370;

    /// <summary>
    ///     The driver type the converter plays for by default: A000, the General MIDI class every MIDI.BSA track
    ///     lists. A001 (MPU-401) and A008 (AWE32) select the same tracks (<see cref="HmiTrack.DeviceMatches" />).
    /// </summary>
    public const ushort DefaultDevice = 0xA000;

    /// <summary>Bytes in a track header, before its controller state array.</summary>
    public const int TrackHeaderLength = 0xA9;

    /// <summary>Bytes of the NUL-padded source file name after the last track's <c>FF 2F 00</c>.</summary>
    public const int SourceNameLength = 16;

    private const int ControllerMapOffset = 0x26;
    private const int ControllerMapLength = 128;
    private const int PulsesPerQuarterNoteOffset = 0xD2;
    private const int TimerRateOffset = 0xD4;
    private const int TempoMapField = 0xD6;
    private const int MeterMapField = 0xDA;
    private const int NoteOffSlotsOffset = 0xE2;
    private const int TrackTableField = 0xE8;
    private const int RuntimeTableField = 0xF4;

    private const int TrackBitmapOffset = 0x22;
    private const int TrackInitialStatusOffset = 0x42;
    private const int TrackIndexOffset = 0x47;
    private const int TrackNameOffset = 0x4B;
    private const int TrackDataOffset = 0x57;
    private const int TrackEventCountOffset = 0x61;
    private const int TrackBranchTableOffset = 0x63;
    private const int TrackChannelOffset = 0x79;
    private const int TrackStateOffset = 0x7D;
    private const int TrackDevicesOffset = 0x99;
    private const int MaxDevices = 8;
    private const int MaxVariableLengthBytes = 4;

    private static readonly byte[] SongTagBytes = Encoding.ASCII.GetBytes(SongTag);
    private static readonly byte[] SongVersionTagBytes = Encoding.ASCII.GetBytes(SongVersionTag);
    private static readonly byte[] TrackTagBytes = Encoding.ASCII.GetBytes(TrackTag);

    private HmiSelection? _defaultSelection;

    private HmiFile()
    {
    }

    /// <summary>Logical file name this song was parsed from.</summary>
    public required string Name { get; init; }

    /// <summary>The tag, read to its NUL: <c>HMI-MIDISONG061595</c>.</summary>
    public required string Tag { get; init; }

    /// <summary>The tracks in table order (their index equals their position).</summary>
    public required IReadOnlyList<HmiTrack> Tracks { get; init; }

    /// <summary>Each track's offset in the file.</summary>
    public required IReadOnlyList<int> TrackOffsets { get; init; }

    /// <summary>The declared pulses per quarter note (<c>+0xD2</c>, 480 in every file). The timing does not use it.</summary>
    public required int PulsesPerQuarterNote { get; init; }

    /// <summary>The timer rate in Hz (<c>+0xD4</c>, 120 in every file): one tick of every delta and duration.</summary>
    public required int TimerRateHz { get; init; }

    /// <summary>The number of 18-byte note-off slots the engine allocates (<c>+0xE2</c>, 256 in every file).</summary>
    public required int NoteOffSlots { get; init; }

    /// <summary>
    ///     The tempo map at <c>+0xD6</c>, read as FALL.EXE's <c>sub_b293a</c> reads it: a u8 count, one u32 it
    ///     skips (0 in all 131 songs), the first BPM, then (segment length, BPM) pairs, so the last BPM has no
    ///     length. Declared only: the engine plays at <see cref="TimerRateHz" /> and uses this map for its
    ///     position query alone, which Daggerfall never calls.
    /// </summary>
    public required IReadOnlyList<HmiTempoEntry> TempoMap { get; init; }

    /// <summary>The meter map at <c>+0xDA</c>: a u8 count, then (u32 position, u32 beats per bar as 16.16) per entry.</summary>
    public required IReadOnlyList<HmiMeterEntry> MeterMap { get; init; }

    /// <summary>The 128-byte controller to state-slot map at <c>+0x26</c> (0xFF = untracked).</summary>
    public required IReadOnlyList<byte> ControllerSlotMap { get; init; }

    /// <summary>
    ///     The 16-byte name after the last track's <c>FF 2F 00</c>, read to its first NUL (<c>*.mid</c> in 129
    ///     songs, <c>fmover_c.mid</c> and <c>dungeon8.mid</c> in two), or null when the file ends at the
    ///     <c>00</c> (TEST.HMI).
    /// </summary>
    public required string? SourceName { get; init; }

    /// <summary>The number of tracked controller slots: the map entries other than 0xFF, which is the state array's length.</summary>
    public int ControllerSlotCount => ControllerSlotMap.Count(static slot => slot != 0xFF);

    /// <summary>The first declared BPM, or null for an empty tempo map.</summary>
    public uint? DeclaredBpm => TempoMap.Count == 0 ? null : TempoMap[0].Bpm;

    /// <summary>Note-ons over every track.</summary>
    public int NoteOnCount => Tracks.Sum(static t => t.NoteOnCount);

    /// <summary>The last <c>FF 2F</c> tick over the tracks <see cref="DefaultDevice" /> selects (all of them in MIDI.BSA).</summary>
    public long EndTick => DefaultSelection.EndTick;

    /// <summary>The tick of the branch point the global loop jumps back to, under <see cref="DefaultDevice" />; null without a loop.</summary>
    public long? LoopStartTick => DefaultSelection.Loop?.StartTick;

    /// <summary>The tick of the global loop end (<c>FE 15</c>), under <see cref="DefaultDevice" />; null without a loop.</summary>
    public long? LoopEndTick => DefaultSelection.Loop?.EndTick;

    private HmiSelection DefaultSelection => _defaultSelection ??= Select(DefaultDevice);

    /// <summary>True when the bytes start with the song tag's prefix (<c>HMI-MIDISONG</c>).</summary>
    public static bool IsHmi(ReadOnlySpan<byte> bytes)
    {
        return bytes.Length >= SongTagBytes.Length && bytes[..SongTagBytes.Length].SequenceEqual(SongTagBytes);
    }

    /// <summary>True for a <c>.HMI</c> name.</summary>
    public static bool IsHmiFileName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return name.EndsWith(".HMI", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Converts a tick count to seconds at the song's timer rate.</summary>
    public double TicksToSeconds(long ticks)
    {
        return ticks / (double)TimerRateHz;
    }

    /// <summary>
    ///     The tracks that play on a driver of type <paramref name="device" />: those with a device list entry that
    ///     matches it (<see cref="HmiTrack.DeviceMatches" />; FALL.EXE drops the rest at track init,
    ///     <c>sub_b23c1</c>). Every MIDI.BSA track names A000, A002 and A00A; under A000, A001 or A008, TEST.HMI
    ///     drops its two FM-only tracks, 2 and 11, and under A002 or A009 its two A000/A00A-only tracks, 5 and 12.
    ///     <para>
    ///         The end tick is the last <c>FF 2F</c> over the kept tracks. The global loop is the first
    ///         <c>FE 15</c> in play order (tick, then track index, then stream position) and the branch point its
    ///         id names in its own track's branch table, as the engine's branch looks it up; it is null without
    ///         an <c>FE 15</c> (FOLK3.HMI) or when that table holds no such id (no shipped song).
    ///     </para>
    /// </summary>
    public HmiSelection Select(ushort device)
    {
        var kept = new List<HmiTrack>();
        var dropped = new List<HmiTrack>();
        foreach (var track in Tracks)
        {
            (track.PlaysOn(device) ? kept : dropped).Add(track);
        }

        var endTick = kept.Count == 0 ? 0 : kept.Max(static t => t.EndTick);
        return new HmiSelection(device, kept, dropped, endTick, FindGlobalLoop(kept));
    }

    /// <summary>
    ///     Converts the song to a format 0 standard MIDI file of what FALL.EXE sends a driver of type
    ///     <paramref name="device" /> at master volume <paramref name="masterVolume" />, its global loop played as
    ///     <paramref name="loop" /> asks (<see cref="HmiLoopExport.Once" /> when null: the intro and one pass; see
    ///     <see cref="HmiMidiConverter" />).
    /// </summary>
    public byte[] ToStandardMidi(ushort device = DefaultDevice, int masterVolume = HmiPlayer.DefaultMasterVolume,
        HmiLoopExport? loop = null)
    {
        return HmiMidiConverter.Convert(this, device, masterVolume, loop).Bytes;
    }

    /// <summary>The declared tempo for display: "120 BPM", or "144 entries from 65 BPM", or "none".</summary>
    public string DescribeDeclaredTempo()
    {
        var culture = CultureInfo.InvariantCulture;
        return TempoMap.Count switch
        {
            0 => "none",
            1 => string.Create(culture, $"{TempoMap[0].Bpm} BPM"),
            _ => string.Create(culture, $"{TempoMap.Count} entries from {TempoMap[0].Bpm} BPM")
        };
    }

    /// <summary>The declared meter for display: "4 beats per bar", or "2 entries from 0.5 beats per bar", or "none".</summary>
    public string DescribeDeclaredMeter()
    {
        var culture = CultureInfo.InvariantCulture;
        if (MeterMap.Count == 0)
        {
            return "none";
        }

        var beats = MeterMap[0].BeatsPerBar.ToString("0.####", culture);
        return MeterMap.Count == 1
            ? string.Create(culture, $"{beats} beats per bar")
            : string.Create(culture, $"{MeterMap.Count} entries from {beats} beats per bar");
    }

    /// <summary>Parses and decodes one song file, throwing <see cref="InvalidDataException" /> on anything the summary lists.</summary>
    public static HmiFile Parse(ReadOnlyMemory<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var span = bytes.Span;
        if (!IsHmi(span))
        {
            throw new InvalidDataException($"{name} does not start with '{SongTag}'.");
        }

        if (span.Length < TrackTableOffset)
        {
            throw new InvalidDataException(
                $"{name}: {span.Length} bytes is shorter than the {TrackTableOffset}-byte song header.");
        }

        var tag = ReadTag(span[..32]);
        if (!span[..SongVersionTagBytes.Length].SequenceEqual(SongVersionTagBytes) ||
            span[SongVersionTagBytes.Length] != 0)
        {
            throw new InvalidDataException(
                $"{name}: the tag '{tag}' is not the NUL-terminated '{SongVersionTag}' FALL.EXE compares.");
        }

        var timerRate = BinaryPrimitives.ReadUInt16LittleEndian(span[TimerRateOffset..]);
        if (timerRate == 0)
        {
            throw new InvalidDataException($"{name} declares a timer rate of 0 Hz.");
        }

        var trackCount = BinaryPrimitives.ReadUInt16LittleEndian(span[TrackCountOffset..]);
        if (trackCount == 0)
        {
            throw new InvalidDataException($"{name} declares no tracks.");
        }

        var table = BinaryPrimitives.ReadUInt32LittleEndian(span[TrackTableField..]);
        if (table != TrackTableOffset)
        {
            throw new InvalidDataException(
                $"{name}: the track table offset at +0xE8 is 0x{table:X}, not 0x{TrackTableOffset:X}.");
        }

        // The track table, then the run-time table (one dword per track), then the tempo map.
        var runtimeTable = TrackTableOffset + 4 * trackCount;
        var tempoAt = runtimeTable + 4 * trackCount;
        if (tempoAt >= span.Length)
        {
            throw new InvalidDataException(
                $"{name}: {trackCount} track offsets and their run-time table do not fit in {span.Length} bytes.");
        }

        RequireField(span, RuntimeTableField, runtimeTable, name, "the run-time table (+0xF4)", "the track table");
        RequireField(span, TempoMapField, tempoAt, name, "the tempo map (+0xD6)", "the run-time table");
        var tempoMap = ReadTempoMap(span, tempoAt, name, out var meterAt);
        RequireField(span, MeterMapField, meterAt, name, "the meter map (+0xDA)", "the tempo map");
        var meterMap = ReadMeterMap(span, meterAt, name, out var firstTrackAt);

        var controllerMap = span.Slice(ControllerMapOffset, ControllerMapLength).ToArray();
        var slotCount = controllerMap.Count(static slot => slot != 0xFF);

        var offsets = new int[trackCount];
        for (var i = 0; i < trackCount; i++)
        {
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(span[(TrackTableOffset + i * 4)..]);
            if (offset + TrackTagBytes.Length > (uint)span.Length)
            {
                throw new InvalidDataException($"{name}: track {i} offset {offset} lies past the file.");
            }

            if (!span.Slice((int)offset, TrackTagBytes.Length).SequenceEqual(TrackTagBytes))
            {
                throw new InvalidDataException(
                    $"{name}: track {i} offset {offset} does not point at a '{TrackTag}' marker.");
            }

            if (i > 0 && offset <= (uint)offsets[i - 1])
            {
                throw new InvalidDataException($"{name}: track offsets are not ascending at track {i}.");
            }

            offsets[i] = (int)offset;
        }

        if (offsets[0] != firstTrackAt)
        {
            throw new InvalidDataException(
                $"{name}: track 0 starts at 0x{offsets[0]:X}, not at 0x{firstTrackAt:X} where the meter map ends.");
        }

        var tracks = new HmiTrack[trackCount];
        string? sourceName = null;
        for (var i = 0; i < trackCount; i++)
        {
            var end = i + 1 < trackCount ? offsets[i + 1] : span.Length;
            tracks[i] = ParseTrack(bytes, name, i, offsets[i], end, slotCount, out sourceName);
        }

        return new HmiFile
        {
            Name = name,
            Tag = tag,
            Tracks = tracks,
            TrackOffsets = offsets,
            PulsesPerQuarterNote = BinaryPrimitives.ReadUInt16LittleEndian(span[PulsesPerQuarterNoteOffset..]),
            TimerRateHz = timerRate,
            NoteOffSlots = BinaryPrimitives.ReadUInt16LittleEndian(span[NoteOffSlotsOffset..]),
            TempoMap = tempoMap,
            MeterMap = meterMap,
            ControllerSlotMap = controllerMap,
            SourceName = sourceName
        };
    }

    private static void RequireField(ReadOnlySpan<byte> span, int field, int expected, string name, string what,
        string after)
    {
        var actual = BinaryPrimitives.ReadUInt32LittleEndian(span[field..]);
        if (actual != (uint)expected)
        {
            throw new InvalidDataException(
                $"{name}: {what} is at 0x{actual:X}, not at 0x{expected:X} right after {after}.");
        }
    }

    private static List<HmiTempoEntry> ReadTempoMap(ReadOnlySpan<byte> span, int at, string name, out int end)
    {
        var count = span[at];
        end = count == 0 ? at + 1 : at + 1 + 8 * count;
        if (end > span.Length)
        {
            throw new InvalidDataException($"{name}: the {count}-entry tempo map at 0x{at:X} runs past the file.");
        }

        var entries = new List<HmiTempoEntry>(count);
        if (count == 0)
        {
            return entries;
        }

        // u8 count, a skipped u32, the first BPM, then (length, BPM) pairs: 1 + 8 x count bytes.
        var bpm = BinaryPrimitives.ReadUInt32LittleEndian(span[(at + 5)..]);
        for (var k = 1; k < count; k++)
        {
            var length = BinaryPrimitives.ReadUInt32LittleEndian(span[(at + 1 + 8 * k)..]);
            entries.Add(new HmiTempoEntry(bpm, length));
            bpm = BinaryPrimitives.ReadUInt32LittleEndian(span[(at + 5 + 8 * k)..]);
        }

        entries.Add(new HmiTempoEntry(bpm, null));
        return entries;
    }

    private static List<HmiMeterEntry> ReadMeterMap(ReadOnlySpan<byte> span, int at, string name, out int end)
    {
        if (at >= span.Length)
        {
            throw new InvalidDataException($"{name}: the meter map at 0x{at:X} lies past the file.");
        }

        var count = span[at];
        end = at + 1 + 8 * count;
        if (end > span.Length)
        {
            throw new InvalidDataException($"{name}: the {count}-entry meter map at 0x{at:X} runs past the file.");
        }

        var entries = new List<HmiMeterEntry>(count);
        for (var k = 0; k < count; k++)
        {
            entries.Add(new HmiMeterEntry(
                BinaryPrimitives.ReadUInt32LittleEndian(span[(at + 1 + 8 * k)..]),
                BinaryPrimitives.ReadUInt32LittleEndian(span[(at + 5 + 8 * k)..])));
        }

        return entries;
    }

    /// <summary>
    ///     Reads one track's header structures and decodes its events. <paramref name="sourceName" /> is the
    ///     name trailer when this is the last track and the file carries one.
    /// </summary>
    private static HmiTrack ParseTrack(ReadOnlyMemory<byte> bytes, string name, int index, int offset, int end,
        int slotCount, out string? sourceName)
    {
        var context = new TrackContext(bytes, name, index, end);
        var length = end - offset;
        if (length < TrackHeaderLength)
        {
            throw context.Fail(offset, $"the {length}-byte track is shorter than its 0xA9-byte header");
        }

        var track = bytes.Span.Slice(offset, length);
        var storedIndex = BinaryPrimitives.ReadUInt16LittleEndian(track[TrackIndexOffset..]);
        if (storedIndex != index)
        {
            throw context.Fail(offset, $"the header's index (+0x47) is {storedIndex}, not its table position");
        }

        var channel = BinaryPrimitives.ReadUInt16LittleEndian(track[TrackChannelOffset..]);
        if (channel > 15)
        {
            throw context.Fail(offset, $"the header's channel (+0x79) is {channel}, outside 0 to 15");
        }

        var devices = new List<ushort>(MaxDevices);
        for (var k = 0; k < MaxDevices; k++)
        {
            var device = BinaryPrimitives.ReadUInt16LittleEndian(track[(TrackDevicesOffset + 2 * k)..]);
            if (device == 0)
            {
                break;
            }

            devices.Add(device);
        }

        var bitmap = new uint[8];
        for (var k = 0; k < bitmap.Length; k++)
        {
            bitmap[k] = BinaryPrimitives.ReadUInt32LittleEndian(track[(TrackBitmapOffset + 4 * k)..]);
        }

        // The data starts where the last of the state array, the name block and the branch table ends.
        var stateOffset = BinaryPrimitives.ReadUInt32LittleEndian(track[TrackStateOffset..]);
        var expectedData = (long)stateOffset + slotCount;
        if (expectedData > length)
        {
            throw context.Fail(offset,
                $"the {slotCount}-slot state array at +0x{stateOffset:X} (+0x7D) runs past the track");
        }

        var trackName = ReadNameBlock(context, offset, ref expectedData);
        var branchTable = ReadBranchTable(context, offset, ref expectedData);
        var dataOffset = BinaryPrimitives.ReadUInt32LittleEndian(track[TrackDataOffset..]);
        if (dataOffset != expectedData)
        {
            throw context.Fail(offset,
                $"the event data (+0x57) starts at +0x{dataOffset:X}, not at +0x{expectedData:X} where the last " +
                "of the state array, name block and branch table ends");
        }

        var events = DecodeEvents(context, offset, (int)dataOffset, out sourceName);
        foreach (var entry in branchTable)
        {
            var target = offset + entry.Offset;
            if (!events.Exists(e => e.Kind == HmiEventKind.BranchPoint && e.Offset == target && e.BranchId == entry.Id))
            {
                throw context.Fail(target,
                    $"the branch table entry for id 0x{(ushort)entry.Id:X4} does not land on an FE 10 with that id");
            }
        }

        return new HmiTrack
        {
            Index = index,
            Offset = offset,
            Bytes = bytes.Slice(offset, length),
            Channel = channel,
            Devices = devices,
            Name = trackName,
            BranchTable = branchTable,
            DataOffset = (int)dataOffset,
            InstrumentBitmap = bitmap,
            InitialState = track.Slice((int)stateOffset, slotCount).ToArray(),
            EventCountField = BinaryPrimitives.ReadUInt16LittleEndian(track[TrackEventCountOffset..]),
            Events = events
        };
    }

    /// <summary>The name block at <c>+0x4B</c> (0 = none): a u8 count, then a u8 length and that many bytes per name.</summary>
    private static string? ReadNameBlock(TrackContext context, int offset, ref long expectedData)
    {
        var track = context.Bytes.Span[offset..context.End];
        var at = BinaryPrimitives.ReadUInt32LittleEndian(track[TrackNameOffset..]);
        if (at == 0)
        {
            return null;
        }

        if (at >= track.Length)
        {
            throw context.Fail(offset, $"the name block (+0x4B) at +0x{at:X} lies past the track");
        }

        var position = (int)at;
        var count = track[position++];
        var names = new List<string>(count);
        for (var k = 0; k < count; k++)
        {
            var nameLength = position < track.Length ? track[position] : -1;
            if (nameLength < 0 || position + 1 + nameLength > track.Length)
            {
                throw context.Fail(offset + position, "the name block runs past the track");
            }

            names.Add(Encoding.Latin1.GetString(track.Slice(position + 1, nameLength)));
            position += 1 + nameLength;
        }

        expectedData = Math.Max(expectedData, position);
        return string.Join(", ", names);
    }

    /// <summary>The branch table at <c>+0x63</c> (0 = none): a u8 count, then an i16 id and a u32 track offset per entry.</summary>
    private static List<HmiBranchEntry> ReadBranchTable(TrackContext context, int offset, ref long expectedData)
    {
        var track = context.Bytes.Span[offset..context.End];
        var entries = new List<HmiBranchEntry>();
        var at = BinaryPrimitives.ReadUInt32LittleEndian(track[TrackBranchTableOffset..]);
        if (at == 0)
        {
            return entries;
        }

        if (at >= track.Length)
        {
            throw context.Fail(offset, $"the branch table (+0x63) at +0x{at:X} lies past the track");
        }

        var count = track[(int)at];
        var tableEnd = (int)at + 1 + 6 * count;
        if (tableEnd > track.Length)
        {
            throw context.Fail(offset, $"the {count}-entry branch table at +0x{at:X} runs past the track");
        }

        for (var k = 0; k < count; k++)
        {
            var entryAt = (int)at + 1 + 6 * k;
            var id = BinaryPrimitives.ReadInt16LittleEndian(track[entryAt..]);
            var target = BinaryPrimitives.ReadUInt32LittleEndian(track[(entryAt + 2)..]);
            if (target >= track.Length)
            {
                throw context.Fail(offset + entryAt,
                    $"the branch table entry for id 0x{(ushort)id:X4} names +0x{target:X}, past the track");
            }

            entries.Add(new HmiBranchEntry(id, (int)target));
        }

        expectedData = Math.Max(expectedData, tableEnd);
        return entries;
    }

    /// <summary>Walks a track's events straight through, from its first delta to its <c>FF 2F</c> and the bytes after it.</summary>
    private static List<HmiEvent> DecodeEvents(TrackContext context, int offset, int dataOffset,
        out string? sourceName)
    {
        var span = context.Bytes.Span;
        var events = new List<HmiEvent>();
        var position = offset + dataOffset;
        var tick = ReadVariableLength(context, ref position);
        var running = span[offset + TrackInitialStatusOffset];
        while (true)
        {
            if (position >= context.End)
            {
                throw context.Fail(position, "the track ends before its FF 2F");
            }

            var first = span[position];
            var hasStatus = first >= 0x80;
            if (hasStatus)
            {
                running = first;
            }

            var decoded = DecodeEvent(context, position, running, hasStatus, tick);
            events.Add(decoded);
            position += decoded.Length;
            if (decoded.Kind == HmiEventKind.EndOfTrack)
            {
                sourceName = ReadTrailer(context, position);
                return events;
            }

            tick += ReadVariableLength(context, ref position);
        }
    }

    private static HmiEvent DecodeEvent(TrackContext context, int position, byte status, bool hasStatus, long tick)
    {
        if (status < 0x80)
        {
            throw context.Fail(position,
                $"an event with no status (the running status is 0x{status:X2}), which FALL.EXE dispatches without advancing");
        }

        var high = status & 0xF0;
        if (high == 0x80)
        {
            throw context.Fail(position, "an 8n note-off, on which FALL.EXE freezes the track");
        }

        if (high == 0x90)
        {
            return DecodeNoteOn(context, position, status, hasStatus, tick);
        }

        if (high != 0xF0)
        {
            var (kind, dataBytes) = high switch
            {
                0xA0 => (HmiEventKind.PolyAftertouch, 2),
                0xB0 => (HmiEventKind.Controller, 2),
                0xC0 => (HmiEventKind.ProgramChange, 1),
                0xD0 => (HmiEventKind.ChannelPressure, 1),
                _ => (HmiEventKind.PitchBend, 2)
            };
            var data = position + (hasStatus ? 1 : 0);
            context.Require(data + dataBytes, position, $"a 0x{status:X2} event");
            var span = context.Bytes.Span;
            return new HmiEvent
            {
                Tick = tick, Offset = position, Kind = kind, Status = status, HasStatusByte = hasStatus,
                Length = data + dataBytes - position, Data1 = span[data],
                Data2 = dataBytes == 2 ? span[data + 1] : (byte)0
            };
        }

        return status switch
        {
            0xF0 => DecodeSysEx(context, position, hasStatus, tick),
            0xFF => DecodeEndOfTrack(context, position, hasStatus, tick),
            0xFE when hasStatus => DecodeFeEvent(context, position, tick),
            0xFE => throw context.Fail(position,
                "an FE event reached by running status; FALL.EXE reads FE fields from the status byte"),
            _ => throw context.Fail(position,
                $"status 0x{status:X2}, which FALL.EXE dispatches without advancing (it loses sync)")
        };
    }

    /// <summary>A note-on: note, velocity, then a VLQ duration.</summary>
    private static HmiEvent DecodeNoteOn(TrackContext context, int position, byte status, bool hasStatus, long tick)
    {
        var data = position + (hasStatus ? 1 : 0);
        context.Require(data + 2, position, "a note-on");
        var durationAt = data + 2;
        var duration = ReadVariableLength(context, ref durationAt);
        var span = context.Bytes.Span;
        return new HmiEvent
        {
            Tick = tick, Offset = position, Kind = HmiEventKind.NoteOn, Status = status, HasStatusByte = hasStatus,
            Length = durationAt - position, Data1 = span[data], Data2 = span[data + 1], Duration = (int)duration
        };
    }

    /// <summary>A SysEx: a u32 little-endian length, then the payload, which the engine sends without the F0.</summary>
    private static HmiEvent DecodeSysEx(TrackContext context, int position, bool hasStatus, long tick)
    {
        var data = position + (hasStatus ? 1 : 0);
        context.Require(data + 4, position, "a SysEx length");
        var length = BinaryPrimitives.ReadUInt32LittleEndian(context.Bytes.Span[data..]);
        context.Require(data + 4 + (long)length, position, "a SysEx payload");
        return new HmiEvent
        {
            Tick = tick, Offset = position, Kind = HmiEventKind.SysEx, Status = 0xF0, HasStatusByte = hasStatus,
            Length = data + 4 + (int)length - position, Payload = context.Bytes.Slice(data + 4, (int)length)
        };
    }

    /// <summary><c>FF 2F</c>; any other FF freezes the engine's track and is refused.</summary>
    private static HmiEvent DecodeEndOfTrack(TrackContext context, int position, bool hasStatus, long tick)
    {
        var data = position + (hasStatus ? 1 : 0);
        context.Require(data + 1, position, "a meta event");
        var type = context.Bytes.Span[data];
        if (type != 0x2F)
        {
            throw context.Fail(position,
                $"FF {type:X2}, a meta event other than FF 2F, on which FALL.EXE freezes the track");
        }

        return new HmiEvent
        {
            Tick = tick, Offset = position, Kind = HmiEventKind.EndOfTrack, Status = 0xFF, HasStatusByte = hasStatus,
            Length = data + 1 - position
        };
    }

    /// <summary>An <c>FE</c> event, whose fields sit at fixed offsets from the FE byte (<c>jt_a8256</c>, subtype minus 0x10).</summary>
    private static HmiEvent DecodeFeEvent(TrackContext context, int position, long tick)
    {
        var span = context.Bytes.Span;
        context.Require(position + 2, position, "an FE event");
        var subtype = span[position + 1];
        var length = subtype switch
        {
            0x10 => position + 5 <= context.End ? 9 + span[position + 4] : 5,
            0x11 or 0x15 => 8,
            0x12 or 0x14 or 0x16 => 4,
            0x13 => 12,
            _ => throw context.Fail(position,
                $"FE {subtype:X2}, a subtype outside 0x10 to 0x16, on which FALL.EXE loses sync")
        };
        context.Require(position + length, position, $"an FE {subtype:X2} event");

        // Every FE event is at least 4 bytes, so the id field at +2 is inside it even where unused.
        var id = BinaryPrimitives.ReadInt16LittleEndian(span[(position + 2)..]);
        return subtype switch
        {
            0x10 => new HmiEvent
            {
                Tick = tick, Offset = position, Kind = HmiEventKind.BranchPoint, Status = 0xFE, HasStatusByte = true,
                Length = length, BranchId = id, Payload = context.Bytes.Slice(position + 5, length - 9),
                BeatPosition = ReadWord(span, position + length - 4)
            },
            0x11 => new HmiEvent
            {
                Tick = tick, Offset = position, Kind = HmiEventKind.LocalBranch, Status = 0xFE, HasStatusByte = true,
                Length = length, BranchId = id, Target = ReadWord(span, position + 4)
            },
            0x12 or 0x14 => new HmiEvent
            {
                Tick = tick, Offset = position,
                Kind = subtype == 0x12 ? HmiEventKind.LoopStart : HmiEventKind.GlobalLoopStart, Status = 0xFE,
                HasStatusByte = true, Length = length, Counter = span[position + 2], InitialCount = span[position + 3]
            },
            0x13 => new HmiEvent
            {
                Tick = tick, Offset = position, Kind = HmiEventKind.LoopEnd, Status = 0xFE, HasStatusByte = true,
                Length = length, BranchId = id, Target = ReadWord(span, position + 4),
                CounterOffset = ReadWord(span, position + 8)
            },
            0x15 => new HmiEvent
            {
                Tick = tick, Offset = position, Kind = HmiEventKind.GlobalLoopEnd, Status = 0xFE, HasStatusByte = true,
                Length = length, BranchId = id, CounterOffset = ReadWord(span, position + 4)
            },
            _ => new HmiEvent
            {
                Tick = tick, Offset = position, Kind = HmiEventKind.GlobalBranch, Status = 0xFE, HasStatusByte = true,
                Length = length, BranchId = id
            }
        };
    }

    private static uint ReadWord(ReadOnlySpan<byte> span, int at)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(span[at..]);
    }

    /// <summary>
    ///     The bytes after <c>FF 2F</c>: exactly one <c>00</c> (never read by the engine), then the next track,
    ///     or, after the last track, the end of the file or the 16-byte source name.
    /// </summary>
    private static string? ReadTrailer(TrackContext context, int position)
    {
        var span = context.Bytes.Span;
        if (position >= context.End || span[position] != 0)
        {
            throw context.Fail(position, "FF 2F is not followed by its 00 byte");
        }

        var rest = context.End - (position + 1);
        if (rest == 0)
        {
            return null;
        }

        var atEndOfFile = context.End == span.Length;
        if (atEndOfFile && rest == SourceNameLength)
        {
            var trailer = span.Slice(position + 1, SourceNameLength);
            var nul = trailer.IndexOf((byte)0);
            return Encoding.Latin1.GetString(nul < 0 ? trailer : trailer[..nul]);
        }

        throw context.Fail(position + 1, atEndOfFile
            ? $"{rest} bytes follow FF 2F 00 at the end of the file, where only the {SourceNameLength}-byte source name may"
            : $"{rest} bytes lie between FF 2F 00 and the next track");
    }

    /// <summary>A VLQ as FALL.EXE's <c>sub_a8842</c> reads it (7-bit groups, most significant first), refused past 4 bytes.</summary>
    private static long ReadVariableLength(TrackContext context, ref int position)
    {
        var span = context.Bytes.Span;
        var start = position;
        long value = 0;
        for (var i = 0; i < MaxVariableLengthBytes; i++)
        {
            if (position >= context.End)
            {
                throw context.Fail(start, "the track ends inside a variable-length quantity");
            }

            var next = span[position++];
            value = (value << 7) | (next & 0x7Fu);
            if ((next & 0x80) == 0)
            {
                return value;
            }
        }

        throw context.Fail(start, "a variable-length quantity runs past 4 bytes");
    }

    private static HmiGlobalLoop? FindGlobalLoop(List<HmiTrack> tracks)
    {
        HmiTrack? loopTrack = null;
        HmiEvent? loopEnd = null;
        var loopEventIndex = -1;
        foreach (var track in tracks)
        {
            for (var i = 0; i < track.Events.Count; i++)
            {
                var candidate = track.Events[i];
                if (candidate.Kind != HmiEventKind.GlobalLoopEnd)
                {
                    continue;
                }

                if (loopEnd is null || candidate.Tick < loopEnd.Tick)
                {
                    loopTrack = track;
                    loopEnd = candidate;
                    loopEventIndex = i;
                }

                break;
            }
        }

        if (loopTrack is null || loopEnd is null)
        {
            return null;
        }

        foreach (var entry in loopTrack.BranchTable)
        {
            if (entry.Id != loopEnd.BranchId)
            {
                continue;
            }

            var target = loopTrack.Offset + entry.Offset;
            var start = loopTrack.Events.First(e => e.Kind == HmiEventKind.BranchPoint && e.Offset == target);
            return new HmiGlobalLoop(loopEnd.BranchId, start.Tick, loopEnd.Tick, loopTrack.Index, loopEventIndex);
        }

        return null;
    }

    private static string ReadTag(ReadOnlySpan<byte> bytes)
    {
        var end = bytes.IndexOf((byte)0);
        return Encoding.ASCII.GetString(end < 0 ? bytes : bytes[..end]).TrimEnd();
    }

    /// <summary>What every decode step of one track needs: the file, the names for messages and the track's end.</summary>
    private readonly record struct TrackContext(ReadOnlyMemory<byte> Bytes, string Name, int Index, int End)
    {
        /// <summary>Throws unless an element that ends at <paramref name="elementEnd" /> fits before the track's end.</summary>
        public void Require(long elementEnd, int position, string what)
        {
            if (elementEnd > End)
            {
                throw Fail(position, $"the track ends inside {what}");
            }
        }

        /// <summary>The refusal for this track at a file offset.</summary>
        public InvalidDataException Fail(long offset, string message)
        {
            return new InvalidDataException($"{Name} track {Index} at 0x{offset:X}: {message}.");
        }
    }
}

/// <summary>One tempo map entry: a BPM and, for every entry but the last, its segment length.</summary>
/// <param name="Bpm">Beats per minute.</param>
/// <param name="SegmentLength">
///     The segment's length; null for the last entry. FALL.EXE's code consumes it in timer ticks, but the data
///     behaves as beat ticks, and all 16 songs with 3 or more entries carry a second length above 10^8: only the
///     engine's position query reads it, and Daggerfall never calls that.
/// </param>
internal readonly record struct HmiTempoEntry(uint Bpm, uint? SegmentLength);

/// <summary>One meter map entry.</summary>
/// <param name="Position">Where the meter starts, in the declared beat ticks.</param>
/// <param name="BeatsPerBarFixed">Beats per bar as 16.16 fixed point (0x8000, half a beat, opens the meter map of 32 songs).</param>
internal readonly record struct HmiMeterEntry(uint Position, uint BeatsPerBarFixed)
{
    /// <summary>Beats per bar.</summary>
    public double BeatsPerBar => BeatsPerBarFixed / 65536.0;
}

/// <summary>The tracks one device plays and the timing they give (see <see cref="HmiFile.Select" />).</summary>
/// <param name="Device">The device id the selection is for.</param>
/// <param name="Tracks">The tracks whose device list names it, in index order.</param>
/// <param name="DroppedTracks">The others.</param>
/// <param name="EndTick">The last <c>FF 2F</c> tick over <paramref name="Tracks" />; 0 when none is kept.</param>
/// <param name="Loop">The global loop, or null.</param>
internal sealed record HmiSelection(
    ushort Device,
    IReadOnlyList<HmiTrack> Tracks,
    IReadOnlyList<HmiTrack> DroppedTracks,
    long EndTick,
    HmiGlobalLoop? Loop);

/// <summary>
///     A song's global loop: FALL.EXE plays every track straight through to the <c>FE 15</c>, then jumps every
///     track back to its branch point with <paramref name="BranchId" />, forever (each counter is 0xFF).
/// </summary>
/// <param name="BranchId">The branch id the <c>FE 15</c> names.</param>
/// <param name="StartTick">The tick of the branch point (<c>FE 10</c>) with that id in the FE 15's track.</param>
/// <param name="EndTick">The tick of the <c>FE 15</c>.</param>
/// <param name="TrackIndex">The track holding the <c>FE 15</c>.</param>
/// <param name="EventIndex">The <c>FE 15</c>'s position in that track's events.</param>
internal sealed record HmiGlobalLoop(short BranchId, long StartTick, long EndTick, int TrackIndex, int EventIndex);
