using BethesdaMultitool.Core.Formats.Audio;

namespace BethesdaMultitool.Core.Media.Music;

/// <summary>
///     BMT's model of fmmidi.com, Daggerfall's FM (OPL2) MIDI driver (HMIMDRV.386 entry A002): the MIDI messages
///     FALL.EXE's HMI player hands it in, every OPL2 register write it makes out, in order, each with its song tick and
///     its place in that tick. ORIGINAL WORK (DESIGN.md R8): written from a reading of the driver
///     (TestOutput/re-batch-20261022/fm-driver-rules/REPORT.md, rules 1.1 to 1.13, verified; addresses are A002 image
///     offsets) through the validated Python prototype (TestOutput/music-fm-prototype-20261022, rules D1 to D15); no
///     driver code transliterated and no driver table embedded: the tables, the initial state and the instrument banks
///     come from the user's install (<see cref="HmiDriverImage" />, <see cref="AdlibBank" />).
///     <para>
///         <b>Validation.</b> The prototype, fed FMOVER_S's A002 stream (S1, master 128, passes:5), reproduces capture
///         E's DRO write for write through a stated model of DOSBox-X's capture filter on the first 36,305 writes (all
///         of the first 259 s), and on all 52,566 with the 17 messages of five song ticks the capture never shows
///         withheld; the verifier's emulation of the shipped driver equals it on all 52,552 capture writes and on
///         1,190,542 writes over the 59 FM-class songs. Its 157,536 raw writes for that stream are pinned here
///         (HmiOpl2DriverRetailTests). The rules capture E never exercised (<see cref="HmiOpl2DriverLogKey" />'s A2
///         keys) are [Read, not validated]: two readings of the listing agree on them, the game has not confirmed them.
///     </para>
///     <list type="bullet">
///         <item>
///             <b>D2 init</b> (0x1C35, 0x1CB4; report 1.12): 0x01 = 0x20 once; B0-B8 = 0x00 and BD = 0xC0, twice. 21
///             writes; 0x08 is never written.
///         </item>
///         <item>
///             <b>D3 banks</b> (fn4 0x60C): the first bank loaded is the melodic one, the second the drum one, each
///             converted at load (<see cref="AdlibBank" />); the melodic load sets program 0 on channels 0 to 8.
///         </item>
///         <item>
///             <b>D4 messages</b> (0x80D): 9n with velocity above 0 is a note-on; 9n with velocity 0 and 8n a note-off;
///             Bn a controller; Cn a program; En a pitch bend, MSB only (0x9B0..0x9DB). Anything else is ignored.
///         </item>
///         <item><b>D5 program</b> (0x17F9; 1.10): stored per channel; no write.</item>
///         <item>
///             <b>D6 voice</b> (0x1ED7..0x1F7B; 1.5): the lowest voice whose key slot is 0. With none free: the lowest
///             voice of the first channel 0 to 15 that holds a voice and never received a pitch bend (the bend flags
///             are never cleared); when every holding channel has bent, voice = the new channel mod 9. A taken voice is
///             keyed off first.
///         </item>
///         <item>
///             <b>D7 release-rate kill</b> (0xFCA..0x104C; 1.12): five times, carrier then modulator, 0x80 = the
///             shadow byte | 0x0F. The shadow of slots 16 to 21 is also the F-number-low shadow of voices 0 to 5, two
///             writers, the last one wins (a voice's frequency write, or the programming of the voice 6 to 8 owning
///             the slot).
///         </item>
///         <item>
///             <b>D8 instrument</b> (0x201E; 1.1): modulator 0x20, 0x40, 0x60, 0x80, C0 (feedback &lt;&lt; 1 |
///             connection, unmasked), modulator E0, carrier 0x20, 0x60, 0x80, E0; the carrier's 0x40 is written by D9.
///             Melodic notes take MELODIC.BNK[the channel's program], channel 9 takes DRUM.BNK[key].
///         </item>
///         <item>
///             <b>D9 level</b> (0x1091..0x1218, 0x23F1..0x257F; 1.2): x = ((((channel volume &lt;&lt; 7) / 127) x
///             velocity) &gt;&gt; 7) as a byte; V = the volume table's byte at x &gt;&gt; 1; TL = ((0x2000 - 2(64 -
///             V)(64 - T)) &gt;&gt; 7) | the KSL bits, T and KSL from the TL shadow saved at programming. The carrier
///             always; the modulator first and only when MELODIC.BNK[the channel's current program] has connection 1,
///             drums included. A CC 7 of 128 levels as 127 below velocity 128. V above 64 is refused: there the
///             note-on's and CC 7's forms of the rule differ, and no data byte of 128 or less reaches it.
///         </item>
///         <item>
///             <b>D10 frequency</b> (0x2227; 1.8): F = the frequency table's entry for key - 12 (drums: byte 2 of the
///             key's DRUM.BNK name entry); writes A0, B0 with the key bit clear, B0 with it set.
///         </item>
///         <item>
///             <b>D11 bend</b> (0x1A7D, 0x22E9; 1.6): after a melodic note-on on a channel that has bent (and the
///             global switch on), and on every voice of a channel a bend reaches: the down and up arithmetic with the
///             0x2CF octave branches, the up branch recomputing d from the new base.
///         </item>
///         <item>
///             <b>D12 key-off</b> (0x157B, 0x1F9E; 1.9): every voice whose key slot and channel match. With CC 64
///             non-zero, up to 32 note-offs per channel wait; the 33rd acts at once; CC 64 = 0 plays them last first.
///         </item>
///         <item>
///             <b>D13 controllers</b> (0x1846; 1.3, 1.4, 1.7): 7 sets the volume and re-levels the channel's sounding
///             voices; 64 sustain; 102 the bend range; 121 resets volume 127, sustain 0, bend 64, range 2, keeps the
///             bend flag and the queue, and sets VOICE number (channel) velocity 127 for channels 0 to 8 (the store
///             lands in the voice-velocity array); 123 keys off the channel's voices. Others (CC 11 among them) are
///             ignored.
///         </item>
///         <item>
///             <b>D14 pitch bend</b> (0x19BB): channel 9 ignored; MSB stored; flag set; D11 on sounding voices.
///         </item>
///     </list>
///     Refused (<see cref="NotSupportedException" />, never guessed): a table read outside the driver image, an
///     instrument record or name entry past its bank, a level whose volume byte exceeds 64, a channel message shorter
///     than its status needs, an image whose slot table names an operator past 21 or whose initial channel volume or
///     voice velocity exceeds a byte. The session assumption (report 1.13) is the receipt's: a render from a fresh
///     driver is exact only for the first song after the music starts (<see cref="HmiOpl2DriverLogKey.FirstSong" />).
/// </summary>
internal sealed class HmiOpl2Driver
{
    /// <summary>The tick of the driver's init writes, which come before the song.</summary>
    public const long BootTick = -1;

