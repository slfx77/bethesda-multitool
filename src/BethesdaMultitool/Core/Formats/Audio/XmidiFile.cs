using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     XMIDI (<c>.XMI</c>/<c>.XFM</c>) — the Miles/AIL sequencer format Arena ships its music in —
///     and its conversion to a standard MIDI file.
///     <para>
///         Clean-roomed from the published XMIDI description and measured against Arena's retail
///         corpus 2026-09-06: 33 <c>.XMI</c> entries in <c>GLOBAL.BSA</c>, every one
///         <c>FORM…XDIR</c> + <c>INFO</c> (sequence count 1) + <c>CAT …XMID</c> holding one
///         <c>FORM…XMID</c> with a <c>TIMB</c> and an <c>EVNT</c>; every <c>CAT</c> ends exactly on
///         EOF and every event stream walks within its chunk.
///     </para>
///     <para>
///         A <c>TIMB</c> chunk is a u16 LE entry count followed by one (patch, bank) byte pair per
///         entry, so it is exactly 2 + 2 x count bytes. Measured 2026-10-13 on all 175 XMIDI files
///         the Arena CD build, the v1.04 floppies and the Steam install carry (both
///         <c>GLOBAL.BSA</c>s, the Delta-V demo's <c>GLOBAL.BSA</c>, the NCAA demo's loose files and
///         <c>WINGAME.XFM</c>): every one tiles, with 1 to 23 entries. A chunk that does not is
///         refused rather than reported with a count it does not hold.
///     </para>
///     <para>
///         Three differences from SMF, each confirmed on that corpus:
///         <list type="number">
///             <item>
///                 A delay is a RUN of bytes below 0x80 whose values ADD — not a variable-length
///                 quantity. Runs of 1 byte dominate (19,815) but reach 9,398.
///             </item>
///             <item>
///                 <b>NOTE ON carries its duration and there are no NOTE OFF events at all</b> —
///                 measured 24,130 note-ons and ZERO note-offs. The converter has to schedule the
///                 releases itself.
///             </item>
///             <item>Events always carry a status byte; running status never appears.</item>
///         </list>
///     </para>
///     <para>
///         ⚠ <b>A tick is one 1/120 s interval, always; tempo metas never set the speed.</b> Read from Arena's AIL 2
///         XMIDI driver (GENMIDI.ADV) and emulated by an investigator and an independent verifier, 2026-10-16
///         (docs/formats/arena-xmidi-playback-20261016.md): the driver serves the sequence once per timer call at its
///         descriptor's 120 Hz (every XMIDI driver on the CD declares it) and schedules events only from delay bytes;
///         FF 51 only rescales a beat and bar counter the game never reads. On all 67 Arena files the emulated output
///         lands on call tick + 1, while reading the tempo metas lands 60 of NIGHT.XMI's 2,887 first-pass messages.
///         The conversion therefore writes division <see cref="TicksPerQuarterNote" /> with ONE tempo of
///         <see cref="MicrosecondsPerQuarter" /> at tick 0, so one XMIDI tick is one SMF tick at 120 a second, and
///         each source FF 51 becomes a text event naming its value (BMT's HMI path keeps consumed events the same
///         way). ⛔ The earlier reading here, that the source's 209 tempo events (30 to 240 BPM) must pass through at
///         division 60, mistimed 61 of the 67 files: 53 played their notes 0.604 to 2.365 times as long as the game
///         does, and 8 (ARABCITY, ARABTOWN, ARAB_VLG and VISION, both arrangements, whose only other tempo covers the
///         14 set-up ticks) started 58 ms early.
///     </para>
///     <para>
///         The loop (FOR = CC 116, NEXT = CC 117) is played as the driver plays it (<see cref="XmidiPlayer" />):
///         <see cref="XmidiLoopExport.Once" /> by default, which writes the intro and one pass of the loop.
///     </para>
/// </summary>
internal sealed class XmidiFile
{
    /// <summary>
    ///     Division written into the SMF header: 60 ticks a quarter, which the one tempo of
    ///     <see cref="MicrosecondsPerQuarter" /> makes <see cref="TicksPerSecond" /> ticks a second.
    /// </summary>
    public const int TicksPerQuarterNote = 60;

