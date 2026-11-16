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

    /// <summary>A Fallout FRM's rate: its non-zero fps word, else ours for the unread engine default.</summary>
    /// <param name="storedFramesPerSecond">The FRM header's frames-per-second word.</param>
    /// <returns>The rate and its source.</returns>
    internal static SpriteFrameRate FalloutRate(int storedFramesPerSecond) => storedFramesPerSecond > 0
        ? SpriteFrameRate.PerSecond(storedFramesPerSecond, SpriteRateSource.Stored)
        : SpriteFrameRate.PerSecond(OurFramesPerSecond, SpriteRateSource.OursEngineDefaultUnread);

    /// <summary>
    ///     A Battlespire BSI image's rate: its stored period (BHDR +0x10) in milliseconds when it is not 0, as GAME.EXE
    ///     times the sky and water (the clock is milliseconds, the frame (clock / period) mod frames; that every other
    ///     animated image takes the same field is inferred); else ours.
    /// </summary>
    /// <param name="storedPeriod">BHDR +0x10.</param>
    /// <returns>The rate and its source.</returns>
    internal static SpriteFrameRate BattlespireRate(int storedPeriod) => storedPeriod > 0
        ? SpriteFrameRate.Period(storedPeriod, SpriteRateSource.StoredPeriodMilliseconds)
        : SpriteFrameRate.PerSecond(OurFramesPerSecond, SpriteRateSource.OursNoStoredPeriod);

    /// <summary>
    ///     A TEXTURE.nnn record's rate: ours, carrying the stored period (descriptor +0x16) the game divides its timer
    ///     by; the timer's unit is not read, so the period is never guessed into a rate.
    /// </summary>
    /// <param name="storedPeriod">Descriptor +0x16 as a u16.</param>
    /// <returns>The rate and its source.</returns>
    internal static SpriteFrameRate TextureRecordRate(int storedPeriod) => storedPeriod > 0
        ? SpriteFrameRate.PerSecond(OurFramesPerSecond, SpriteRateSource.OursPeriodUnitUnread, storedPeriod)
        : SpriteFrameRate.PerSecond(OurFramesPerSecond, SpriteRateSource.OursNoStoredPeriod);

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
