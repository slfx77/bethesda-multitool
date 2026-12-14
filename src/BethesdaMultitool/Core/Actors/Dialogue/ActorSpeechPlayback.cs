using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>Evaluates one prepared actor from its original voice's decoded audio position.</summary>
/// <remarks>
///     This object has no clock and never advances time itself. The native transport supplies positions, including
///     repeated positions while paused and discontinuities after seeking. Source replacement requires a new instance.
///     The caller owns the source leases, exact scene binding and publication of the resulting pre-skin poses.
///     One owner must serialize Sample and Reset calls: the cursor and scratch weights are mutable and not thread-safe.
/// </remarks>
internal sealed class ActorSpeechPlayback
{
    private readonly LipSpeechCursor _cursor;
    private readonly ActorSpeechRig _rig;
    private readonly float[] _weights = new float[LipSpeechSchedule.ChannelCount];

    /// <summary>Prepares the existing deterministic queue using an explicitly resolved source setting.</summary>
    /// <param name="sourceGeneration">The source opening allowed to consume this preparation.</param>
    /// <param name="timeline">The selected response's original, decoded LIP.</param>
    /// <param name="speechDelay">Resolution from complete, explicitly ordered original plugin inventories.</param>
    /// <param name="rig">The actor-shaped, topology-verified face parts.</param>
    /// <param name="updatesPerSecond">The explicit preview replay cadence.</param>
    /// <param name="cancellationToken">Cancels preparation before a usable instance is returned.</param>
    /// <exception cref="InvalidOperationException">No effective speech-delay setting is available.</exception>
    internal ActorSpeechPlayback(long sourceGeneration, LipTimeline timeline, SpeechDelayResolution speechDelay,
        ActorSpeechRig rig, int updatesPerSecond, CancellationToken cancellationToken = default)
        : this(sourceGeneration, timeline, speechDelay, rig, updatesPerSecond, false, null, cancellationToken)
    {
    }

    /// <summary>Selects source scheduling and head-target arithmetic; scene and renderer admission remain the caller's responsibility.</summary>
    private ActorSpeechPlayback(long sourceGeneration, LipTimeline timeline, SpeechDelayResolution speechDelay,
        ActorSpeechRig rig, int updatesPerSecond, bool originalSkyrim, FnvSpeechHeadSettings? headSettings,
        CancellationToken cancellationToken, bool fallout3HeadDefaults = false)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        ArgumentNullException.ThrowIfNull(speechDelay);
        ArgumentNullException.ThrowIfNull(rig);
        cancellationToken.ThrowIfCancellationRequested();
        if (speechDelay.Value is not { } delay)
        {
            throw new InvalidOperationException(speechDelay.Reason);
        }

