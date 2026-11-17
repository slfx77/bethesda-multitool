namespace BethesdaMultitool.Core.Media.Sprite;

/// <summary>
///     What a decoded multi-frame sprite plays in Explore &gt; Assets: its sequences (grouped by the decoder that knows
///     the format), the rate and its source, and the placement rule. Null on a decode whose frames are not
///     animations.
/// </summary>
internal sealed class SpriteAnimation
{
    /// <summary>Our rate where the file stores none (owner decision O1; never presented as a game's).</summary>
    internal const int OurFramesPerSecond = 10;

    /// <summary>
    ///     Two BIOS ticks of FALL.EXE, the length of a picture of its riding view (MRED00I0.CFA, MRED01I0.CFA:
    ///     picture (BIOS tick &gt;&gt; 1) &amp; 3, 0x107CA..0x107D8), in 100-nanosecond ticks: the PIT runs at the
    ///     game's 140 Hz (divisor 0x1234DC / 140 = 8,522; 1,193,181.8 = 13,125,000 / 11 Hz over it) and the BIOS
    ///     chain is the timer service's slot 15, stepped 0x123333 / 140 = 8,519 in 65,536 an interrupt
    ///     (0x9E3DD..0x9E3FD): 18.2001 ticks a second, 2 x 11 x 8,522 x 65,536 / (13,125,000 x 8,519) = 0.10989 s a
    ///     picture. Read from FALL.EXE version 1.07 (see <see cref="DaggerfallTimerUnitsPerSecond" />; the 1.0 CD's is
    ///     not read) and confirmed by an independent reader. The game animates these pictures only while a flag set
    ///     from an unread setting ([0x19628E], from word [0x178A01] &gt; 2) is on, else it shows picture 0.
    /// </summary>
    internal const long DaggerfallHorseHeadFrameTicks =
        2L * 11 * 8_522 * 65_536 * TimeSpan.TicksPerSecond / (13_125_000L * 8_519);

    /// <summary>
    ///     FALL.EXE's game timer [0x1343C0] in units a second, as the fraction Units / Seconds = 45,937,500 / 46,871 =
    ///     980.0836, read from FALL.EXE version 1.07 (the Steam install's, 1,864,183 bytes, SHA-256
    ///     0c89487dc2e08f5a811c548d509d873fc7c868c6ab5b191cdca087ccff4c1bea; SPRITE-RATES A1, 2026-11-16) and
    ///     confirmed by an independent reader; applied to every Daggerfall install, though the 1.0 CD's FALL.EXE is
    ///     not read (a follow-up: the routine at 0x7E097 and the 140 Hz registration in that file). A sound-library
    ///     timer service reprograms PIT channel 0 to its fastest event and calls the game's 140 Hz count (0x68AF3)
    ///     140.0119 times a second when that count is the fastest (divisor 0x1234DC / 140 = 8,522, the PIT's
    ///     13,125,000 / 11 Hz over it); the program also registers 90, 60 and 1,500 Hz events and a driver-set rate,
    ///     which of them are live in play is not verified, and with a faster one live the count runs 140.0075 to
    ///     140.0642 times a second (under 0.05 percent). Once a pass of the main loop the game adds min(100,
    ///     trunc(count x 0x724 / 256)) to the timer (0x7E0A5..0x7E0D9), which is 7 a call while no pass sees 8
    ///     calls. 7 x 13,125,000 / 11 / 8,522 = 45,937,500 / 46,871. The figure holds exactly while no single pass
    ///     of the main loop spans 8 calls (57 ms or more), whatever the average frame rate: uneven passes that average
    ///     20 to 30 a second run the timer up to about 990 units a second, slower steady rates up to 997.6 (17.5 a
    ///     second), and below about 9.3 a second the timer gains 100 a pass (VERIFY.md item 1, the reader's table).
    ///     Without the per-pass truncation the designed rate would be 140 x 1,828 / 256 = 999.6875. A record of stored
    ///     period P shows each frame for P / 980.0836 s, frame (timer / P) mod the frame count (0x135D7A..0x135D9C),
    ///     so it loops. The game keeps the timer modulo 2^19 units (0x7E0DF), so it wraps every 534.94 s and the
    ///     frame jumps there; the preview does not reproduce that.
    /// </summary>
    internal static readonly (long Units, long Seconds) DaggerfallTimerUnitsPerSecond = (45_937_500, 46_871);