    /// <summary>The OPL2's voices.</summary>
    public const int Voices = 9;

    /// <summary>MIDI channels.</summary>
    public const int Channels = 16;

    /// <summary>The drum channel.</summary>
    public const int DrumChannel = 9;

    /// <summary>D7: the release-rate kill's repetitions per operator (fmmidi.com 0xFCA..0x104C).</summary>
    public const int KillRepetitions = 5;

    /// <summary>D12: note-offs a channel's sustain holds before one acts at once.</summary>
    public const int SustainQueueDepth = 32;

    /// <summary>D11: the F-number distance past which the bend arithmetic takes its octave branch.</summary>
    public const uint OctaveBranchThreshold = 0x2CF;

    private const int OperatorShadows = 22;
    private const int FrequencyShadowBase = 16;

    private readonly uint[] _bend = new uint[Channels];
    private readonly uint[] _bendFlag = new uint[Channels];
    private readonly uint[] _bendRange = new uint[Channels];
    private readonly byte[] _b0 = new byte[Voices];
    private readonly uint _bendSwitch;
    private readonly uint[] _channelVolume = new uint[Channels];
    private readonly List<(byte Key, byte Velocity)>[] _deferred = new List<(byte Key, byte Velocity)>[Channels];
    private readonly AdlibBank _drumSource;
    private readonly HmiDriverImage _image;
    private readonly int[] _keySlot = new int[Voices];
    private readonly AdlibBank _melodicSource;
    private readonly int[] _midiChannel = new int[Voices];
    private readonly uint[] _program = new uint[Channels];
    private readonly byte[] _shadow40 = new byte[OperatorShadows];
    private readonly byte[] _shadow80 = new byte[FrequencyShadowBase + Voices];
    private readonly byte[] _slot = new byte[2 * Voices];
    private readonly uint[] _sustain = new uint[Channels];
    private readonly VolumeSource[] _volumeSource = new VolumeSource[Channels];
    private readonly uint[] _voiceVelocity = new uint[Voices];
    private readonly List<OplWrite> _writes = [];
    private byte _bd;
    private bool _booted;
    private AdlibBank? _drum;
    private int _indexInTick;
    private int _loads;
    private AdlibBank? _melodic;
    private long _tick = long.MinValue;
    private CancellationToken _cancellationToken;
    private int _maximumWrites = int.MaxValue;

