using System.Globalization;

namespace BethesdaMultitool.Core.Media.Audio.Lip;

/// <summary>A speech-preview queue with explicit Fallout 3/New Vegas or original Skyrim timing and source settings.</summary>
/// <remarks>
///     <para>
///         The legacy creation policy follows Shared docs/m5-lip-clock-binding.md:56-81. For signed start s, setting d and
///         single-precision dt = 1/30: q = max(-s, 0) * dt; r = min(q, 0.2); A = trunc_float32((q + d) * 1000) / 1000;
///         queue time = decoded audio position + A; row j's target endpoint is r + (j + 1) * dt - A seconds of
///         decoded audio. The queue holds an r-second neutral transition, one dt keyframe per row and a 0.2-second
///         neutral tail, in that order.
///     </para>
///     <para>
///         Read in both PC executables (FO3-IDENTITY C7, C8): Fallout3.exe 1.7.0.4 ApplyToNode 0x62CFB0, Scatter
///         0x62D510 (at most 1,000,000 frames), GetStartingDelay 0x7DE020 and the actor start 0x7F55F7 (vtable +0x284
///         of Actor, Character, Creature and PlayerCharacter); FNV PC 1.4 0x4D5930, 0x4D5570, 0x4D5A90 and 0x8A29DA.
///         The engine forms the millisecond product in x87, trunc(float32((q + d) x 1000)) with q and d widened; this
///         float32 form equals it at precision 24, and at precision 53 or 64 over every lead 0..37 at the shipped
///         fSpeechDelay 0.17f, where q + d and the product are exact in either (first difference at lead 960).
///     </para>
///     <para>
///         Every update blends the current weights toward the queue head by the head's accumulated elapsed time over
///         its duration (MergeMorphDataFrom slot 0x1C, not the speed-limited UpdateToTarget), and a head whose
///         duration has elapsed is consumed. The result therefore depends on the update cadence, so a sample is
///         defined by an explicit cadence and a replay from neutral. Float rounding, FMA and hardware audio latency
///         are not claimed bit-exact, and nothing here maps channels to geometry. Original Skyrim retains its own
///         lead rounding and strict queue boundary through <see cref="CreateOriginalSkyrim" />. <see cref="EvaluateByReplay" /> is
///         the full-replay reference for the cursor optimization, not an independent engine oracle.
///     </para>
///     <para>
///         The engine rejects a whole phoneme keyframe when any phoneme lies outside [0, 1] while still queueing the
///         modifiers, which would desynchronize the two queues; such a source, and a modifier holding the
///         maximum-magnitude float sentinel, is reported unsupported instead of being shortened or clamped. Under
///         that admission both native queues receive their keyframes in lockstep, so one 33-channel queue models
///         them; the spec does not document separate per-queue transitions or tails.
///     </para>
/// </remarks>
public sealed class LipSpeechSchedule
{
    /// <summary>Original LE's witnessed modifier defaults; this identity does not admit a head-bone target.</summary>
    internal const string OriginalSkyrimHeadTrackProfileId = "skyrim-le-1.9.32-head-defaults-2.0";

    /// <summary>FO3 PC 1.7.0.4's witnessed modifier defaults; this identity does not admit a head-bone target.</summary>
    internal const string Fallout3PcHeadTrackProfileId = "fo3-pc-1.7.0.4-witnessed-head-defaults-2.0";

    /// <summary>The single-precision keyframe duration the engine submits for every LIP row.</summary>
    public const float RowDurationSeconds = 1f / 30f;

    /// <summary>The bound on the initial neutral transition.</summary>
    public const float MaximumInitialTransitionSeconds = 0.2f;

    /// <summary>The duration of the neutral target appended after the last row.</summary>
    public const float NeutralTailSeconds = 0.2f;

    /// <summary>The leading channels that are phonemes; the engine admits a phoneme row only inside [0, 1].</summary>
    public const int PhonemeChannelCount = 16;

    /// <summary>The fastest explicit preview cadence, in updates per second.</summary>
    public const int MaximumUpdatesPerSecond = 1000;

    /// <summary>How far past the end of the queue a position is still replayed; later positions read that same state.</summary>
    public const double ReplayMarginSeconds = 1.0;

    private readonly double[] _durations;
    private readonly float[] _targets;
    private readonly bool _originalSkyrim;