        SourceGeneration = sourceGeneration;
        SpeechDelay = speechDelay;
        _rig = rig;
        FnvHeadSettings = headSettings;
        var schedule = headSettings is not null
            ? fallout3HeadDefaults
                ? LipSpeechSchedule.CreateWitnessedFallout3PcHeadDefaults(timeline, delay, cancellationToken)
                : LipSpeechSchedule.CreateWitnessedFnvPcHeadSettings(timeline, delay, headSettings, cancellationToken)
            : originalSkyrim
                ? LipSpeechSchedule.CreateOriginalSkyrim(timeline, delay, cancellationToken)
                : LipSpeechSchedule.Create(timeline, delay, cancellationToken);
        Schedule = schedule;
        HeadTrackProfileId = schedule.HeadTrackProfileId;
        _cursor = new LipSpeechCursor(schedule, updatesPerSecond);
    }

    /// <summary>The deterministic speech queue this playback replays, for callers that sample its whole length.</summary>
    internal LipSpeechSchedule Schedule { get; }

    /// <summary>The exact source generation this playback was prepared for.</summary>
    internal long SourceGeneration { get; }

    /// <summary>The immutable actor rig that every attached destination must have proved.</summary>
    internal ActorSpeechRig Rig => _rig;

    /// <summary>The effective setting and all overridden candidates, unchanged.</summary>
    internal SpeechDelayResolution SpeechDelay { get; }

    /// <summary>The explicit source head-weight arithmetic, or null for an unscaled schedule. A profile alone does
    /// not establish any head-bone target.</summary>
    internal string? HeadTrackProfileId { get; }

    /// <summary>The numerical settings used by admitted FO3/FNV head targets; only FNV accepts an explicit INI snapshot.</summary>
    /// <remarks>FO3 reuses the immutable 2/2/2 values; HeadTrackProfileId retains its distinct engine witness.</remarks>
    internal FnvSpeechHeadSettings? FnvHeadSettings { get; }

    /// <summary>The complete replay steps retained by the existing cursor, excluding fractional transport samples.</summary>
    internal long CompletedSteps => _cursor.CompletedSteps;

    /// <summary>Uses the original captured settings of the same explicit source selection as the actor/dialogue view.</summary>
    internal static ActorSpeechPlayback Prepare(long sourceGeneration, LoadOrderSelectionView selectedSources,
        LipTimeline timeline, ActorSpeechRig rig, int updatesPerSecond, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selectedSources);
        return new ActorSpeechPlayback(sourceGeneration, timeline, selectedSources.ResolveSpeechDelay(cancellationToken),
            rig, updatesPerSecond, selectedSources.Records.Game == BethesdaGame.Skyrim, null, cancellationToken);
    }

    /// <summary>Admits witnessed head arithmetic only with this preparation's exact source-bound target.</summary>
    internal static ActorSpeechPlayback Prepare(long sourceGeneration, LoadOrderSelectionView selectedSources,
        LipTimeline timeline, ActorSpeechScenePreparation prepared, int updatesPerSecond,
        CancellationToken cancellationToken = default, FnvSpeechHeadSettings? headSettings = null)
    {
        ArgumentNullException.ThrowIfNull(selectedSources);
        ArgumentNullException.ThrowIfNull(prepared);
        cancellationToken.ThrowIfCancellationRequested();
        if (sourceGeneration != prepared.SourceGeneration)
        {
            throw new InvalidOperationException("The prepared speech actor belongs to a different source generation.");
        }
        if (headSettings is not null && (selectedSources.Records.Game != BethesdaGame.FalloutNewVegas || prepared.HeadTarget is null))
        {
            throw new NotSupportedException("Explicit FNV head settings require the selected source-bound FNV PC head target.");
        }
        if (prepared.HeadTarget is not { } target)
        {
            return Prepare(sourceGeneration, selectedSources, timeline, prepared.Rig, updatesPerSecond, cancellationToken);
        }
        target.ValidateSource(prepared.Scene, sourceGeneration, cancellationToken);
        var identity = ActorSourceIdentity.FromSelectedView(selectedSources);
        var game = selectedSources.Records.Game;
        if (game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas) || prepared.Scene.Game != game ||
            !Equals(target.Source, identity.ResolveWinningRecord?.Invoke(target.Source.LoadOrderFormId)) ||
            !Equals(target.NpcSource, identity.ResolveWinningRecord?.Invoke(target.NpcFormId)))
        {
            throw new InvalidOperationException("The prepared head target does not belong to the selected game's plugin sources.");
        }
        return new ActorSpeechPlayback(sourceGeneration, timeline,
            selectedSources.ResolveSpeechDelay(cancellationToken), prepared.Rig, updatesPerSecond, false,
            headSettings ?? FnvSpeechHeadSettings.Defaults, cancellationToken, fallout3HeadDefaults: game == BethesdaGame.Fallout3);
    }

    /// <summary>Prepares the witnessed FNV PC engine defaults; the renderer separately requires an exact head target.</summary>
    internal static ActorSpeechPlayback CreateWitnessedFnvPcHeadDefaults(long sourceGeneration, LipTimeline timeline,
        SpeechDelayResolution speechDelay, ActorSpeechRig rig, int updatesPerSecond,
        CancellationToken cancellationToken = default) =>
        new(sourceGeneration, timeline, speechDelay, rig, updatesPerSecond, false, FnvSpeechHeadSettings.Defaults, cancellationToken);

    /// <summary>Prepares witnessed FO3 PC defaults; source-bound head admission remains separate from numerical scheduling.</summary>
    internal static ActorSpeechPlayback CreateWitnessedFallout3PcHeadDefaults(long sourceGeneration, LipTimeline timeline,
        SpeechDelayResolution speechDelay, ActorSpeechRig rig, int updatesPerSecond,
        CancellationToken cancellationToken = default) =>
        new(sourceGeneration, timeline, speechDelay, rig, updatesPerSecond, false, FnvSpeechHeadSettings.Defaults,
            cancellationToken, fallout3HeadDefaults: true);

    /// <summary>Samples the actor at the native audio clock without accumulating deformation between frames.</summary>
    /// <param name="sourceGeneration">The still-current source opening.</param>
    /// <param name="audioPosition">Time since the first decoded audio sample, never a wall-clock estimate.</param>
    /// <param name="cancellationToken">Cancels queue replay or geometry evaluation.</param>
    /// <returns>Owned per-part pre-skin poses and explicit unsupported channel information.</returns>
    /// <exception cref="InvalidOperationException">The source has been replaced.</exception>
    internal ActorSpeechFrame Sample(long sourceGeneration, TimeSpan audioPosition,
        CancellationToken cancellationToken = default)
    {
        VerifySource(sourceGeneration, cancellationToken);
        _cursor.Evaluate(audioPosition.TotalSeconds, _weights, cancellationToken);
        return _rig.EvaluateForSource(_weights, SourceGeneration, cancellationToken);
    }

    /// <summary>Restores the actor's original shaped rest pose and resets deterministic seek history.</summary>
    /// <param name="sourceGeneration">The still-current source opening.</param>
    /// <param name="cancellationToken">Cancels before a reset is accepted.</param>
    /// <returns>The exact bound rest poses; this does not alter the live actor's equipment or body pose.</returns>
    internal ActorSpeechFrame Reset(long sourceGeneration, CancellationToken cancellationToken = default)
    {
        VerifySource(sourceGeneration, cancellationToken);
        _cursor.Reset();
        Array.Clear(_weights);
        return _rig.EvaluateForSource(_weights, SourceGeneration, cancellationToken);
    }

    /// <summary>Rejects stale or canceled work before it can mutate this source's cursor.</summary>
    private void VerifySource(long sourceGeneration, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (sourceGeneration != SourceGeneration)
        {
            throw new InvalidOperationException("The dialogue speech source has been replaced.");
        }
    }
}
