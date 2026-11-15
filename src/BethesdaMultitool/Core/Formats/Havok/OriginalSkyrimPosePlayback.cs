// SPDX-License-Identifier: 0BSD
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Independent per-evaluator clocks and composed output for one explicitly selected neutral preview.</summary>
/// <remarks>Each call is one original source update. Absolute-time modulo and implicit frame subdivision are deliberately absent.</remarks>
internal sealed class OriginalSkyrimPosePlayback
{
    private readonly OriginalSkyrimPoseDefinition _definition;
    private readonly OriginalSkyrimLoopingClipClock[] _clocks;

    /// <summary>Creates independent crop-start clocks and samples the initial output without advancing elapsed time.</summary>
    /// <param name="definition">Prepared immutable operations and qualified clip timing inputs.</param>
    /// <param name="cancellationToken">Cancels sampling of the initial composed output.</param>
    /// <exception cref="ArgumentNullException"><paramref name="definition" /> is null.</exception>
    /// <exception cref="InvalidDataException">A clip interval or the initial composed output is invalid.</exception>
    /// <exception cref="NotSupportedException">An active composition requires unqualified behavior.</exception>
    /// <exception cref="OperationCanceledException">Initial sampling was canceled.</exception>
    internal OriginalSkyrimPosePlayback(OriginalSkyrimPoseDefinition definition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definition);
        _definition = definition;
        _clocks = definition.Clips.Select(clip => new OriginalSkyrimLoopingClipClock(
            clip.Duration, clip.CropStart, clip.CropEnd, clip.ClockProfile)).ToArray();
        CurrentSample = Compose(_clocks.Select(clock => clock.LocalTime).ToArray(), cancellationToken);
    }

    /// <summary>Elapsed sum of explicit Float32 updates; independent leaf clocks retain their authored wraps.</summary>
    internal double ElapsedSeconds { get; private set; }

    /// <summary>Exclusive unhandled-event boundary; qualified external requests do not truncate frozen-input playback.</summary>
    internal float EndExclusive => _definition.EndExclusive;

    /// <summary>Monotonic successful update identity shared by geometry and visibility.</summary>
    internal long Revision { get; private set; }

    /// <summary>The complete current source sample; no caller can mutate its track arrays.</summary>
    internal Havok2010SplineSample CurrentSample { get; private set; }

    /// <summary>
    /// Checks a fresh capture history's count, update values and aggregate event boundary without changing this playback.
    /// Source clock and composition checks still run when each update is replayed through <see cref="Advance" />.
    /// </summary>
    /// <param name="updateDeltas">At most 100,000 ordered finite nonnegative Float32 elapsed updates; an empty history is valid.</param>
    /// <param name="cancellationToken">Cancels validation between updates.</param>
    /// <exception cref="ArgumentNullException"><paramref name="updateDeltas" /> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The history is too long or contains a negative or nonfinite update.</exception>
    /// <exception cref="NotSupportedException">Accumulated elapsed time reaches or exceeds the exclusive event boundary.</exception>
    /// <exception cref="OperationCanceledException">History validation was canceled.</exception>
    internal void ValidateHistory(IReadOnlyList<float> updateDeltas, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(updateDeltas);
        if (updateDeltas.Count > 100_000)
            throw new ArgumentOutOfRangeException(nameof(updateDeltas), "Neutral preview history exceeds its bounded update count.");
        var elapsed = 0d;
        foreach (var delta in updateDeltas)
        {
            cancellationToken.ThrowIfCancellationRequested();
            elapsed = ValidateDelta(elapsed, delta);
        }
    }

    /// <summary>
    /// Stages every leaf clock and composed sample, then commits after successful sampling. Rejected or canceled updates
    /// leave clocks, elapsed time, revision and current sample unchanged; a valid zero update changes none of them.
    /// </summary>
    /// <param name="deltaSeconds">One finite nonnegative Float32 elapsed update, never an absolute sample time.</param>
    /// <param name="cancellationToken">Cancels sampling or composition before the update is committed.</param>
    /// <exception cref="ArgumentOutOfRangeException">The update is negative, nonfinite or overflows a source clock.</exception>
    /// <exception cref="InvalidDataException">Composition produces invalid transforms or nonfinite float tracks.</exception>
    /// <exception cref="NotSupportedException">Continuation reaches an unhandled event, an unqualified source cycle count or unsupported composition.</exception>
    /// <exception cref="OperationCanceledException">The update was canceled before publication.</exception>
    internal void Advance(float deltaSeconds, CancellationToken cancellationToken = default)
    {
        var elapsed = ValidateDelta(ElapsedSeconds, deltaSeconds);
        cancellationToken.ThrowIfCancellationRequested();
        if (deltaSeconds == 0) return;
        var times = new float[_clocks.Length];
        for (var index = 0; index < times.Length; index++)
        {
            times[index] = _clocks[index].PreviewAdvance(deltaSeconds);
            if (times[index] >= _definition.Clips[index].FirstEventTime)
                throw new NotSupportedException("A source clip reaches its first unhandled event; neutral preview cannot continue into gameplay/AI handling.");
        }
        var sample = Compose(times, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        // PreviewAdvance has validated these identical inputs; no source work remains after this boundary.
        foreach (var clock in _clocks) clock.Advance(deltaSeconds);
        CurrentSample = sample;
        ElapsedSeconds = elapsed;
        Revision++;
    }

    private double ValidateDelta(double elapsed, float delta)
    {
        if (!float.IsFinite(delta) || delta < 0)
            throw new ArgumentOutOfRangeException(nameof(delta), "A neutral preview update must be finite and nonnegative.");
        var next = elapsed + delta;
        if (!double.IsFinite(next) || next >= EndExclusive)
            throw new NotSupportedException("Neutral preview continuation reaches an unhandled clip event; gameplay/AI continuation is not qualified.");
        return next;
    }

    private Havok2010SplineSample Compose(float[] times, CancellationToken cancellationToken)
    {
        // Preparation emits a DAG in child-before-parent order. Every shared source node is sampled once.
        var samples = new Havok2010SplineSample[_definition.Nodes.Length];
        for (var index = 0; index < samples.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            samples[index] = _definition.Nodes[index].Evaluate(samples, times, cancellationToken);
        }
        var result = samples[_definition.RootNode];
        foreach (var transform in result.Transforms)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Finite(transform.Translation) || !Finite(transform.Scale) ||
                !float.IsFinite(transform.Rotation.LengthSquared()) || transform.Rotation.LengthSquared() <= 0)
                throw new InvalidDataException("Neutral composition produced an invalid native transform before clock publication.");
        }
        if (result.Floats.Any(value => !float.IsFinite(value)))
            throw new InvalidDataException("Neutral composition produced a nonfinite visibility track before clock publication.");
        return result;
    }

    private static bool Finite(Vector4 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) &&
        float.IsFinite(value.Z) && float.IsFinite(value.W);
}
