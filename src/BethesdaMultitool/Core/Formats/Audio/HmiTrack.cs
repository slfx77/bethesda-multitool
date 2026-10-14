namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     One <c>HMI-MIDITRACK</c>: its 0xA9-byte header, the structures after it and its decoded event stream.
///     Header offsets are from the track's own start, as FALL.EXE's track init (<c>sub_a724f</c>, 1.07) turns
///     them into pointers.
///     <list type="bullet">
///         <item><c>+0x22</c>: an instrument-usage bitmap of 8 dwords (see <see cref="InstrumentBitmap" />).</item>
///         <item><c>+0x42</c>: the initial running status (0 on all 1,299 tracks of MIDI.BSA and TEST.HMI).</item>
///         <item><c>+0x47</c>: the index; <c>+0x49</c> the index + 1.</item>
///         <item><c>+0x4B</c>: the offset of a name block, 0 when there is none (only TEST.HMI has one).</item>
///         <item><c>+0x57</c>: the offset of the event data; <c>+0x5B</c> equals it.</item>
///         <item><c>+0x61</c>: a u16 equal to the event count minus 2 (see <see cref="EventCountField" />).</item>
///         <item><c>+0x63</c>: the offset of the branch table, 0 when there is none.</item>
///         <item>
///             <c>+0x79</c>: the logical channel; <c>+0x7B</c> the output channel, equal to it in every file and
///             rewritten at run time when the track claims a channel (<see cref="HmiPlayer" />).
///         </item>
///         <item><c>+0x7D</c>: the offset of the controller state array (0xA9), one byte per tracked slot.</item>
///         <item><c>+0x99</c>: up to 8 u16 device ids, ending at the first 0.</item>
///     </list>
/// </summary>
internal sealed class HmiTrack
{
    /// <summary>The track's index in its song (header <c>+0x47</c>, equal to its table position).</summary>
    public required int Index { get; init; }

    /// <summary>File offset of the track's <c>HMI-MIDITRACK</c> tag.</summary>
    public required int Offset { get; init; }

    /// <summary>The track's bytes: its header up to the next track, or to the end of the file for the last one.</summary>
    public required ReadOnlyMemory<byte> Bytes { get; init; }

    /// <summary>The track's byte length, header and trailer included.</summary>
    public int Length => Bytes.Length;

    /// <summary>
    ///     The logical channel (<c>+0x79</c>): the tracks sharing it form one channel group, which claims an output
    ///     channel from the driver's table when it first plays (<see cref="HmiPlayer" />); channel 9 always plays on
    ///     channel 9. The stream's own low nibble is ignored (it differs on 3,087 retail events, all CC 7 or CC 105
    ///     written with nibble 0).
    /// </summary>
    public required int Channel { get; init; }

    /// <summary>
    ///     The device ids this track is written for (<c>+0x99</c>). Every MIDI.BSA track lists A000, A002 and
    ///     A00A; TEST.HMI has device-specific tracks, named <c>[F]</c> (A002), <c>[G]</c> (A000) and <c>[U]</c> (A00A).
    ///     An entry is a device CLASS for the driver type: see <see cref="DeviceMatches" />.
    /// </summary>
    public required IReadOnlyList<ushort> Devices { get; init; }

    /// <summary>
    ///     The controller state array (<c>+0x7D</c>), one byte per tracked slot in slot order, 0xFF = never set
    ///     (all 9,264 bytes of MIDI.BSA and TEST.HMI are 0xFF). The engine updates it as events play, and a channel
    ///     claim replays every slot that is not 0xFF; the tracks of a channel group share their first track's array.
    /// </summary>
    public required IReadOnlyList<byte> InitialState { get; init; }

    /// <summary>
    ///     The name block's text (at <c>+0x4B</c>: a u8 count, then each name as a u8 length and its bytes), or
    ///     null without one. Read verbatim, trailing spaces included; several names are joined with ", ". The
    ///     engine converts the offset into a pointer and never reads it.
    /// </summary>
    public required string? Name { get; init; }

    /// <summary>The branch table (<c>+0x63</c>: a u8 count, then an i16 id and a u32 offset per entry), empty without one.</summary>
    public required IReadOnlyList<HmiBranchEntry> BranchTable { get; init; }

    /// <summary>Offset of the event data from the track start (<c>+0x57</c>): the end of the last header structure.</summary>
    public required int DataOffset { get; init; }

    /// <summary>
    ///     The 8 dwords at <c>+0x22</c>: dword <c>p &gt;&gt; 5</c> is 1 when program p is used, and on a channel-9
    ///     track dword <c>4 + (note &gt;&gt; 5)</c> is 1 when that note is used (1,286 of 1,286 retail tracks; a
    ///     one-bit-per-program reading fits 477). Used by the engine's digital-patch path only.
    /// </summary>
    public required IReadOnlyList<uint> InstrumentBitmap { get; init; }

    /// <summary>
    ///     The u16 at <c>+0x61</c>: the event count (FE and end of track included) minus 2, on all 1,299 tracks of
    ///     MIDI.BSA and TEST.HMI, i.e. every event but the two CC 105 claims. No decoded engine code reads it.
    /// </summary>
    public required int EventCountField { get; init; }

    /// <summary>The decoded events in stream order; the last is the end of track.</summary>
    public required IReadOnlyList<HmiEvent> Events { get; init; }

    /// <summary>The tick of the track's <c>FF 2F</c>.</summary>
    public long EndTick => Events[^1].Tick;

    /// <summary>The number of note-ons.</summary>
    public int NoteOnCount => Events.Count(static e => e.Kind == HmiEventKind.NoteOn);

    /// <summary>
    ///     True when FALL.EXE's track init keeps this track for a driver of type <paramref name="device" />: when an
    ///     entry of <see cref="Devices" /> matches it (<see cref="DeviceMatches" />).
    /// </summary>
    public bool PlaysOn(ushort device)
    {
        return Devices.Any(listed => DeviceMatches(listed, device));
    }

    /// <summary>
    ///     FALL.EXE's device check (<c>sub_b23c1</c>, 1.07 0xB241E to 0xB24B7, read and emulated): a listed A000 (the
    ///     General MIDI class) matches a driver of type A000, A001 (MPU-401, the Sound Canvas) or A008 (AWE32); a
    ///     listed A002 (the FM class) matches A002 (OPL2) or A009 (OPL3: Sound Blaster 16, Pro Audio Spectrum 16);
    ///     any other listed id matches only itself (A00A, the Gravis UltraSound). The rule is one-way: a listed A001
    ///     does not match an A000 driver. Driver names: SETUP.INI's [MIDI] list.
    /// </summary>
    public static bool DeviceMatches(ushort listed, ushort device)
    {
        return listed switch
        {
            0xA000 => device is 0xA000 or 0xA001 or 0xA008,
            0xA002 => device is 0xA002 or 0xA009,
            _ => listed == device
        };
    }
}

/// <summary>
///     One branch table entry: a branch id and the track offset of the <c>FE 10</c> branch point holding that id
///     (the engine adds the track base at entry + 2). Every entry must land on such an event.
/// </summary>
internal readonly record struct HmiBranchEntry(short Id, int Offset);
