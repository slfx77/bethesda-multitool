using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

/// <summary>
///     Pure decision boundary for keeping the published reference batches visible while a refresh
///     is rebuilt incrementally. Every structural invariant is explicit so a soft first blocker
///     cannot mask a later origin, eviction, cull-epoch, or transparency-routing change.
/// </summary>
internal static class ReferenceBatchBuildPolicy
{
    /// <summary>
    ///     Returns true when a published snapshot has no unresolved work that a timer-driven
    ///     rebuild could advance. Hard identity changes (cull epoch, origin, eviction, routing)
    ///     remain independent invalidators; this only suppresses the periodic refresh of an
    ///     otherwise identical snapshot.
    /// </summary>
    public static bool CanSkipPeriodicRefresh(
        bool buildQuiesced,
        bool hasMissingMeshes,
        bool missingMeshesStalled,
        int pendingMaterializationRetries)
    {
        return buildQuiesced
               && pendingMaterializationRetries == 0
               && (!hasMissingMeshes || missingMeshesStalled);
    }

    public static bool CanAmortize(
        bool streamingThrottled,
        bool refreshOnlyBlocker,
        bool cullCacheHit,
        bool publishedBuildValid,
        bool cullEpochMatches,
        bool renderOriginMatches,
        bool evictionGenerationMatches,
        bool streamRoutingMatches)
    {
        return streamingThrottled
               && refreshOnlyBlocker
               && cullCacheHit
               && publishedBuildValid
               && cullEpochMatches
               && renderOriginMatches
               && evictionGenerationMatches
               && streamRoutingMatches;
    }

    /// <summary>Slice budget (ms) of an urgent staged build. A Morrowind frame without a slice measures about
    /// 8.8 ms of body, so 3 ms keeps a slice frame near 12 ms, and near 16 ms when the same frame also refreshes
    /// every transparent draw and runs a census slice: under the 16.7 ms vsync interval.</summary>
    public const double PoseRefreshBudgetMilliseconds = 3.0;

    /// <summary>Least slice (ms) on a frame whose cull already used the budget, so a cursor always advances.</summary>
    public const double MinimumSliceMilliseconds = 0.5;

    /// <summary>Margin (s) between a pose refresh's predicted publication and the envelope exit (3 frames).</summary>
    public const double PoseRefreshSafetySeconds = 0.05;

    /// <summary>Below this fraction of the build estimate a staged build cannot finish in time, so none starts
    /// and the exit keeps the synchronous path (fast turns, very fast moves are not made worse).</summary>
    public const double PoseRefreshHopelessFraction = 0.5;

    /// <summary>Build estimate (s) before any pose refresh completed: 12 frames at 60 Hz.</summary>
    public const double InitialBuildEstimateSeconds = 0.2;

    /// <summary>Smallest build estimate (s): two frames at 60 Hz.</summary>
    public const double MinimumBuildEstimateSeconds = 1.0 / 30.0;

    /// <summary>Largest build estimate (s): sixty frames at 60 Hz.</summary>
    public const double MaximumBuildEstimateSeconds = 1.0;

    /// <summary>Greatest LENGTH of the cull lead as a fraction of the position slack; 0.75 x 512 = 384 keeps the
    /// camera that triggered a re-cull at least 128 units inside the new envelope on every axis and radially.</summary>
    public const float LeadFractionOfSlack = 0.75f;

    /// <summary>A refresh starts only when the position exit is at most this fraction of the led crossing time:
    /// the refreshed envelope then reaches at least as far beyond the published face as the camera still has to
    /// travel to that face. It keeps a build that cannot finish inside one crossing from being staged.</summary>
    public const double PoseRefreshGainFraction = 0.5;

    /// <summary>Factor applied to the build estimate when the camera's position left the published envelope and the
    /// frame had to rebuild synchronously although the motion was known: the way back from a too-high
    /// estimate.</summary>
    public const double MissedRefreshEstimateDecay = 0.9;

    /// <summary>Least fraction of its work a staged build that was finished early is scaled by, so one measurement
    /// reads at most ten times the staged time.</summary>
    public const double MinimumMeasuredBuildFraction = 0.1;

    /// <summary>Build trigger code of a staged pose refresh (ReferenceRenderer12.BatchReuseBlocker.PoseRefresh).
    /// Not 4, which capture settlement treats as FrameCeiling maintenance.</summary>
    public const int PoseRefreshTriggerCode = 11;

