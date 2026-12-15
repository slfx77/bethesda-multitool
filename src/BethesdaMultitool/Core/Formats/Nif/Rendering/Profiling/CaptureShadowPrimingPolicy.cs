namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;

internal enum CaptureShadowPrimingDecision
{
    Ready,
    Retry,
    Fail
}

/// <summary>Bounds coherent capture retries without treating empty shadow cascades as failures.</summary>
internal static class CaptureShadowPrimingPolicy
{
    internal const int MaxPrimeAttempts = 4;
    internal const int CompleteCascadeMask = 0xF;

    // In 256-byte blocks. A reference replay needs b0 (352 bytes: 2). A terrain replay needs b0 (64 bytes: 1) and,
    // at most, the clipmap's draw block (1,392 bytes: 6); the cell terrain's b2 is smaller. A frame can refit all
    // four cascades, draw the moving casters of the two cascades with a static cache on top, and draw one slice of a
    // spread refit. One more block covers the ring's starting offset. Keep this API-neutral.
    private const uint ReferenceReplayBlocks = 2;
    private const uint TerrainReplayBlocks = 1 + 6;
    private const uint RefitsPerFrame = 4 + 1;
    private const uint MovingCasterReplaysPerFrame = 2;

    internal const uint RingReservationBytes =
        ((RefitsPerFrame * (ReferenceReplayBlocks + TerrainReplayBlocks)) +
         (MovingCasterReplaysPerFrame * ReferenceReplayBlocks) + 1) * 256u;

    /// <summary>Decides whether the completed prime may be sampled, retried, or rejected.</summary>
    /// <param name="coherent">Whether capture requires all shadow replays to finish before rendering.</param>
    /// <param name="completedCascadeMask">
    ///     Authoritative replay completion, not submitted-draw availability or occupied depth.
    ///     An empty but completed replay sets its bit just like a populated completed replay.
    /// </param>
    /// <param name="primeAttempts">Number of completed priming attempts, starting at one.</param>
    internal static CaptureShadowPrimingDecision Decide(
        bool coherent, int completedCascadeMask, int primeAttempts)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(primeAttempts, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(primeAttempts, MaxPrimeAttempts);

        if (!coherent || completedCascadeMask == CompleteCascadeMask)
        {
            return CaptureShadowPrimingDecision.Ready;
        }

        return primeAttempts < MaxPrimeAttempts
            ? CaptureShadowPrimingDecision.Retry
            : CaptureShadowPrimingDecision.Fail;
    }
}