    /// <summary>A fresh driver (D1): the image's initial state, nothing loaded, nothing written.</summary>
    public HmiOpl2Driver(HmiDriverImage image, AdlibBank melodic, AdlibBank drum)
    {
        _image = image;
        _melodicSource = melodic;
        _drumSource = drum;
        for (var index = 0; index < _slot.Length; index++)
        {
            _slot[index] = image.ReadByte(HmiDriverImage.OperatorSlots + (uint)index);
            if (_slot[index] >= OperatorShadows)
            {
                throw new NotSupportedException(
                    $"The driver image's slot table names operator offset {_slot[index]} for voice {index / 2}: past " +
                    "the 22 operator offsets the driver's shadows cover.");
            }
        }

        for (var channel = 0; channel < Channels; channel++)
        {
            _program[channel] = image.ReadUInt32(HmiDriverImage.ProgramArray + 4u * (uint)channel);
            _bend[channel] = image.ReadUInt32(HmiDriverImage.BendArray + 4u * (uint)channel);
            _bendFlag[channel] = image.ReadUInt32(HmiDriverImage.BendFlagArray + 4u * (uint)channel);
            _bendRange[channel] = image.ReadUInt32(HmiDriverImage.BendRangeArray + 4u * (uint)channel);
            _channelVolume[channel] = RequireByte(
                image.ReadUInt32(HmiDriverImage.ChannelVolumeArray + 4u * (uint)channel), "channel volume");
            _sustain[channel] = image.ReadUInt32(HmiDriverImage.SustainArray + 4u * (uint)channel);
            _deferred[channel] = [];
            _volumeSource[channel] = VolumeSource.Image;
        }

        for (var voice = 0; voice < Voices; voice++)
        {
            _voiceVelocity[voice] = RequireByte(
                image.ReadUInt32(HmiDriverImage.VoiceVelocityArray + 4u * (uint)voice), "voice velocity");
        }

        _bendSwitch = image.ReadUInt32(HmiDriverImage.BendSwitchOffset);
    }

    /// <summary>Every register write so far, in order.</summary>
    public IReadOnlyList<OplWrite> Writes => _writes;

    /// <summary>What the run depended on (Driver.log).</summary>
    public HmiOpl2DriverLog Log { get; } = new();

    /// <summary>
    ///     Plays a playback's messages from a fresh driver (A1): the messages in the engine's order (tick, phase,
    ///     order, sub; stable), the Init phase's to <see cref="Boot" />, the rest to <see cref="Send" />. Returns the
    ///     driver, whose <see cref="Writes" /> and <see cref="Log" /> hold the result.
    /// </summary>
    /// <param name="image">Captured driver data.</param>
    /// <param name="melodic">Captured melodic bank.</param>
    /// <param name="drum">Captured drum bank.</param>
    /// <param name="messages">Bounded HMI output including its Init phase.</param>
    /// <param name="cancellationToken">Checked before sorting and on every dispatched message/register write.</param>
    /// <param name="maximumWrites">Maximum retained register writes; legacy callers retain their existing default.</param>
    /// <returns>The same completed driver model whose writes and rule log describe the render.</returns>
    public static HmiOpl2Driver Play(HmiDriverImage image, AdlibBank melodic, AdlibBank drum,
        IReadOnlyList<HmiPlayedMessage> messages, CancellationToken cancellationToken = default,
        int maximumWrites = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumWrites);
        cancellationToken.ThrowIfCancellationRequested();
        var ordered = messages.OrderBy(static m => (m.Tick, m.Phase, m.Order, m.Sub)).ToList();
        var driver = new HmiOpl2Driver(image, melodic, drum)
        {
            _cancellationToken = cancellationToken,
            _maximumWrites = maximumWrites
        };
        cancellationToken.ThrowIfCancellationRequested();
        driver.Boot(ordered.Where(static m => m.Phase == HmiPlayer.InitPhase).ToList());
        foreach (var message in ordered.Where(static m => m.Phase != HmiPlayer.InitPhase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            driver.Send(message.Tick, message.Bytes);
        }

        return driver;
    }