    /// <summary>
    ///     Angular bound of the tolerant envelope: true when <paramref name="current" /> is no further from
    ///     <paramref name="cached" /> than the cone whose cosine is <paramref name="cosSlack" />. A cosine of 1 or more
    ///     means no widening was applied and is an exact compare (a Dot test would be flaky at 0.99999994). Both
    ///     vectors are unit.
    /// </summary>
    public static bool ForwardWithin(Vector3 cached, Vector3 current, float cosSlack)
    {
        return cosSlack >= 1f ? cached == current : Vector3.Dot(cached, current) >= cosSlack;
    }

    /// <summary>Per-axis (Chebyshev) drift bound of the tolerant envelope; strict.</summary>
    public static bool ChebyshevWithin(Vector3 a, Vector3 b, float slack)
    {
        return MathF.Abs(a.X - b.X) < slack
               && MathF.Abs(a.Y - b.Y) < slack
               && MathF.Abs(a.Z - b.Z) < slack;
    }

    /// <summary>
    ///     Seconds until a camera moving at <paramref name="velocity" /> (units/s) leaves the per-axis box of
    ///     half-width <paramref name="positionSlack" /> around the cull centre (strict, as
    ///     <see cref="ChebyshevWithin" />). <paramref name="offset" /> is camera minus cull centre; an axis moving
    ///     toward the centre exits through the far side. 0 when any axis is already at or beyond the slack; positive
    ///     infinity when nothing moves.
    /// </summary>
    public static double SecondsToPositionExit(Vector3 offset, Vector3 velocity, float positionSlack)
    {
        return Math.Min(
            AxisExitSeconds(offset.X, velocity.X, positionSlack),
            Math.Min(
                AxisExitSeconds(offset.Y, velocity.Y, positionSlack),
                AxisExitSeconds(offset.Z, velocity.Z, positionSlack)));
    }

    /// <summary>
    ///     Seconds until a camera turning at <paramref name="angularSpeed" /> (rad/s) leaves the cone of
    ///     <paramref name="angleSlack" /> around the cull forward, <paramref name="angleFromCullForward" /> of which
    ///     is used. The angle is assumed to grow at the full turn rate. Positive infinity when not turning; 0 when
    ///     turning at or beyond the slack.
    /// </summary>
    public static double SecondsToConeExit(float angleFromCullForward, float angularSpeed, float angleSlack)
    {
        if (!(angularSpeed > 0f))
        {
            return double.PositiveInfinity;
        }

        return Math.Max(0.0, (angleSlack - (double)angleFromCullForward) / angularSpeed);
    }

    /// <summary>
    ///     Seconds for a camera moving at <paramref name="velocity" /> to travel from where it is to the far face of
    ///     an envelope whose centre is <paramref name="lead" /> ahead of it: the least, over the moving axes, of
    ///     (|lead| + slack) / speed. Positive infinity when nothing moves.
    /// </summary>
    public static double LedCrossingSeconds(Vector3 lead, Vector3 velocity, float positionSlack)
    {
        return Math.Min(
            AxisCrossingSeconds(lead.X, velocity.X, positionSlack),
            Math.Min(
                AxisCrossingSeconds(lead.Y, velocity.Y, positionSlack),
                AxisCrossingSeconds(lead.Z, velocity.Z, positionSlack)));
    }

    /// <summary>
    ///     True when a staged pose refresh should start now. Only the position starts one: its exit must be near
    ///     enough (the build estimate plus <see cref="PoseRefreshSafetySeconds" />, and no more than
    ///     <see cref="PoseRefreshGainFraction" /> of <paramref name="ledCrossingSeconds" />). The refresh must not be
    ///     hopeless (the earlier of the position and the cone exit leaves time for
    ///     <see cref="PoseRefreshHopelessFraction" /> of the build), and the camera must not turn out of the staged
    ///     cone, which is centred on this frame's forward, before it publishes.
    /// </summary>
    public static bool IsPoseRefreshDue(
        bool hasMotion,
        double secondsToPositionExit,
        double secondsToConeExit,
        double buildEstimateSeconds,
        double ledCrossingSeconds,
        float angularSpeed,
        float angleSlack)
    {
        if (!hasMotion)
        {
            return false;
        }

        var latestStart = Math.Min(
            buildEstimateSeconds + PoseRefreshSafetySeconds,
            ledCrossingSeconds * PoseRefreshGainFraction);
        var hopeless = buildEstimateSeconds * PoseRefreshHopelessFraction;
        return secondsToPositionExit <= latestStart
               && Math.Min(secondsToPositionExit, secondsToConeExit) >= hopeless
               && angularSpeed * (buildEstimateSeconds + PoseRefreshSafetySeconds) <= angleSlack;
    }