    private readonly int[] _sequenceOf;
    private readonly int[] _positionOf;

    private SpriteAnimation(IReadOnlyList<SpriteSequence> sequences, SpriteFrameRate rate,
        SpriteFramePlacement placement, (int X, int Y)[] offsets)
    {
        Sequences = sequences;
        Rate = rate;
        Placement = placement;
        Offsets = offsets;
        _sequenceOf = Enumerable.Repeat(-1, offsets.Length).ToArray();
        _positionOf = new int[offsets.Length];
        for (var s = 0; s < sequences.Count; s++)
        {
            var frames = sequences[s].Frames;
            for (var p = 0; p < frames.Count; p++)
            {
                _sequenceOf[frames[p]] = frames.Count > 1 ? s : -1;
                _positionOf[frames[p]] = p;
            }
        }
    }

    /// <summary>Every sequence the decoder emitted, one-frame sequences included (they do not play).</summary>
    internal IReadOnlyList<SpriteSequence> Sequences { get; }

    /// <summary>
    ///     The rate of every sequence that carries none of its own (<see cref="RateOf" />): the whole file's, for a
    ///     format without per-sequence timing.
    /// </summary>
    internal SpriteFrameRate Rate { get; }

    /// <summary>How the frames of a sequence are placed on its canvas.</summary>
    internal SpriteFramePlacement Placement { get; }

    /// <summary>Each decoded frame's stored offset, in decode order.</summary>
    internal IReadOnlyList<(int X, int Y)> Offsets { get; }

    /// <summary>Our rate, the game's not read.</summary>
    internal static SpriteFrameRate OursUnread { get; } =
        SpriteFrameRate.PerSecond(OurFramesPerSecond, SpriteRateSource.OursUnread);

    /// <summary>
    ///     A Redguard TEXBSI image's rate: ours. RG.EXE divides a timer (about 800 units a second, measured, not read)
    ///     by a period stored per record; which field of a TEXBSI image that is has not been established.
    /// </summary>
    internal static SpriteFrameRate RedguardTexBsiRate { get; } =
        SpriteFrameRate.PerSecond(OurFramesPerSecond, SpriteRateSource.OursTimerNotRead);

    /// <summary>
    ///     A Fallout FRM's rate, as Fallout 1 and 2 play it (FALLOUTW.EXE 0x418F34 and 0x4180CC, fallout2.exe 0x419760
    ///     and 0x418794), read and confirmed in the two modded installs' programs: FALLOUTW.EXE, 1,243,136 bytes,
    ///     SHA-256 444257e5fe91e6c333261aecadacb1f46dbba0319fa0b187de89f36914f32272, and fallout2.exe, 1,189,888 bytes,
    ///     SHA-256 581c09c20fee70edc09ec412ee034e62e89cdefa13092e534ddd17d23f8163cb (a runtime patch of the mods is not
    ///     read; other releases' executables are not read). The stored fps word, 0 read as 10, waited as 1000 / fps
    ///     whole milliseconds; the combat_speed preference the game adds to animation 1 is not applied. A stored fps
    ///     above 1,000 gives the game a delay of 0 ms, and what its sequencer does with that is not read: such a file
    ///     plays ours, a second over its rate, with the words of an unread rate. No retail FRM is known to store one
    ///     (not counted).
    /// </summary>
    /// <param name="storedFramesPerSecond">The FRM header's frames-per-second word.</param>
    /// <returns>The rate and its source.</returns>
    internal static SpriteFrameRate FalloutRate(int storedFramesPerSecond) => storedFramesPerSecond switch
    {
        > 1000 => SpriteFrameRate.PerSecond(storedFramesPerSecond, SpriteRateSource.OursUnread),
        > 0 => SpriteFrameRate.Delay(storedFramesPerSecond, SpriteRateSource.Stored),
        _ => SpriteFrameRate.Delay(OurFramesPerSecond, SpriteRateSource.EngineDefault)
    };