    /// <summary>
    ///     A1 [Assumed]: the music starts: driver init (D2) at <see cref="BootTick" />, the Init phase's messages at
    ///     their ticks, then the melodic and the drum bank (D3), as FALL.EXE's music start does. Once per driver: a
    ///     second call is refused (<see cref="InvalidOperationException" />), since every bank load after the first is
    ///     the drum one (D3), so a second boot would load MELODIC.BNK as the drum bank; a new song starts from a new
    ///     driver (the session assumption, report 1.13).
    /// </summary>
    public void Boot(IReadOnlyList<HmiPlayedMessage> initPhase)
    {
        if (_booted)
        {
            throw new InvalidOperationException(
                "The FM driver model has already booted: a second boot would load MELODIC.BNK as the drum bank.");
        }

        _booted = true;
        Log.Add(HmiOpl2DriverLogKey.FirstSong);
        Init();
        foreach (var message in initPhase)
        {
            Send(message.Tick, message.Bytes);
        }

        LoadBank(_melodicSource);
        LoadBank(_drumSource);
    }

    /// <summary>D4: one MIDI message at song tick <paramref name="tick" />.</summary>
    public void Send(long tick, ReadOnlySpan<byte> message)
    {
        SetContext(tick);
        if (message.IsEmpty)
        {
            throw new NotSupportedException("An empty MIDI message reached the FM driver model.");
        }

        var status = message[0] & 0xF0;
        var channel = message[0] & 0x0F;
        switch (status)
        {
            case 0x80:
            case 0x90:
                RequireLength(message, 3);
                if (status == 0x90 && message[2] != 0)
                {
                    NoteOn(channel, message[1], message[2]);
                }
                else
                {
                    NoteOff(channel, message[1], message[2]);
                }

                break;
            case 0xB0:
                RequireLength(message, 3);
                Controller(channel, message[1], message[2]);
                break;
            case 0xC0:
                RequireLength(message, 2);
                ProgramChange(channel, message[1]);
                break;
            case 0xE0:
                RequireLength(message, 3);
                PitchBend(channel, message[2]);
                break;
            default:
                Log.Add(HmiOpl2DriverLogKey.IgnoredStatus, $"status 0x{status:X2}");
                break;
        }
    }

    private static uint RequireByte(uint value, string what)
    {
        if (value > 0xFF)
        {
            throw new NotSupportedException(
                $"The driver image's initial {what} is {value}, above a byte: the level rule is stated for byte " +
                "values.");
        }

        return value;
    }

    private static void RequireLength(ReadOnlySpan<byte> message, int length)
    {
        if (message.Length < length)
        {
            throw new NotSupportedException(
                $"A MIDI message of {message.Length} bytes is shorter than its status 0x{message[0]:X2} needs.");
        }
    }

    private void SetContext(long tick)
    {
        if (tick != _tick)
        {
            _indexInTick = 0;
        }

        _tick = tick;
    }

