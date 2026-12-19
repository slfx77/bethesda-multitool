namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     Controls when an export render pass pays for the resolve, tonemap, GPU-to-CPU copy, fence wait,
///     and CPU readback. A strictly-settled pass is eligible under every mode; the broader modes also
///     admit bounded fallbacks after the loose-complete grace or overall settle timeout expires.
/// </summary>
internal enum ExportTileCapturePolicy
{
    FullySettledOnly,
    CompleteOrFullySettled,
    Always,

    /// <summary>
    ///     Also a pass whose reference renderer drew nothing (<c>WorldRenderStats.ReferencePassAbandoned</c>): the last
    ///     escape, so a tile whose every pass is abandoned still ends.
    /// </summary>
    AlwaysEvenWithoutReferences
}

/// <summary>Pure capture decision shared by the UI render path and its non-Windows tests.</summary>
internal static class ExportTileCaptureDecision
{
    /// <summary>
    ///     How long a render may stay merely "complete" (rather than fully settled) before the
    ///     exporter accepts it. One keyboard-scale pause: long enough that a still-streaming scene
    ///     keeps resetting it, short enough that a genuinely finished tile is not held hostage by a
    ///     single lagging asset.
    /// </summary>
    public static readonly TimeSpan LooseCompleteSettleGrace = TimeSpan.FromSeconds(1.5);

    /// <summary>
    ///     The escalation ladder the tile loop walks while waiting for streaming to settle:
    ///     strict by default, relaxing to "complete counts" once the loose grace matures, and
    ///     finally to "take whatever is on screen" once the overall settle timeout expires.
    ///     <para>
    ///         The timeout deliberately wins over the grace — it is the hard time box, so it must
    ///         not be masked by the softer condition.
    ///     </para>
    /// </summary>
    /// <param name="looseGraceElapsed">The pass has been complete for <see cref="LooseCompleteSettleGrace" />.</param>
    /// <param name="settleTimedOut">The tile has waited the whole settle time box.</param>
    /// <param name="abandonedPassTimedOut">
    ///     The tile has waited <see cref="AbandonedPassTimeoutFactor" /> time boxes: even a pass that drew no placed
    ///     object is taken.
    /// </param>
    public static ExportTileCapturePolicy ResolveCapturePolicy(
        bool looseGraceElapsed, bool settleTimedOut, bool abandonedPassTimedOut = false)
    {
        if (abandonedPassTimedOut)
        {
            return ExportTileCapturePolicy.AlwaysEvenWithoutReferences;
        }

        if (settleTimedOut)
        {
            return ExportTileCapturePolicy.Always;
        }

        return looseGraceElapsed
            ? ExportTileCapturePolicy.CompleteOrFullySettled
            : ExportTileCapturePolicy.FullySettledOnly;
    }

    /// <summary>
    ///     Whether a captured tile should carry the "saved before streaming settled" warning.
    ///     <para>
    ///         A complete frame whose loose grace matured exits silently even if the global timeout
    ///         matured at the same instant — it was captured on merit, not by the time box. Only a
    ///         tile taken purely because the clock ran out warns.
    ///     </para>
    /// </summary>
    public static bool ShouldWarnPartialStreaming(
        bool isFullySettled,
        bool isComplete,
        bool looseGraceElapsed,
        bool settleTimedOut)
    {
        var capturedByGrace = looseGraceElapsed && isComplete;
        return !isFullySettled && settleTimedOut && !capturedByGrace;
    }

    /// <summary>
    ///     How many settle time boxes a tile waits before it takes a pass that drew no placed object. Such a pass
    ///     (its ring slot full, or a batch build lost to eviction three times) is a blank the next pass usually fills:
    ///     taken at the time box, a whole tile came out without its objects (owner report of December 19: REPCONN's
    ///     meshes missing from a 1x orthographic export).
    /// </summary>
    public const int AbandonedPassTimeoutFactor = 2;

    public static bool ShouldCapture(
        ExportTileCapturePolicy policy,
        bool isComplete,
        bool isFullySettled,
        bool referencesAbandoned = false)
    {
        // Keep strict settlement independent of IsComplete so an inconsistent stats producer cannot
        // make a strictly-settled frame miss its only readback. Switch on policy first so an invalid
        // enum is rejected even when the status would otherwise be eligible.
        return policy switch
        {
            ExportTileCapturePolicy.FullySettledOnly => isFullySettled && !referencesAbandoned,
            ExportTileCapturePolicy.CompleteOrFullySettled => (isFullySettled || isComplete) && !referencesAbandoned,
            ExportTileCapturePolicy.Always => !referencesAbandoned,
            ExportTileCapturePolicy.AlwaysEvenWithoutReferences => true,
            _ => throw new ArgumentOutOfRangeException(nameof(policy), policy, "Unknown export capture policy.")
        };
    }
}