    /// <summary>
    ///     A Battlespire BSI image's rate: its stored period (BHDR +0x10) in milliseconds when it is not 0, as
    ///     GAME.EXE's millisecond clock times a texture draw's frame, ((clock mod 100,000) / period) mod frames, read
    ///     and confirmed in GAME.EXE (the Steam install's, 1,228,254 bytes, SHA-256
    ///     a07299044a65d3294450ada6312908c90d26a6b265d13806010dd16527e0ee3e; other releases' executables are not
    ///     read); else ours, since the game's clock cannot time a period of 0. The game takes its clock modulo 100,000
    ///     ms for a draw, a jump every 100 s the preview does not reproduce.
    /// </summary>
    /// <param name="storedPeriod">BHDR +0x10.</param>
    /// <returns>The rate and its source.</returns>
    internal static SpriteFrameRate BattlespireRate(int storedPeriod) => storedPeriod > 0
        ? SpriteFrameRate.Period(storedPeriod, SpriteRateSource.StoredPeriodMilliseconds)
        : SpriteFrameRate.PerSecond(OurFramesPerSecond, SpriteRateSource.OursNeverClockTimed);

    /// <summary>
    ///     A TEXTURE.nnn record's rate: its stored period (descriptor +0x16) in units of FALL.EXE's game timer,
    ///     <see cref="DaggerfallTimerUnitsPerSecond" />: P x 46,871 / 45,937,500 s a frame, floored to the tick; a
    ///     period of 0 plays ours.
    /// </summary>
    /// <param name="storedPeriod">Descriptor +0x16 as a u16.</param>
    /// <returns>The rate and its source.</returns>
    internal static SpriteFrameRate TextureRecordRate(int storedPeriod) => storedPeriod > 0
        ? SpriteFrameRate.Ticks(
            storedPeriod * DaggerfallTimerUnitsPerSecond.Seconds * TimeSpan.TicksPerSecond /
            DaggerfallTimerUnitsPerSecond.Units, SpriteRateSource.GameTimerPeriod, storedPeriod)
        : SpriteFrameRate.PerSecond(OurFramesPerSecond, SpriteRateSource.OursNoStoredPeriod);

    /// <summary>
    ///     A Daggerfall CIF or RCI's rate: ours, saying so for a weapon's pictures (WEAPONnn.CIF and WEAPO1nn.CIF, the
    ///     names FALL.EXE loads at 0x72A42..0x72A91), which the game steps with the swing; the others' is not read.
    /// </summary>
    /// <param name="logicalName">The file's name.</param>
    /// <returns>The rate and its source.</returns>
    internal static SpriteFrameRate DaggerfallCifRate(string logicalName)
    {
        ArgumentNullException.ThrowIfNull(logicalName);
        var name = Path.GetFileName(logicalName);
        var weapon = name.Length == 12 && name.EndsWith(".CIF", StringComparison.OrdinalIgnoreCase) &&
                     (name.StartsWith("WEAPON", StringComparison.OrdinalIgnoreCase) ||
                      name.StartsWith("WEAPO1", StringComparison.OrdinalIgnoreCase)) &&
                     char.IsAsciiDigit(name[6]) && char.IsAsciiDigit(name[7]);
        return weapon ? SpriteFrameRate.PerSecond(OurFramesPerSecond, SpriteRateSource.OursSteppedBySwing) : OursUnread;
    }