    private void Write(int register, int value, OplWriteCause cause, int voice)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (_writes.Count >= _maximumWrites)
        {
            throw new NotSupportedException($"The FM render exceeds its {_maximumWrites} register-write limit.");
        }
        _writes.Add(new OplWrite(_tick, _indexInTick, (byte)register, (byte)value, cause, voice));
        _indexInTick++;
    }

    private (int Modulator, int Carrier) Operators(int voice)
    {
        return (_slot[2 * voice], _slot[2 * voice + 1]);
    }

    // D1/D10: the frequency table's entry n (key n + 12), read past the table as the image lies
    private uint Frequency(uint n)
    {
        if (n >= HmiDriverImage.FrequencyEntries)
        {
            Log.Add(HmiOpl2DriverLogKey.FrequencyOutsideTable);
        }

        return _image.ReadUInt32(unchecked(HmiDriverImage.FrequencyTable + 4u * n));
    }

    // D2 (0x1C35, 0x1CB4): 0x01 = 0x20 once; B0-B8 = 0 and BD = (BD & 0xC0) | 0xC0, twice
    private void Init()
    {
        SetContext(BootTick);
        Write(0x01, 0x20, OplWriteCause.Init, -1);
        for (var pass = 0; pass < 2; pass++)
        {
            for (var voice = 0; voice < Voices; voice++)
            {
                _b0[voice] = 0;
                Write(0xB0 + voice, 0, OplWriteCause.Init, -1);
            }

            _bd = (byte)((_bd & 0xC0) | 0xC0);
            Write(0xBD, _bd, OplWriteCause.Init, -1);
        }
    }

    // D3 (fn4 0x60C): the first load is the melodic bank and sets program 0 on channels 0 to 8; the second the drums
    private void LoadBank(AdlibBank bank)
    {
        SetContext(BootTick);
        if (_loads == 0)
        {
            _melodic = bank;
            for (var channel = 0; channel < Voices; channel++)
            {
                _program[channel] = 0;
            }
        }
        else
        {
            _drum = bank;
        }

        _loads++;
    }

    // D5 (0x17F9): store the program, write nothing
    private void ProgramChange(int channel, byte program)
    {
        if (IsSounding(channel))
        {
            Log.Add(HmiOpl2DriverLogKey.ProgramLive);
        }

        _program[channel] = program;
        if (program >= 0x80)
        {
            Log.Add(HmiOpl2DriverLogKey.ProgramByte128);
        }
    }

    // D6 (0x1ED7..0x1F7B): the voice a note-on takes
    private int Allocate(int channel)
    {
        for (var voice = 0; voice < Voices; voice++)
        {
            if (_keySlot[voice] == 0)
            {
                return voice;
            }
        }

        Log.Add(HmiOpl2DriverLogKey.Steal);
        for (var candidate = 0; candidate < Channels; candidate++)
        {
            if (_bendFlag[candidate] != 0)
            {
                continue;
            }

            for (var voice = 0; voice < Voices; voice++)
            {
                if (_midiChannel[voice] == candidate)
                {
                    return voice;
                }
            }
        }

        return channel >= Voices ? channel - Voices : channel;
    }

    // D7 (0xFCA..0x104C): five times, carrier then modulator, 0x80 = shadow | 0x0F (slots 16-21 aliased)
    private void ReleaseKill(int voice)
    {
        var (modulator, carrier) = Operators(voice);
        for (var repetition = 0; repetition < KillRepetitions; repetition++)
        {
            Write(0x80 + carrier, _shadow80[carrier] | 0x0F, OplWriteCause.KillCarrier, voice);
            Write(0x80 + modulator, _shadow80[modulator] | 0x0F, OplWriteCause.KillModulator, voice);
        }
    }

    // D8 (0x201E): the instrument's registers; the carrier's 0x40 waits for D9
    private void Instrument(ReadOnlySpan<byte> record, int voice)
    {
        var (modulator, carrier) = Operators(voice);
        _shadow80[carrier] = record[AdlibBank.Carrier80];
        _shadow80[modulator] = record[AdlibBank.Modulator80];
        Write(0x20 + modulator, record[AdlibBank.Modulator20], OplWriteCause.RestoreModulator20, voice);
        Write(0x40 + modulator, record[AdlibBank.Modulator40], OplWriteCause.RestoreModulator40, voice);
        _shadow40[modulator] = record[AdlibBank.Modulator40];
        Write(0x60 + modulator, record[AdlibBank.Modulator60], OplWriteCause.RestoreModulator60, voice);
        Write(0x80 + modulator, record[AdlibBank.Modulator80], OplWriteCause.RestoreModulator80, voice);
        Write(0xC0 + voice, record[AdlibBank.FeedbackConnection], OplWriteCause.RestoreC0, voice);
        Write(0xE0 + modulator, record[AdlibBank.ModulatorE0], OplWriteCause.RestoreModulatorE0, voice);
        Write(0x20 + carrier, record[AdlibBank.Carrier20], OplWriteCause.RestoreCarrier20, voice);
        _shadow40[carrier] = record[AdlibBank.Carrier40];
        Write(0x60 + carrier, record[AdlibBank.Carrier60], OplWriteCause.RestoreCarrier60, voice);
        Write(0x80 + carrier, record[AdlibBank.Carrier80], OplWriteCause.RestoreCarrier80, voice);
        Write(0xE0 + carrier, record[AdlibBank.CarrierE0], OplWriteCause.RestoreCarrierE0, voice);
    }

    // D9: the level index from a volume and a velocity, as a byte
    private static int LevelIndex(uint volume, uint velocity)
    {
        return (int)(((volume << 7) / 127 * velocity) >> 7) & 0xFF;
    }

    // D9: the TL byte for level index x over a TL shadow (one rule for the note-on and CC 7 while V <= 64)
    private int TotalLevel(int x, byte shadow)
    {
        var index = x >> 1;
        if (index > 63)
        {
            Log.Add(HmiOpl2DriverLogKey.VolumeOutsideTable);
        }

        int volume = _image.ReadByte(HmiDriverImage.VolumeTable + (uint)index);
        if (volume > 0x40)
        {
            throw new NotSupportedException(
                $"Level index {index} reads {volume} from past the volume table: the note-on and CC 7 forms of the " +
                "level rule differ there (0x247E..0x2481), and the driver's choice was not read.");
        }

        var span = (0x40 - volume) << 1;
        var total = (0x2000 - span * (0x40 - (shadow & 0x3F))) >> 7;
        return (total & 0xFF) | (shadow & 0xC0);
    }

    // D9's connection test: MELODIC.BNK[the channel's program] has C0 bit 0 set (channel 9 tests its melodic program)
    private bool IsAdditive(int channel)
    {
        var melodic = RequireMelodic();
        var record = melodic.Record(_program[channel]);
        if (!melodic.IsConverted(_program[channel]))
        {
            Log.Add(HmiOpl2DriverLogKey.UnconvertedRecord, "melodic");
        }

        return (record[AdlibBank.FeedbackConnection] & 1) != 0;
    }

    // D9: level a new note's operators, the modulator first and only for an additive connection
    private void LevelNote(int voice, int channel, int x, bool drum)
    {
        var (modulator, carrier) = Operators(voice);
        if (IsAdditive(channel))
        {
            if (drum)
            {
                Log.Add(HmiOpl2DriverLogKey.DrumModulator);
            }

            Write(0x40 + modulator, TotalLevel(x, _shadow40[modulator]), OplWriteCause.LevelModulator, voice);
        }

        Write(0x40 + carrier, TotalLevel(x, _shadow40[carrier]), OplWriteCause.LevelCarrier, voice);
    }

    // D10 and D11: the F-number shadows (F-low aliasing slots 16-21 for voices 0-5), then A0
    private void SetFrequency(int voice, uint frequency, OplWriteCause cause)
    {
        _shadow80[FrequencyShadowBase + voice] = (byte)frequency;
        _b0[voice] = (byte)((frequency >> 8) | 0x20);
        Write(0xA0 + voice, _shadow80[FrequencyShadowBase + voice], cause, voice);
    }

    // D10 (0x2227): A0, B0 key bit clear, B0 key bit set
    private void KeyOnFrequency(int voice, uint frequency)
    {
        SetFrequency(voice, frequency, OplWriteCause.FrequencyA0);
        Write(0xB0 + voice, _b0[voice] & 0xDF, OplWriteCause.FrequencyKeyOff, voice);
        Write(0xB0 + voice, _b0[voice], OplWriteCause.FrequencyKeyOn, voice);
        _keySlot[voice] = 1;
    }

    // D11 (0x1A7D, 0x22E9): the bent F-number of a key at bend MSB b on the voice's channel (uint32 throughout)
    private uint BendFrequency(uint bend, int key, int voice)
    {
        var n = unchecked((uint)(key - 12));
        var pitchClass = n % 12;
        var frequency = Frequency(n);
        var range = _bendRange[_midiChannel[voice]];
        if (bend != 0x40)
        {
            Log.Add(HmiOpl2DriverLogKey.BendNonCenter);
        }

        if (bend < 0x40)
        {
            var scale = ((0x3F - bend) * 1000) >> 6;
            var down = unchecked(frequency - Frequency(unchecked(n - range)));
            if (down > OctaveBranchThreshold)
            {
                var bendEntry = _image.ReadUInt32(unchecked(HmiDriverImage.BendTable - 4 + 4 * range));
                down = unchecked((frequency & 0x3FF) - bendEntry) & 0x3FF;
            }

            return unchecked(frequency - unchecked(down * scale) / 1000);
        }

        var upScale = ((bend - 0x40) * 1000) >> 6;
        var up = unchecked(Frequency(unchecked(n + range)) - frequency);
        if (up > OctaveBranchThreshold)
        {
            frequency = unchecked((frequency & 0x1C00) + 0x400)
                        | _image.ReadUInt32(unchecked(HmiDriverImage.BendTable + 4 * (11 - pitchClass)));
            up = unchecked(Frequency(unchecked(n + range)) - frequency);
        }

        return unchecked(frequency + unchecked(up * upScale) / 1000);
    }

    // D11: write a bent F-number: A0, then B0 with the key bit
    private void ApplyBend(int voice, int key, uint bend)
    {
        SetFrequency(voice, BendFrequency(bend, key, voice), OplWriteCause.BendA0);
        Write(0xB0 + voice, _b0[voice], OplWriteCause.BendB0, voice);
    }

    // D12 (0x1F9E): key a voice off if it sounds
    private void KeyOff(int voice, OplWriteCause cause)
    {
        if (_keySlot[voice] == 0)
        {
            return;
        }

        _b0[voice] = (byte)(_b0[voice] & 0xDF);
        Write(0xB0 + voice, _b0[voice], cause, voice);
        _keySlot[voice] = 0;
    }

    // D12 (0x157B; 0x15B4..0x168A): a note-off, deferred while the channel's sustain is held
    private void NoteOff(int channel, byte key, byte velocity)
    {
        if (_sustain[channel] != 0 && _deferred[channel].Count < SustainQueueDepth)
        {
            Log.Add(HmiOpl2DriverLogKey.Sustain);
            _deferred[channel].Add((key, velocity));
            return;
        }

        if (_sustain[channel] != 0)
        {
            Log.Add(HmiOpl2DriverLogKey.SustainOverflow);
        }

        for (var voice = 0; voice < Voices; voice++)
        {
            if (_keySlot[voice] == key && _midiChannel[voice] == channel)
            {
                KeyOff(voice, OplWriteCause.KeyOff);
                _keySlot[voice] = 0;
            }
        }
    }

    // D6 to D11: a note-on
    private void NoteOn(int channel, byte key, byte velocity)
    {
        var voice = Allocate(channel);
        if (_keySlot[voice] != 0)
        {
            KeyOff(voice, OplWriteCause.StealKeyOff);
        }

        _midiChannel[voice] = channel;
        ReleaseKill(voice);
        var drum = channel == DrumChannel;
        ReadOnlySpan<byte> record;
        if (drum)
        {
            var drums = RequireDrum();
            record = drums.Record(key);
            if (!drums.IsConverted(key))
            {
                Log.Add(HmiOpl2DriverLogKey.UnconvertedRecord, "drum");
            }
        }
        else
        {
            var melodic = RequireMelodic();
            record = melodic.Record(_program[channel]);
            if (!melodic.IsConverted(_program[channel]))
            {
                Log.Add(HmiOpl2DriverLogKey.UnconvertedRecord, "melodic");
            }
        }

        if ((record[AdlibBank.FeedbackConnection] & 1) != 0)
        {
            Log.Add(HmiOpl2DriverLogKey.AdditiveRecord, drum ? "drum" : "melodic");
        }

        Instrument(record, voice);
        _voiceVelocity[voice] = velocity;
        if (_volumeSource[channel] == VolumeSource.Cc121)
        {
            Log.Add(HmiOpl2DriverLogKey.VolumeFromCc121);
        }
        else if (_volumeSource[channel] == VolumeSource.Image)
        {
            Log.Add(HmiOpl2DriverLogKey.VolumeFromImage);
        }

        LevelNote(voice, channel, LevelIndex(_channelVolume[channel], velocity), drum);
        var pitch = drum ? RequireDrum().NameEntryByte(key, 2) : key;
        KeyOnFrequency(voice, Frequency(unchecked((uint)(pitch - 12))));
        _keySlot[voice] = key;
        if (key == 0)
        {
            Log.Add(HmiOpl2DriverLogKey.KeyZero);
        }

        if (drum)
        {
            return;
        }

        if (_bendSwitch != 0 && _bendFlag[channel] != 0)
        {
            ApplyBend(voice, key, _bend[channel]);
        }
        else
        {
            Log.Add(HmiOpl2DriverLogKey.RetuneGate);
        }
    }

    // D13 (0x1846): the five controllers the driver handles
    private void Controller(int channel, byte controller, byte value)
    {
        if (value >= 0x80)
        {
            Log.Add(HmiOpl2DriverLogKey.DataByte128, $"CC {controller}");
        }

        switch (controller)
        {
            case 7:
                VolumeController(channel, value);
                break;
            case 64:
                SustainController(channel, value);
                break;
            case 102:
                _bendRange[channel] = value;
                break;
            case 121:
                ResetController(channel);
                break;
            case 123:
                AllNotesOff(channel);
                break;
            default:
                Log.Add(HmiOpl2DriverLogKey.IgnoredController, $"CC {controller}");
                break;
        }
    }

    // D13 CC 7 (0x237F): set the volume, re-level every voice of the channel with its stored velocity
    private void VolumeController(int channel, byte value)
    {
        _channelVolume[channel] = value;
        _volumeSource[channel] = VolumeSource.Cc7;
        if (IsSounding(channel))
        {
            Log.Add(HmiOpl2DriverLogKey.Cc7Live);
        }

        for (var voice = 0; voice < Voices; voice++)
        {
            if (_keySlot[voice] == 0 || _midiChannel[voice] != channel)
            {
                continue;
            }

            var (modulator, carrier) = Operators(voice);
            var x = LevelIndex(value, _voiceVelocity[voice]);
            if (IsAdditive(channel))
            {
                Write(0x40 + modulator, TotalLevel(x, _shadow40[modulator]), OplWriteCause.VolumeModulator, voice);
            }

            Write(0x40 + carrier, TotalLevel(x, _shadow40[carrier]), OplWriteCause.VolumeCarrier, voice);
        }
    }

    // D12/D13 CC 64 (0x18F1..0x1976): hold, or release the held note-offs last first
    private void SustainController(int channel, byte value)
    {
        _sustain[channel] = value;
        if (value != 0)
        {
            return;
        }

        var deferred = _deferred[channel];
        while (deferred.Count > 0)
        {
            var (key, velocity) = deferred[^1];
            deferred.RemoveAt(deferred.Count - 1);
            NoteOff(channel, key, velocity);
        }
    }

    // D13 CC 121 (0x174F..0x17D2): volume 127, sustain 0, bend 64, range 2; the flag and the queue kept; for channels
    // 0 to 8 the store at 0x274C + 4c sets VOICE c's velocity to 127 (channels 9 to 15 land in a word nothing reads)
    private void ResetController(int channel)
    {
        if (IsSounding(channel))
        {
            Log.Add(HmiOpl2DriverLogKey.Cc121Live);
        }

        if (_deferred[channel].Count > 0)
        {
            Log.Add(HmiOpl2DriverLogKey.Cc121Deferred);
        }

        _channelVolume[channel] = 127;
        _volumeSource[channel] = VolumeSource.Cc121;
        if (channel < Voices)
        {
            _voiceVelocity[channel] = 127;
        }

        _sustain[channel] = 0;
        _bend[channel] = 0x40;
        _bendRange[channel] = 2;
    }

    // D13 CC 123 (0x16E9..0x174A): key off every voice of the channel, ignoring sustain, keeping the queue
    private void AllNotesOff(int channel)
    {
        for (var voice = 0; voice < Voices; voice++)
        {
            if (_midiChannel[voice] != channel)
            {
                continue;
            }

            if (_keySlot[voice] != 0)
            {
                Log.Add(HmiOpl2DriverLogKey.Cc123Live);
            }

            KeyOff(voice, OplWriteCause.AllNotesOffKeyOff);
            _keySlot[voice] = 0;
        }
    }

    // D14 (0x19BB): store the MSB, set the flag, bend every sounding voice of the channel; channel 9 ignored
    private void PitchBend(int channel, byte msb)
    {
        if (channel == DrumChannel)
        {
            Log.Add(HmiOpl2DriverLogKey.IgnoredDrumBend);
            return;
        }

        _bend[channel] = msb;
        _bendFlag[channel] = 1;
        for (var voice = 0; voice < Voices; voice++)
        {
            if (_keySlot[voice] != 0 && _midiChannel[voice] == channel)
            {
                Log.Add(HmiOpl2DriverLogKey.BendLive);
                ApplyBend(voice, _keySlot[voice], msb);
            }
        }
    }

    private bool IsSounding(int channel)
    {
        for (var voice = 0; voice < Voices; voice++)
        {
            if (_keySlot[voice] != 0 && _midiChannel[voice] == channel)
            {
                return true;
            }
        }

        return false;
    }

    private AdlibBank RequireMelodic()
    {
        return _melodic ?? throw new InvalidOperationException("A note reached the FM driver model before its banks.");
    }

    private AdlibBank RequireDrum()
    {
        return _drum ??
               throw new InvalidOperationException("A drum note reached the FM driver model before its banks.");
    }

    // what set a channel's volume last (for Driver.log only)
    private enum VolumeSource
    {
        Image,
        Cc121,
        Cc7,
    }
}
