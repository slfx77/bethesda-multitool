namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     What an HMI track event is, as FALL.EXE's dispatcher (<c>sub_a77eb</c>, 1.07) treats it. The <c>FE</c>
///     events are HMI's own: their subtype (the byte after <c>FE</c>) selects the handler through the jump table
///     at <c>jt_a8256</c>, and each kind keeps its subtype here (12 and 14 are distinct kinds although the
///     engine runs one handler for both).
/// </summary>
internal enum HmiEventKind
{
    /// <summary><c>9n</c>: note, velocity, then a VLQ duration. The stream holds no note-off at all.</summary>
    NoteOn,

    /// <summary><c>An</c>: note, pressure.</summary>
    PolyAftertouch,

    /// <summary><c>Bn</c>: controller, value. Controllers 103 to 108 and 119 are consumed by the engine.</summary>
    Controller,

    /// <summary><c>Cn</c>: program.</summary>
    ProgramChange,

    /// <summary><c>Dn</c>: pressure.</summary>
    ChannelPressure,

    /// <summary><c>En</c>: LSB, MSB.</summary>
    PitchBend,

    /// <summary><c>F0</c>: a u32 little-endian length, then the payload the engine hands the driver (no <c>F0</c>).</summary>
    SysEx,

    /// <summary><c>FE 10</c>: a branch point. Id, restore-pair byte count, the pairs, a u32 beat position.</summary>
    BranchPoint,

    /// <summary><c>FE 11</c>: a local branch. Id, u32 target.</summary>
    LocalBranch,

    /// <summary><c>FE 12</c>: a loop start. Counter byte, reset value.</summary>
    LoopStart,

    /// <summary><c>FE 13</c>: a loop end. Id, u32 target, u32 counter offset.</summary>
    LoopEnd,

    /// <summary><c>FE 14</c>: a global loop start. Counter byte, reset value.</summary>
    GlobalLoopStart,

    /// <summary><c>FE 15</c>: a global loop end. Id, u32 counter offset.</summary>
    GlobalLoopEnd,

    /// <summary><c>FE 16</c>: a global branch. Id.</summary>
    GlobalBranch,

    /// <summary><c>FF 2F</c>: end of track. No delta follows it.</summary>
    EndOfTrack
}

/// <summary>
///     One decoded HMI track event at its absolute tick (one tick = 1/120 s, the song's timer rate). Which fields
///     carry meaning depends on <see cref="Kind" />; the others stay at their defaults.
/// </summary>
internal sealed class HmiEvent
{
    /// <summary>Absolute tick: the sum of every delta before the event, the first one included.</summary>
    public required long Tick { get; init; }

    /// <summary>File offset of the event's first byte: its status byte, or its first data byte under running status.</summary>
    public required int Offset { get; init; }

    /// <summary>What the event is.</summary>
    public required HmiEventKind Kind { get; init; }

    /// <summary>The status the engine dispatched on: the stream's own byte, or the running status it repeated.</summary>
    public required byte Status { get; init; }

    /// <summary>True when the event carries its status byte; false under running status.</summary>
    public required bool HasStatusByte { get; init; }

    /// <summary>Bytes the event occupies, its status byte (when present) included and the delta after it excluded.</summary>
    public required int Length { get; init; }

    /// <summary>
    ///     First data byte of a channel message: the note (note-on, poly aftertouch), the controller, the program,
    ///     the pressure, or the pitch bend's LSB.
    /// </summary>
    public byte Data1 { get; init; }

    /// <summary>Second data byte: the velocity, the pressure, the controller value, or the pitch bend's MSB.</summary>
    public byte Data2 { get; init; }

    /// <summary>A note-on's duration in ticks. FALL.EXE releases the note at tick + duration + 1.</summary>
    public int Duration { get; init; }

    /// <summary>The branch id of a branch point, a local branch, a loop end, a global loop end or a global branch.</summary>
    public short BranchId { get; init; }

    /// <summary>
    ///     A branch point's u32: a position in beat ticks at the song's declared 480 per quarter, not in timer
    ///     ticks (35 of 35 distinct retail values agree within 10% with the walked tick converted to beats).
    /// </summary>
    public uint BeatPosition { get; init; }

    /// <summary>The u32 target of a local branch or a loop end: an offset from the track header.</summary>
    public uint Target { get; init; }

    /// <summary>A loop end's or a global loop end's u32: the track offset of the loop counter byte it tests.</summary>
    public uint CounterOffset { get; init; }

    /// <summary>A loop start's counter byte (its <c>p[2]</c>).</summary>
    public byte Counter { get; init; }

    /// <summary>A loop start's reset value (its <c>p[3]</c>), copied into the counter when it plays; 0xFF repeats forever.</summary>
    public byte InitialCount { get; init; }

    /// <summary>A SysEx payload, or a branch point's restore bytes (controller, value pairs).</summary>
    public ReadOnlyMemory<byte> Payload { get; init; }

    /// <summary>The low nibble of the stream status. FALL.EXE ignores it and uses the track header's channel.</summary>
    public int StreamChannel => Status & 0x0F;

    /// <summary>True for a note-on, aftertouch, controller, program change, channel pressure or pitch bend.</summary>
    public bool IsChannelMessage => Kind is HmiEventKind.NoteOn or HmiEventKind.PolyAftertouch
        or HmiEventKind.Controller or HmiEventKind.ProgramChange or HmiEventKind.ChannelPressure
        or HmiEventKind.PitchBend;

    /// <summary>
    ///     A branch point's restore pairs: the engine replays each on a branch (0x68 program, 0x69 pitch-bend
    ///     MSB, 0x6A poly aftertouch, 0x6B channel pressure, anything else a controller). The restore byte count
    ///     is halved (<c>shr</c> in <c>sub_abe82</c>), so an odd count leaves its last byte unpaired.
    /// </summary>
    public IReadOnlyList<(byte Controller, byte Value)> GetRestorePairs()
    {
        var bytes = Payload.Span;
        var pairs = new (byte, byte)[Kind == HmiEventKind.BranchPoint ? bytes.Length / 2 : 0];
        for (var i = 0; i < pairs.Length; i++)
        {
            pairs[i] = (bytes[2 * i], bytes[2 * i + 1]);
        }

        return pairs;
    }
}
