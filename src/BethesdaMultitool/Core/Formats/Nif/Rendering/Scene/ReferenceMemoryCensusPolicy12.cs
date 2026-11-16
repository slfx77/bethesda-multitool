using System.Numerics;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

/// <summary>What the live mesh-cache readers stand on this frame; the frame log carries the number.</summary>
internal enum CensusCoverage
{
    /// <summary>The live memory policy is off (an exact pass): the census is suspended.</summary>
    Off = 0,

    /// <summary>A published census covers the camera.</summary>
    Covered = 1,

    /// <summary>No census was published in this world yet: stand-in.</summary>
    NoCensus = 2,

    /// <summary>The camera left the published census's coverage: stand-in.</summary>
    Escaped = 3,

    /// <summary>The visibility key or the world changed since the published census: stand-in.</summary>
    Superseded = 4,

    /// <summary>The drawn radius grew past the published census's radius: stand-in.</summary>
    RadiusGrew = 5,

    /// <summary>No published census covers the camera and the last one gathered overflowed its bounds.</summary>
    Overflowed = 6,

    /// <summary>A resolved bound grew past the published census's spare margin since it began: stand-in.</summary>
    BoundsGrew = 7
}

/// <summary>Why an in-flight census was cancelled; the frame log carries the number.</summary>
internal enum CensusCancelReason
{
    /// <summary>Not cancelled.</summary>
    None = 0,

    /// <summary>The camera left the coverage the in-flight census can give.</summary>
    Escaped = 1,

    /// <summary>The visibility key changed.</summary>
    Visibility = 2,

    /// <summary>The drawn radius changed.</summary>
    Radius = 3,

    /// <summary>The world was replaced or the renderer disposed.</summary>
    World = 4,

    /// <summary>The census reached a storage bound.</summary>
    Overflow = 5
}

/// <summary>The census pass's state at the end of a frame; the frame log carries the number.</summary>
internal enum CensusPhase
{
    /// <summary>Nothing is being gathered.</summary>
    Idle = 0,

    /// <summary>A census is being gathered in slices.</summary>
    Gathering = 1,

    /// <summary>A census completed (and, in the renderer, was published this frame).</summary>
    Published = 2,

    /// <summary>A census reached a storage bound and was not published.</summary>
    Overflowed = 3
}

/// <summary>
///     The pure decisions of the live memory census: its envelope slack, the coverage it gives, when a census starts,
///     when an in-flight one is cancelled, and the slice budget. Units are world units; one cell is
///     <see cref="WorldGridConstants.CellSize" />.
/// </summary>
internal static class ReferenceMemoryCensusPolicy12
{
    /// <summary>Smallest per-axis slack, in cells.</summary>
    internal const float MinSlackCells = 1f;

    /// <summary>Largest per-axis slack, in cells.</summary>
    internal const float MaxSlackCells = 4f;

    /// <summary>Slack as a fraction of the drawn radius, before the clamp.</summary>
    internal const float SlackRadiusFraction = 0.25f;

    /// <summary>Straight-line terms take this multiple of the per-axis slack (just above root 2).</summary>
    internal const float RadialSlackFactor = 1.41422f;

    /// <summary>Slice budget multiple while the readers are on the stand-in.</summary>
    internal const double StandInBudgetMultiple = 4.0;

    /// <summary>Consecutive escaped cancels without a publication after which the budget returns to its base.</summary>
    internal const int EscapeStreakLimit = 3;

    /// <summary>Included placements per census (2^25); a larger census overflows and is never published.</summary>
    internal const int MaxCensusPlacements = 1 << 25;

    /// <summary>Distinct admission keys per census (2^18); also bounds its path set and the stand-in set.</summary>
    internal const int MaxCensusKeys = 1 << 18;

    /// <summary>Per-axis envelope slack S: a quarter of the drawn radius, clamped to 1 to 4 cells.</summary>
    /// <param name="radius">Drawn radius in world units.</param>
    /// <returns>The slack in world units.</returns>
    internal static float EnvelopeSlack(float radius) => Math.Clamp(
        radius * SlackRadiusFraction,
        MinSlackCells * WorldGridConstants.CellSize,
        MaxSlackCells * WorldGridConstants.CellSize);

    /// <summary>
    ///     Coverage reach C: the per-axis camera offset from the census origin up to which a census covers. Every
    ///     drawn establishment within the cull's position slack of the camera stays inside the census envelope.
    /// </summary>
    /// <param name="slack">The census's per-axis slack S.</param>
    /// <param name="cullPositionSlack">The drawn cull's per-axis pose window.</param>
    /// <returns>S less twice the pose window.</returns>
    internal static float CoverageReach(float slack, float cullPositionSlack) => slack - (2f * cullPositionSlack);

    /// <summary>Largest per-axis distance between two points (Chebyshev).</summary>
    /// <param name="a">First point.</param>
    /// <param name="b">Second point.</param>
    /// <returns>The Chebyshev distance.</returns>
    internal static float ChebyshevDistance(Vector2 a, Vector2 b) =>
        MathF.Max(MathF.Abs(a.X - b.X), MathF.Abs(a.Y - b.Y));