    /// <summary>
    ///     Offset from the camera to the centre of a tolerant re-cull: where the camera is predicted to be after
    ///     <paramref name="leadSeconds" />, scaled down to a length of <see cref="LeadFractionOfSlack" /> of the slack
    ///     so the camera stays inside the new envelope on every axis and radially. Zero for non-finite input or
    ///     non-positive time.
    /// </summary>
    public static Vector3 CullLead(Vector3 velocity, double leadSeconds, float positionSlack)
    {
        if (!double.IsFinite(leadSeconds) || leadSeconds <= 0.0)
        {
            return Vector3.Zero;
        }

        var lead = velocity * (float)leadSeconds;
        var length = lead.Length();
        if (!float.IsFinite(length))
        {
            return Vector3.Zero;
        }

        var cap = positionSlack * LeadFractionOfSlack;
        return length > cap ? lead * (cap / length) : lead;
    }

    /// <summary>
    ///     Next estimate (s) of a staged pose refresh from one measurement: <paramref name="stagedSeconds" /> spent
    ///     staging <paramref name="completedFraction" /> of the build's work (1 for a build that completed inside its
    ///     budget; the fraction done before the frame that finished it early otherwise, taken as at least
    ///     <see cref="MinimumMeasuredBuildFraction" />). Rises at once to a slower measurement and decays halfway
    ///     toward a faster one. Clamped to [<see cref="MinimumBuildEstimateSeconds" />,
    ///     <see cref="MaximumBuildEstimateSeconds" />]. A non-finite or non-positive input keeps the previous value.
    /// </summary>
    public static double NextBuildEstimateSeconds(double previous, double stagedSeconds, double completedFraction)
    {
        if (!double.IsFinite(stagedSeconds) || stagedSeconds <= 0.0 || !(completedFraction > 0.0))
        {
            return previous;
        }

        var measured = stagedSeconds / Math.Clamp(completedFraction, MinimumMeasuredBuildFraction, 1.0);
        var next = Math.Max(measured, 0.5 * (previous + measured));
        return Math.Clamp(next, MinimumBuildEstimateSeconds, MaximumBuildEstimateSeconds);
    }

    /// <summary>The estimate (s) after a refresh it did not allow was missed: lowered by
    /// <see cref="MissedRefreshEstimateDecay" />, not below <see cref="MinimumBuildEstimateSeconds" />.</summary>
    public static double DecayedBuildEstimateSeconds(double previous)
    {
        return Math.Max(MinimumBuildEstimateSeconds, previous * MissedRefreshEstimateDecay);
    }

    /// <summary>
    ///     How a frame that does not reuse the published batches builds. A frame whose camera left the published
    ///     envelope must publish before it draws: it finishes a valid staged continuation (whose envelope this
    ///     frame's cull cache accepted) or builds synchronously; it never slices.
    /// </summary>
    public static ReferenceBatchBuildMode ResolveBuildMode(
        bool canAmortize,
        bool publishedEnvelopeLeft,
        bool validStagedContinuation)
    {
        if (!canAmortize)
        {
            return ReferenceBatchBuildMode.Synchronous;
        }

        if (!publishedEnvelopeLeft)
        {
            return ReferenceBatchBuildMode.Slice;
        }

        return validStagedContinuation ? ReferenceBatchBuildMode.FinishNow : ReferenceBatchBuildMode.Synchronous;
    }

    /// <summary>
    ///     Budget (ms) of this frame's slice. An urgent slice (a pose refresh, or a newer cull's build while the
    ///     camera is about to leave the published envelope) gets <see cref="PoseRefreshBudgetMilliseconds" /> minus
    ///     the cull this frame already ran, never below <see cref="MinimumSliceMilliseconds" />. Every other slice
    ///     keeps the soft budget unchanged.
    /// </summary>
    public static double SliceBudgetMilliseconds(
        bool urgent,
        double softBudgetMilliseconds,
        double cullMilliseconds)
    {
        if (!urgent)
        {
            return softBudgetMilliseconds;
        }

        var cull = cullMilliseconds > 0.0 ? cullMilliseconds : 0.0;
        return Math.Max(MinimumSliceMilliseconds, PoseRefreshBudgetMilliseconds - cull);
    }

    private static double AxisExitSeconds(float offset, float velocity, float slack)
    {
        if (!(MathF.Abs(offset) < slack))
        {
            return 0.0;
        }

        if (velocity > 0f)
        {
            return (slack - (double)offset) / velocity;
        }

        if (velocity < 0f)
        {
            return (slack + (double)offset) / -velocity;
        }

        return double.PositiveInfinity;
    }

    private static double AxisCrossingSeconds(float lead, float velocity, float slack)
    {
        var speed = MathF.Abs(velocity);
        return speed > 0f ? (MathF.Abs(lead) + (double)slack) / speed : double.PositiveInfinity;
    }
}