    /// <summary>
    ///     The driver's rate: one XMIDI tick is one serve call, and every XMIDI driver on the Arena CD declares 120 Hz
    ///     (ACD.EXE runs it from the real-time clock at 119.997 Hz on average, an interval of 2 or 3 RTC ticks).
    /// </summary>
    public const int TicksPerSecond = 120;

    /// <summary>The one tempo every conversion writes, at tick 0: 500,000 microseconds per quarter (120 BPM).</summary>
    public const int MicrosecondsPerQuarter = 500_000;

    private XmidiFile(string name, IReadOnlyList<XmidiSequence> sequences)
    {
        Name = name;
        Sequences = sequences;
    }

    /// <summary>Source file name, for messages.</summary>
    public string Name { get; }

    /// <summary>The sequences this file holds; Arena's are all single-sequence.</summary>
    public IReadOnlyList<XmidiSequence> Sequences { get; }

    /// <summary>True when the bytes open with the XMIDI container signature.</summary>
    public static bool IsXmidi(ReadOnlySpan<byte> bytes)
    {
        return bytes.Length >= 12
               && bytes[..4].SequenceEqual("FORM"u8)
               && bytes.Slice(8, 4).SequenceEqual("XDIR"u8);
    }

    /// <summary>True for a file name in the XMIDI family.</summary>
    public static bool IsXmidiFileName(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        var extension = Path.GetExtension(fileName);
        return extension.Equals(".xmi", StringComparison.OrdinalIgnoreCase)
               || extension.Equals(".xfm", StringComparison.OrdinalIgnoreCase)
               || extension.Equals(".xmid", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Seconds at <paramref name="ticks" /> driver ticks: ticks / <see cref="TicksPerSecond" />.</summary>
    public static double TicksToSeconds(long ticks)
    {
        return ticks / (double)TicksPerSecond;
    }

    /// <summary>Parses supported container chunks, refusing declared lengths outside their enclosing bounds.</summary>
    public static XmidiFile Parse(ReadOnlySpan<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!IsXmidi(bytes))
        {
            throw new InvalidDataException($"'{name}' does not open with an XMIDI FORM/XDIR header.");
        }

        var directoryLength = BinaryPrimitives.ReadUInt32BigEndian(bytes[4..]);
        if (directoryLength < 4 || directoryLength > (uint)(bytes.Length - 8))
        {
            throw new InvalidDataException($"'{name}' has an invalid directory length.");
        }

        var catalogue = 8 + (int)directoryLength + ((int)directoryLength & 1);
        if (catalogue > bytes.Length - 12 || !bytes.Slice(catalogue, 4).SequenceEqual("CAT "u8))
        {
            throw new InvalidDataException($"'{name}' has no CAT chunk after its {directoryLength}-byte directory.");
        }

        var catalogueLength = BinaryPrimitives.ReadUInt32BigEndian(bytes[(catalogue + 4)..]);
        if (catalogueLength < 4 || catalogueLength > (uint)(bytes.Length - catalogue - 8))
        {
            throw new InvalidDataException(
                $"'{name}' declares a {catalogueLength}-byte CAT that runs past its {bytes.Length} bytes.");
        }

        var catalogueEnd = catalogue + 8 + (int)catalogueLength;

        var sequences = new List<XmidiSequence>();
        var position = catalogue + 12;
        while (position + 8 <= catalogueEnd)
        {
            if (!bytes.Slice(position, 4).SequenceEqual("FORM"u8))
            {
                break;
            }

            var rawFormLength = BinaryPrimitives.ReadUInt32BigEndian(bytes[(position + 4)..]);
            if (rawFormLength < 4 || rawFormLength > (uint)(catalogueEnd - position - 8))
            {
                throw new InvalidDataException($"'{name}' has a FORM running past its CAT.");
            }

            var formLength = (int)rawFormLength;
            var formEnd = position + 8 + formLength;
            var inner = position + 12;
            int? timbreCount = null;
            while (inner + 8 <= formEnd)
            {
                var tag = bytes.Slice(inner, 4);
                var rawLength = BinaryPrimitives.ReadUInt32BigEndian(bytes[(inner + 4)..]);
                if (rawLength > (uint)(formEnd - inner - 8))
                {
                    throw new InvalidDataException($"'{name}' has a chunk running past its enclosing FORM.");
                }

                var length = (int)rawLength;

                if (tag.SequenceEqual("TIMB"u8))
                {
                    timbreCount = ReadTimbreCount(bytes.Slice(inner + 8, length), name);
                }

                if (tag.SequenceEqual("EVNT"u8))
                {
                    if (length > XmidiSequence.MaximumEventBytes)
                    {
                        throw new NotSupportedException($"'{name}' exceeds the XMIDI event-data limit.");
                    }

                    sequences.Add(new XmidiSequence(bytes.Slice(inner + 8, length).ToArray(), timbreCount));
                }

                inner += 8 + length + (length & 1);
            }

            position += 8 + formLength + (formLength & 1);
        }

        if (sequences.Count == 0)
        {
            throw new InvalidDataException($"'{name}' holds no EVNT event stream.");
        }

        return new XmidiFile(name, sequences);
    }

    /// <summary>A <c>TIMB</c> chunk's entry count, refused unless the chunk is exactly 2 + 2 x count bytes.</summary>
    private static int ReadTimbreCount(ReadOnlySpan<byte> chunk, string name)
    {
        var count = chunk.Length >= 2 ? BinaryPrimitives.ReadUInt16LittleEndian(chunk) : -1;
        if (count < 0 || chunk.Length != 2 + 2 * count)
        {
            throw new InvalidDataException(
                $"'{name}' has a {chunk.Length}-byte TIMB chunk that is not a u16 count and two bytes per entry.");
        }

        return count;
    }

    /// <summary>
    ///     Converts one sequence to a standard MIDI file (format 0) through <see cref="StandardMidiWriter" />, the writer
    ///     the HMI converter shares, playing its loop as <paramref name="export" /> asks
    ///     (<see cref="XmidiLoopExport.Once" /> when null).
    /// </summary>
    public byte[] ToStandardMidi(int sequenceIndex = 0, XmidiLoopExport? export = null)
    {
        return Convert(sequenceIndex, export).Bytes;
    }

    /// <summary>
    ///     <see cref="ToStandardMidi" />, with the playback the file was written from (where it ends and why).
    /// </summary>
    /// <exception cref="NotSupportedException">The counted loops unroll past <see cref="XmidiPlayer.MaximumPlayedEvents" /> events.</exception>
    public XmidiMidiConversion Convert(int sequenceIndex = 0, XmidiLoopExport? export = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sequenceIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(sequenceIndex, Sequences.Count);

        var choice = export ?? XmidiLoopExport.Once;
        var sequence = Sequences[sequenceIndex];
        var playback = XmidiPlayer.Play(sequence.ReadEvents(Name), choice, Name);
        var body = XmidiSequence.ToMidiTrack(Name, choice, playback);
        return new XmidiMidiConversion(StandardMidiWriter.WriteFormat0(TicksPerQuarterNote, body), playback);
    }
}

/// <summary>One XMIDI sequence converted to a standard MIDI file (see <see cref="XmidiFile.Convert" />).</summary>
/// <param name="Bytes">The format 0 file.</param>
/// <param name="Playback">What the driver played: the messages, where the export ends and why.</param>
internal sealed record XmidiMidiConversion(byte[] Bytes, XmidiPlayback Playback);