    /// <summary>Whether a census at (origin, radius, slack) covers a camera at (camera, cameraRadius).</summary>
    /// <param name="origin">Census origin.</param>
    /// <param name="radius">Drawn radius the census was gathered at.</param>
    /// <param name="slack">The census's per-axis slack.</param>
    /// <param name="camera">Camera position.</param>
    /// <param name="cameraRadius">Current drawn radius.</param>
    /// <param name="cullPositionSlack">The drawn cull's per-axis pose window.</param>
    /// <returns>True when the radius did not grow and the Chebyshev offset is at most the coverage reach.</returns>
    internal static bool Covers(Vector2 origin, float radius, float slack, Vector2 camera, float cameraRadius,
        float cullPositionSlack) =>
        cameraRadius <= radius && ChebyshevDistance(camera, origin) <= CoverageReach(slack, cullPositionSlack);

    /// <summary>Classifies what the readers stand on, in the stated order.</summary>
    /// <param name="hasPublished">A census was published in this world.</param>
    /// <param name="superseded">Its visibility key or world differ from the current ones.</param>
    /// <param name="radiusGrew">The drawn radius exceeds its radius.</param>
    /// <param name="covers">It covers the camera.</param>
    /// <param name="overflowLatched">The last census gathered overflowed and stays latched.</param>
    /// <param name="boundsGrew">A resolved bound grew past the census's spare margin (C.4).</param>
    /// <returns>The coverage.</returns>
    internal static CensusCoverage Classify(bool hasPublished, bool superseded, bool radiusGrew, bool covers,
        bool overflowLatched, bool boundsGrew = false)
    {
        if (hasPublished && !superseded && !radiusGrew && covers && !boundsGrew)
        {
            return CensusCoverage.Covered;
        }
        if (overflowLatched)
        {
            return CensusCoverage.Overflowed;
        }
        if (!hasPublished)
        {
            return CensusCoverage.NoCensus;
        }
        if (superseded)
        {
            return CensusCoverage.Superseded;
        }
        if (radiusGrew)
        {
            return CensusCoverage.RadiusGrew;
        }
        return covers ? CensusCoverage.BoundsGrew : CensusCoverage.Escaped;
    }

    /// <summary>
    ///     Whether resolved-bounds growth since a census began stays inside its spare margin (C.4): every placement
    ///     it tested is still inside its reach when the reach grew by at most the growth. With distance LOD on any
    ///     growth fails, because the small-prop gate depends on the radius itself.
    /// </summary>
    /// <param name="offset">Chebyshev camera offset from the census origin.</param>
    /// <param name="coverageReach">The census's coverage reach C.</param>
    /// <param name="boundsGrowth">The largest enlargement bound since the census began.</param>
    /// <param name="distanceLod">Whether the small-prop distance LOD is on.</param>
    /// <returns>True when the growth is covered.</returns>
    internal static bool BoundsGrowthCovered(float offset, float coverageReach, float boundsGrowth,
        bool distanceLod) =>
        boundsGrowth <= 0f || (!distanceLod && offset + boundsGrowth <= coverageReach);

    /// <summary>Whether a new census begins this frame.</summary>
    /// <param name="gathering">A census is in flight.</param>
    /// <param name="overflowLatched">An overflow is latched; nothing restarts until it clears.</param>
    /// <param name="coverage">This frame's coverage.</param>
    /// <param name="offset">Chebyshev camera offset from the published origin.</param>
    /// <param name="coverageReach">The published census's coverage reach C.</param>
    /// <param name="radiusChanged">The drawn radius differs from the published census's.</param>
    /// <param name="refreshQueued">A bounds refresh is queued.</param>
    /// <returns>True when a census should begin now.</returns>
    internal static bool ShouldStart(bool gathering, bool overflowLatched, CensusCoverage coverage, float offset,
        float coverageReach, bool radiusChanged, bool refreshQueued)
    {
        if (gathering || overflowLatched)
        {
            return false;
        }
        return coverage != CensusCoverage.Covered || radiusChanged || refreshQueued || offset >= coverageReach / 2f;
    }

    /// <summary>Why an in-flight census must be cancelled, in the stated order.</summary>
    /// <param name="worldChanged">The renderer's world generation differs from the census's.</param>
    /// <param name="visibilityChanged">The visibility key differs from the census's.</param>
    /// <param name="radiusChanged">The drawn radius differs from the census's.</param>
    /// <param name="escaped">The census can no longer cover the camera.</param>
    /// <returns>The first reason that applies, or <see cref="CensusCancelReason.None" />.</returns>
    internal static CensusCancelReason InFlightCancelReason(bool worldChanged, bool visibilityChanged,
        bool radiusChanged, bool escaped)
    {
        if (worldChanged)
        {
            return CensusCancelReason.World;
        }
        if (visibilityChanged)
        {
            return CensusCancelReason.Visibility;
        }
        if (radiusChanged)
        {
            return CensusCancelReason.Radius;
        }
        return escaped ? CensusCancelReason.Escaped : CensusCancelReason.None;
    }

    /// <summary>The census's slice budget this frame: four times the base on a stand-in until three escapes.</summary>
    /// <param name="baseMilliseconds">The batch build's slice budget.</param>
    /// <param name="standIn">The readers are on the stand-in.</param>
    /// <param name="escapeStreak">Consecutive escaped cancels since the last publication.</param>
    /// <returns>The budget in milliseconds.</returns>
    internal static double SliceBudgetMilliseconds(double baseMilliseconds, bool standIn, int escapeStreak) =>
        standIn && escapeStreak < EscapeStreakLimit ? StandInBudgetMultiple * baseMilliseconds : baseMilliseconds;
}