    /// <summary>Takes ownership of the copied keyframe arrays; the first duration is r and the row count is implied.</summary>
    private LipSpeechSchedule(int startingFrame, float speechDelaySeconds, float leadInSeconds,
        int audioDelayMilliseconds, double[] durations, float[] targets, bool originalSkyrim,
        string? headTrackProfileId)
    {
        StartingFrame = startingFrame;
        RowCount = durations.Length - 2;
        SpeechDelaySeconds = speechDelaySeconds;
        LeadInSeconds = leadInSeconds;
        InitialTransitionSeconds = (float)durations[0];
        AudioDelayMilliseconds = audioDelayMilliseconds;
        _durations = durations;
        _targets = targets;
        _originalSkyrim = originalSkyrim;
        HeadTrackProfileId = headTrackProfileId ?? (originalSkyrim ? OriginalSkyrimHeadTrackProfileId : null);
        var total = 0d;
        foreach (var duration in durations)
        {
            total += duration;
        }

        QueueDurationSeconds = total;
    }

    /// <summary>The number of weights in one sample: sixteen phonemes then seventeen modifiers, in LIP track order.</summary>
    public static int ChannelCount => LipTimeline.Tracks.Count;

    /// <summary>The source's signed starting-frame field, s.</summary>
    public int StartingFrame { get; }

    /// <summary>The number of source rows queued between the two neutral keyframes.</summary>
    public int RowCount { get; }

    /// <summary>The explicit effective fSpeechDelay setting, d, in seconds.</summary>
    public float SpeechDelaySeconds { get; }

    /// <summary>The selected policy's single-precision lead q, in seconds.</summary>
    public float LeadInSeconds { get; }

    /// <summary>The initial neutral transition r = min(q, 0.2), in seconds.</summary>
    public float InitialTransitionSeconds { get; }

    /// <summary>The audio start delay from queue submission, truncated to whole milliseconds as PlayAfter receives it.</summary>
    public int AudioDelayMilliseconds { get; }

    /// <summary>The audio start delay A, in seconds.</summary>
    public double AudioDelaySeconds => AudioDelayMilliseconds / 1000d;

    /// <summary>The number of queued keyframes: the initial transition, every row and the neutral tail.</summary>
    public int KeyframeCount => _durations.Length;

    /// <summary>The sum of every keyframe duration, measured in queue time from submission.</summary>
    public double QueueDurationSeconds { get; }

    /// <summary>The explicitly selected head-scaling witness, or null for the existing unscaled schedules.</summary>
    /// <remarks>FNV distinguishes engine defaults from an explicitly selected immutable INI snapshot.</remarks>
    internal string? HeadTrackProfileId { get; }

    /// <summary>Builds the queue, copying the source grid so later evaluation never touches the timeline.</summary>
    /// <param name="timeline">A decoded revision-one LIP grid.</param>
    /// <param name="speechDelaySeconds">The explicitly resolved effective fSpeechDelay; finite negative values are retained by the resolver but unsupported for scheduling.</param>
    /// <param name="cancellationToken">Cancels admission and copying.</param>
    /// <returns>An immutable schedule.</returns>
    /// <exception cref="ArgumentNullException">The timeline is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The delay is not finite.</exception>
    /// <exception cref="NotSupportedException">The finite delay is negative or the source is outside the verified preview profile.</exception>
    public static LipSpeechSchedule Create(LipTimeline timeline, float speechDelaySeconds,
        CancellationToken cancellationToken = default) =>
        CreateCore(timeline, speechDelaySeconds, false, null, cancellationToken);

    /// <summary>Creates the independently traced original Skyrim voice-file speech queue.</summary>
    /// <remarks>
    ///     Original TESV GetStartingDelay (004BC120) rounds the integer lead divided by 30 only at the end.
    ///     SpeakSoundFunction (007BA5B4) retains the lead-plus-GMST sum until the millisecond product is rounded.
    ///     UpdateKeyframes (0063BBC0) retains a head at exact duration and repeatedly merges from current values.
    ///     Shipped TESV 1.9.32 Scatter (00484410) doubles head targets with the three verified Audio setting defaults
    ///     before queue interpolation. Selected INI overrides are not inferred. Retained proof:
    ///     TestOutput/skyrim-le-runtime-dump-20261026/verify/REPORT-from-journal.md, V1 and V5. Its variable-index
    ///     reader survey is not exhaustive; this policy does not claim head-bone motion or qualify other builds.
    ///     The existing cursor supplies an explicit preview cadence; this does not qualify audio buffering,
    ///     cross-utterance blending, head-bone transforms, or live actor binding.
    /// </remarks>
    /// <param name="timeline">The verified revision-one, flags-0x0D original Skyrim grid.</param>
    /// <param name="speechDelaySeconds">The explicitly resolved source fSpeechDelay, without a default.</param>
    /// <param name="cancellationToken">Cancels admission and copying.</param>
    /// <returns>An immutable schedule for the existing speech cursor.</returns>
    /// <exception cref="ArgumentNullException">The timeline is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The delay is not finite.</exception>
    /// <exception cref="NotSupportedException">The source or delay is outside the verified preview profile.</exception>
    public static LipSpeechSchedule CreateOriginalSkyrim(LipTimeline timeline, float speechDelaySeconds,
        CancellationToken cancellationToken = default) =>
        CreateCore(timeline, speechDelaySeconds, true, null, cancellationToken);