    /// <summary>
    ///     A Daggerfall .CFA's rate: two BIOS ticks a frame for the riding view's MRED00I0.CFA and MRED01I0.CFA
    ///     (<see cref="DaggerfallHorseHeadFrameTicks" />; four pictures each); ours for the moons, whose frame
    ///     selection is not read.
    /// </summary>
    /// <param name="logicalName">The file's name.</param>
    /// <returns>The rate and its source.</returns>
    internal static SpriteFrameRate DaggerfallCfaRate(string logicalName)
    {
        ArgumentNullException.ThrowIfNull(logicalName);
        var name = Path.GetFileName(logicalName);
        return name.Equals("MRED00I0.CFA", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("MRED01I0.CFA", StringComparison.OrdinalIgnoreCase)
            ? SpriteFrameRate.Ticks(DaggerfallHorseHeadFrameTicks, SpriteRateSource.GameBiosTicks)
            : OursUnread;
    }

    /// <summary>One sequence of every frame (a run with no grouping), or none for an empty run.</summary>
    /// <param name="frameCount">The decoded frame count.</param>
    /// <returns>The sequences.</returns>
    internal static SpriteSequence[] Whole(int frameCount) => frameCount < 1
        ? []
        : [new SpriteSequence(new SpriteSequenceKey(SpriteSequenceKind.Whole, 0, 0, null),
            Enumerable.Range(0, frameCount).ToArray())];

    /// <summary>Groups per-frame keys into sequences in first-appearance order, frames ascending.</summary>
    /// <param name="keys">One key per decoded frame, in decode order.</param>
    /// <returns>The sequences.</returns>
    internal static SpriteSequence[] Group(List<SpriteSequenceKey> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var order = new List<SpriteSequenceKey>();
        var frames = new Dictionary<SpriteSequenceKey, List<int>>();
        for (var index = 0; index < keys.Count; index++)
        {
            if (!frames.TryGetValue(keys[index], out var list))
            {
                list = [];
                frames.Add(keys[index], list);
                order.Add(keys[index]);
            }

            list.Add(index);
        }

        return order.Select(key => new SpriteSequence(key, frames[key].ToArray())).ToArray();
    }

    /// <summary>The animation, or null when no sequence has two or more frames or nothing is stated.</summary>
    /// <param name="sequences">The decoder's sequences, or null when the format has none.</param>
    /// <param name="rate">The rate, or null when the format has none.</param>
    /// <param name="placement">How the frames are placed on a sequence's canvas.</param>
    /// <param name="offsets">Each decoded frame's stored offset, in decode order.</param>
    /// <returns>The animation, or null.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A sequence names a frame outside the decode.</exception>
    internal static SpriteAnimation? TryCreate(IReadOnlyList<SpriteSequence>? sequences, SpriteFrameRate? rate,
        SpriteFramePlacement placement, (int X, int Y)[] offsets)
    {
        ArgumentNullException.ThrowIfNull(offsets);
        if (sequences is null || rate is not { IsPlayable: true } stated)
        {
            return null;
        }

        foreach (var sequence in sequences)
        {
            if (sequence.Rate is { IsPlayable: false })
            {
                throw new ArgumentOutOfRangeException(nameof(sequences), "A sequence's own rate times no frame.");
            }

            foreach (var frame in sequence.Frames)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(frame);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, offsets.Length);
            }
        }

        return sequences.Any(static sequence => sequence.Frames.Count > 1)
            ? new SpriteAnimation(sequences, stated, placement, offsets)
            : null;
    }

    /// <summary>A sequence's rate: its own where the file stores one per sequence, else the animation's.</summary>
    /// <param name="sequence">The sequence's index in <see cref="Sequences" />.</param>
    /// <returns>The rate it plays at.</returns>
    internal SpriteFrameRate RateOf(int sequence) => Sequences[sequence].Rate ?? Rate;

    /// <summary>The playable sequence (two or more frames) holding the frame, or null.</summary>
    /// <param name="frameIndex">The zero-based frame index in decode order.</param>
    /// <returns>The sequence's index in <see cref="Sequences" />, or null.</returns>
    internal int? SequenceOf(int frameIndex) =>
        (uint)frameIndex < (uint)_sequenceOf.Length && _sequenceOf[frameIndex] >= 0 ? _sequenceOf[frameIndex] : null;

    /// <summary>The frame's position in its sequence.</summary>
    /// <param name="sequence">The playable sequence holding the frame.</param>
    /// <param name="frameIndex">The zero-based frame index in decode order.</param>
    /// <returns>The zero-based position.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The frame is not in that playable sequence.</exception>
    internal int PositionOf(int sequence, int frameIndex) =>
        SequenceOf(frameIndex) == sequence ? _positionOf[frameIndex]
            : throw new ArgumentOutOfRangeException(nameof(frameIndex));

    /// <summary>The frame itself when it plays, else the first frame of the first playable sequence.</summary>
    /// <param name="frameIndex">The zero-based frame index in decode order.</param>
    /// <returns>The frame playback starts at.</returns>
    internal int PlayableStart(int frameIndex) => SequenceOf(frameIndex) is not null
        ? frameIndex
        : Sequences.First(static sequence => sequence.Frames.Count > 1).Frames[0];
}