    /// <summary>Copies and scales head targets using the explicitly selected New Vegas PC 1.4 default-settings witness.</summary>
    /// <remarks>
    ///     Scatter at 004D5570 multiplies pitch, roll and yaw rows by their settings before queue interpolation.
    ///     This profile uses the witnessed 2.0 defaults, not an inferred effective INI configuration. Face tracks,
    ///     source samples and the existing queue timing are unchanged. Bone binding remains the caller's responsibility.
    /// </remarks>
    /// <param name="timeline">A decoded flags-1 grid explicitly selected for this PC profile.</param>
    /// <param name="speechDelaySeconds">The independently resolved speech delay, without a default.</param>
    /// <param name="cancellationToken">Cancels admission and target copying.</param>
    /// <returns>An immutable schedule carrying the named head-track profile.</returns>
    /// <exception cref="ArgumentNullException">The timeline is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The delay is not finite.</exception>
    /// <exception cref="NotSupportedException">The grid, delay or scaled targets are outside the finite witnessed profile.</exception>
    internal static LipSpeechSchedule CreateWitnessedFnvPcHeadDefaults(LipTimeline timeline, float speechDelaySeconds,
        CancellationToken cancellationToken = default) =>
        CreateWitnessedFnvPcHeadSettings(timeline, speechDelaySeconds, FnvSpeechHeadSettings.Defaults, cancellationToken);

    /// <summary>Copies head targets using the witnessed axis mapping and one immutable explicit settings snapshot.</summary>
    internal static LipSpeechSchedule CreateWitnessedFnvPcHeadSettings(LipTimeline timeline, float speechDelaySeconds,
        FnvSpeechHeadSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return CreateCore(timeline, speechDelaySeconds, false, settings, cancellationToken);
    }

    /// <summary>Copies and scales head targets using the witnessed FO3 PC 1.7.0.4 engine defaults.</summary>
    /// <remarks>
    ///     Scatter 0062D510 applies the three 2.0 defaults before interpolation. Retained FO3-IDENTITY C9/C10
    ///     witnesses establish the same axis mapping, clamp and rotation kernel as FNV; this factory retains a
    ///     separate profile identity and never infers an INI override or a bone target.
    /// </remarks>
    /// <param name="timeline">The explicitly selected flags-1 original LIP grid.</param>
    /// <param name="speechDelaySeconds">The independently resolved source delay, without a fallback.</param>
    /// <param name="cancellationToken">Cancels admission and target copying.</param>
    /// <returns>An immutable schedule owning its copied targets and FO3 profile identity.</returns>
    internal static LipSpeechSchedule CreateWitnessedFallout3PcHeadDefaults(LipTimeline timeline, float speechDelaySeconds,
        CancellationToken cancellationToken = default) =>
        CreateCore(timeline, speechDelaySeconds, false, FnvSpeechHeadSettings.Defaults, cancellationToken,
            Fallout3PcHeadTrackProfileId);

    /// <summary>Shares source admission and queue ownership while retaining the selected timing arithmetic.</summary>
    private static LipSpeechSchedule CreateCore(LipTimeline timeline, float speechDelaySeconds, bool originalSkyrim,
        FnvSpeechHeadSettings? fnvHeadSettings, CancellationToken cancellationToken, string? headTrackProfileId = null)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        cancellationToken.ThrowIfCancellationRequested();
        if (!float.IsFinite(speechDelaySeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(speechDelaySeconds), speechDelaySeconds,
                "fSpeechDelay must be a finite number of seconds.");
        }

        if (speechDelaySeconds < 0f)
        {
            throw new NotSupportedException(
                "A negative fSpeechDelay remains valid source information but is unsupported by the speech preview schedule; it is not clamped or replaced.");
        }

        if (originalSkyrim && (timeline.Flags != 0x0D || timeline.FrameCount == 0))
        {
            throw new NotSupportedException(
                "Original Skyrim speech scheduling requires a nonempty verified flags-0x0D grid.");
        }

        if (fnvHeadSettings is not null && timeline.Flags != 1)
        {
            throw new NotSupportedException("The witnessed FO3/FNV PC head profiles require a flags-1 grid.");
        }

        var channels = ChannelCount;
        var rows = timeline.FrameCount;
        var targets = new float[checked((rows + 2) * channels)];
        for (var row = 0; row < rows; row++)
        {
            if ((row & 1023) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            for (var channel = 0; channel < channels; channel++)
            {
                var value = timeline.GetValue(row, channel);
                if (channel < PhonemeChannelCount && value is < 0f or > 1f)
                {
                    throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                        $"LIP row {row} sets phoneme {LipTimeline.Tracks[channel].Name} to {value:R}, outside [0, 1]. The engine rejects that whole phoneme keyframe but still queues the row's modifiers, so the preview reports the source unsupported instead of desynchronizing the queues."));
                }

                if (channel >= PhonemeChannelCount && Math.Abs(value) >= float.MaxValue)
                {
                    throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                        $"LIP row {row} sets modifier {LipTimeline.Tracks[channel].Name} to the maximum-magnitude float sentinel, which is outside the verified preview profile."));
                }

                if (fnvHeadSettings is not null && channel >= FnvPcSpeechHeadMotion.PitchChannel)
                {
                    value = FnvPcSpeechHeadMotion.ScaleTarget(value, channel, fnvHeadSettings);
                }
                else if (originalSkyrim && channel >= 30) // Sixteen phonemes, then modifiers 14/15/16.
                {
                    value *= 2f;
                    if (!float.IsFinite(value))
                    {
                        throw new NotSupportedException("The original Skyrim LE head target exceeds the finite verified default-settings profile.");
                    }
                }

                targets[(row + 1) * channels + channel] = value;
            }
        }

        var leadFrames = timeline.StartingFrame < 0 ? -(long)timeline.StartingFrame : 0L;
        // TESV divides the integer lead before its final Float32 store; retain the legacy multiplication separately.
        var leadIn = originalSkyrim
            ? (float)(leadFrames / 30d)
            : (float)((float)leadFrames * RowDurationSeconds);
        var initialTransition = MathF.Min(leadIn, MaximumInitialTransitionSeconds);
        var scaled = originalSkyrim
            ? (float)(((double)leadIn + speechDelaySeconds) * 1000d)
            : (float)((float)(leadIn + speechDelaySeconds) * 1000f);
        if (scaled >= 2147483648f)
        {
            throw new NotSupportedException("The LIP lead and fSpeechDelay exceed the audio delay's millisecond range.");
        }

        var durations = new double[rows + 2];
        durations[0] = initialTransition;
        for (var keyframe = 1; keyframe <= rows; keyframe++)
        {
            durations[keyframe] = RowDurationSeconds;
        }

        durations[rows + 1] = NeutralTailSeconds;
        cancellationToken.ThrowIfCancellationRequested();
        return new LipSpeechSchedule(timeline.StartingFrame, speechDelaySeconds, leadIn, (int)scaled, durations,
            targets, originalSkyrim, headTrackProfileId ?? fnvHeadSettings?.ProfileId);
    }

    /// <summary>Returns row j's target endpoint, r + (j + 1) * dt - A, in seconds of decoded audio.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside the source grid.</exception>
    public double GetRowEndpointSeconds(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, RowCount);
        return InitialTransitionSeconds + (row + 1d) * RowDurationSeconds - AudioDelaySeconds;
    }

    /// <summary>Converts a decoded audio position into queue time since submission: position + A.</summary>
    public double GetQueueTimeSeconds(double audioPositionSeconds) => audioPositionSeconds + AudioDelaySeconds;

    /// <summary>Returns one keyframe's duration in seconds: r for the first, dt for each row, 0.2 for the tail.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The keyframe index is outside the queue.</exception>
    public double GetKeyframeDurationSeconds(int keyframe)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(keyframe);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(keyframe, KeyframeCount);
        return _durations[keyframe];
    }

    /// <summary>Returns one keyframe's target weight; the first and last keyframes are neutral (zero).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The keyframe or channel index is outside the queue.</exception>
    public float GetKeyframeTarget(int keyframe, int channel)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(keyframe);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(keyframe, KeyframeCount);
        ArgumentOutOfRangeException.ThrowIfNegative(channel);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(channel, ChannelCount);
        return _targets[keyframe * ChannelCount + channel];
    }

    /// <summary>
    ///     Writes the 33 weights at a decoded audio position by replaying the queue from neutral at a fixed cadence:
    ///     every complete cadence step since submission, then one fractional step for the remainder.
    /// </summary>
    /// <param name="audioPositionSeconds">Seconds since the first decoded audio sample; earlier positions read neutral.</param>
    /// <param name="updatesPerSecond">The explicit preview cadence, 1 to <see cref="MaximumUpdatesPerSecond" />.</param>
    /// <param name="destination">Receives the weights in LIP track order; at least <see cref="ChannelCount" /> long.</param>
    /// <param name="cancellationToken">Cancels the replay.</param>
    /// <exception cref="ArgumentException">The position is not finite or the destination is too short.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The cadence is outside the supported range.</exception>
    public void EvaluateByReplay(double audioPositionSeconds, int updatesPerSecond, Span<float> destination,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RequireDestination(destination);
        Partition(audioPositionSeconds, updatesPerSecond, out var steps, out var remainder);
        var current = destination[..ChannelCount];
        current.Clear();
        var head = 0;
        var headElapsed = 0d;
        var stepSeconds = 1d / updatesPerSecond;
        for (var step = 0L; step < steps; step++)
        {
            if ((step & 4095) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            Advance(ref head, ref headElapsed, current, stepSeconds);
        }

        if (remainder > 0d)
        {
            Advance(ref head, ref headElapsed, current, remainder);
        }
    }

    /// <summary>Rejects a cadence outside 1 to <see cref="MaximumUpdatesPerSecond" /> updates per second.</summary>
    internal static void ValidateCadence(int updatesPerSecond)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(updatesPerSecond, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(updatesPerSecond, MaximumUpdatesPerSecond);
    }

    /// <summary>Requires room for one complete sample.</summary>
    internal static void RequireDestination(Span<float> destination)
    {
        if (destination.Length < ChannelCount)
        {
            throw new ArgumentException("The destination must hold one weight per LIP track.", nameof(destination));
        }
    }

    /// <summary>
    ///     Splits a position into complete cadence steps and a fractional remainder, after clamping queue time to
    ///     [0, <see cref="QueueDurationSeconds" /> + <see cref="ReplayMarginSeconds" />].
    /// </summary>
    internal void Partition(double audioPositionSeconds, int updatesPerSecond, out long steps, out double remainder)
    {
        if (!double.IsFinite(audioPositionSeconds))
        {
            throw new ArgumentException("The audio position must be finite.", nameof(audioPositionSeconds));
        }

        ValidateCadence(updatesPerSecond);
        var queueTime = Math.Clamp(GetQueueTimeSeconds(audioPositionSeconds), 0d,
            QueueDurationSeconds + ReplayMarginSeconds);
        steps = (long)Math.Floor(queueTime * updatesPerSecond);
        remainder = Math.Max(0d, queueTime - steps * (1d / updatesPerSecond));
    }

    /// <summary>
    ///     Applies one update of <paramref name="seconds" />: completed heads become current, then the current
    ///     weights move toward the remaining head by its accumulated elapsed time over its duration. The original
    ///     Skyrim policy retains the head at exact equality and consumes it only after that boundary.
    /// </summary>
    internal void Advance(ref int head, ref double headElapsed, Span<float> current, double seconds)
    {
        if (head >= _durations.Length)
        {
            return;
        }

        var channels = ChannelCount;
        headElapsed = _originalSkyrim
            ? (float)((float)headElapsed + (float)seconds)
            : headElapsed + seconds;
        // The logical zero-length initial neutral is absent from the native queue and is skipped immediately.
        while (head < _durations.Length &&
               (_durations[head] == 0d || (_originalSkyrim
                   ? headElapsed > _durations[head]
                   : headElapsed >= _durations[head])))
        {
            headElapsed = _originalSkyrim
                ? (float)((float)headElapsed - (float)_durations[head])
                : headElapsed - _durations[head];
            _targets.AsSpan(head * channels, channels).CopyTo(current);
            head++;
        }

        if (head >= _durations.Length)
        {
            headElapsed = 0d;
            return;
        }

        var fraction = (float)(headElapsed / _durations[head]);
        var target = _targets.AsSpan(head * channels, channels);
        for (var channel = 0; channel < channels; channel++)
        {
            if (_originalSkyrim)
            {
                // The native merge keeps each product until its final Float32 quantity store.
                current[channel] = (float)(current[channel] * (1d - fraction) + target[channel] * (double)fraction);
            }
            else
            {
                current[channel] += (target[channel] - current[channel]) * fraction;
            }
        }
    }
}
