using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

/// <summary>
///     What the reference renderer keeps between frames to refresh its tolerant cull before the camera leaves the
///     envelope: the envelope the PUBLISHED batches were culled for, the camera motion over a window of tolerant
///     frames, and how long a staged pose refresh takes. Decisions live in <see cref="ReferenceBatchBuildPolicy" />;
///     this type holds the state and the arithmetic on it, so it is tested headlessly. Render thread only.
/// </summary>
internal sealed class ReferencePoseRefreshState
{
    /// <summary>Observations closer together than this (s) are the same frame and are ignored.</summary>
    internal const double MinimumObservationSeconds = 0.001;

    /// <summary>Observations further apart than this (s) say nothing about the current motion. Also the longest
    /// stretch the motion is ever measured over.</summary>
    internal const double MaximumObservationSeconds = 0.5;

    /// <summary>A frame longer than this (s) inside a staged refresh is a stall, not build time: the host moves
    /// the camera by a timestep clamped to this value, so such a frame never looks like a jump, and the build
    /// measured across it would raise the estimate by the stall.</summary>
    internal const double StalledFrameSeconds = 0.1;

    /// <summary>Shortest stretch (s) the motion is measured over, so a pose that is a tick stale at either end (the
    /// profiler's 16 ms pose timer, a long frame) cannot swing the velocity.</summary>
    internal const double MinimumMotionWindowSeconds = 0.1;

    /// <summary>A camera that has not moved for longer than this (s) is at rest and the run of motion ends.</summary>
    internal const double MotionRestSeconds = 0.05;

    /// <summary>Observations kept; when the ring is full it counts as a full window.</summary>
    internal const int MotionWindowCapacity = 64;

    /// <summary>Least observations a motion is measured over.</summary>
    internal const int MinimumMotionObservations = 3;

    /// <summary>Squared cosine of 60 degrees: a step further than that from the run's displacement (a reversal, a
    /// sharp corner) starts a new run.</summary>
    internal const float MotionDirectionCosineSquared = 0.25f;

    /// <summary>A pose refresh was not needed when the camera is still inside the envelope it replaced this many
    /// build estimates after its publication.</summary>
    internal const double UnneededRefreshEstimates = 2.0;

    private readonly Vector3[] _positions = new Vector3[MotionWindowCapacity];
    private readonly Vector3[] _forwards = new Vector3[MotionWindowCapacity];
    private readonly double[] _seconds = new double[MotionWindowCapacity];
    private int _first;
    private int _count;
    private double _lastMovedSeconds;
    private bool _buildInterrupted;
    private PublishedPose? _replaced;
    private double _replacedDeadlineSeconds;
    private bool _replacedUnneededCarry;

    /// <summary>
    ///     The envelope of the cull the published batches came from: centre, forward, cosine of the cone half-angle
    ///     (1 = exact forward), the FOV, aspect and render radius that cull was made for, and the world Z extent of
    ///     the survivors its build processed (null when none had resident bounds).
    /// </summary>
    internal readonly record struct PublishedPose(
        Vector3 Position,
        Vector3 Forward,
        float ForwardCos,
        float FovYRadians,
        float Aspect,
        float Radius,
        (float Min, float Max)? SceneZExtent);

    /// <summary>The published envelope; null when nothing is published or it came from an exact cull.</summary>
    internal PublishedPose? Published { get; private set; }

    /// <summary>True when a full window of consistent tolerant observations gives a usable motion.</summary>
    internal bool HasMotion { get; private set; }

    /// <summary>Camera velocity in world units per second over the window; zero without motion.</summary>
    internal Vector3 Velocity { get; private set; }

    /// <summary>Camera turn rate in radians per second over the window; zero without motion.</summary>
    internal float AngularSpeed { get; private set; }

    /// <summary>Seconds a staged pose refresh is expected to take from its re-cull to its publication.</summary>
    internal double BuildEstimateSeconds { get; private set; } =
        ReferenceBatchBuildPolicy.InitialBuildEstimateSeconds;

    /// <summary>Stretch (s) the motion is measured over: the build estimate, within
    /// [<see cref="MinimumMotionWindowSeconds" />, <see cref="MaximumObservationSeconds" />].</summary>
    internal double WindowSeconds =>
        Math.Clamp(BuildEstimateSeconds, MinimumMotionWindowSeconds, MaximumObservationSeconds);

    /// <summary>True when the frame before this one could have started a refresh in every respect but the policy's
    /// timing. A synchronous positional exit right after such a frame is one the estimate did not allow.</summary>
    internal bool RefreshRefusedLastFrame { get; private set; }

    /// <summary>
    ///     Records this tolerant frame's camera and measures the motion over the window. The run of motion
    ///     restarts at the previous observation on the first step after rest and on a step turned more than 60
    ///     degrees from the run's displacement; it is dropped after <see cref="MotionRestSeconds" /> without
    ///     movement, by a step of <paramref name="positionSlack" /> or more on any axis (a jump) and by a gap over
    ///     <see cref="MaximumObservationSeconds" />.
    /// </summary>
    internal void ObserveFrame(Vector3 position, Vector3 forward, double nowSeconds, float positionSlack)
    {
        var moved = false;
        if (_count > 0)
        {
            var newest = Index(_count - 1);
            var elapsed = nowSeconds - _seconds[newest];
            if (elapsed < MinimumObservationSeconds)
            {
                return;
            }

            if (elapsed > StalledFrameSeconds)
            {
                // The motion window is kept: the camera did move across the stall.
                _buildInterrupted = true;
            }

            var step = position - _positions[newest];
            moved = step != Vector3.Zero;
            if (elapsed > MaximumObservationSeconds
                || !ReferenceBatchBuildPolicy.ChebyshevWithin(position, _positions[newest], positionSlack))
            {
                // A stale observation or a jump says nothing about the motion, and a staged build measured across
                // it is not a measurement of the build.
                _count = 0;
                _buildInterrupted = true;
            }
            else if (!moved && nowSeconds - _lastMovedSeconds > MotionRestSeconds)
            {
                _count = 0;
            }
            else if (moved && StartsNewRun(step, newest))
            {
                _first = newest;
                _count = 1;
            }
        }

        if (_count == MotionWindowCapacity)
        {
            _first = Index(1);
            _count--;
        }

        if (moved || _count == 0)
        {
            _lastMovedSeconds = nowSeconds;
        }

        var slot = Index(_count);
        _positions[slot] = position;
        _forwards[slot] = forward;
        _seconds[slot] = nowSeconds;
        _count++;
        while (_count > MinimumMotionObservations && nowSeconds - _seconds[Index(1)] >= MaximumObservationSeconds)
        {
            _first = Index(1);
            _count--;
        }

        UpdateMotion();
    }

    /// <summary>Drops the motion history (an exact frame or a world load came between tolerant frames).</summary>
    internal void ForgetMotion()
    {
        _count = 0;
        _buildInterrupted = true;
        HasMotion = false;
        Velocity = Vector3.Zero;
        AngularSpeed = 0f;
    }

    /// <summary>The lead of a tolerant re-cull now (ReferenceBatchBuildPolicy.CullLead); zero without motion.</summary>
    internal Vector3 CullLead(float positionSlack)
    {
        return HasMotion
            ? ReferenceBatchBuildPolicy.CullLead(
                Velocity,
                BuildEstimateSeconds + ReferenceBatchBuildPolicy.PoseRefreshSafetySeconds,
                positionSlack)
            : Vector3.Zero;
    }

    /// <summary>
    ///     Records the envelope of a publication; null for an exact build. When <paramref name="poseRefresh" /> says
    ///     a staged pose refresh replaced a tolerant envelope, the replaced one is kept until
    ///     <see cref="ObserveReplacedEnvelope" /> finds out whether the refresh was needed.
    /// </summary>
    internal void Publish(PublishedPose? pose, bool poseRefresh, double nowSeconds)
    {
        if (poseRefresh && pose is not null && Published is { } replaced)
        {
            // The check of the refresh before this one is still open: the camera never left what it replaced.
            _replacedUnneededCarry |= _replaced is not null;
            _replaced = replaced;
            _replacedDeadlineSeconds = nowSeconds + (UnneededRefreshEstimates * BuildEstimateSeconds);
        }

        Published = pose;
    }

    /// <summary>Forgets the published envelope (the published set was dropped).</summary>
    internal void ClearPublished()
    {
        Published = null;
        _replaced = null;
        _replacedUnneededCarry = false;
    }

    /// <summary>
    ///     True when the camera is inside the envelope of the cull the published batches came from: same FOV, aspect
    ///     and radius (exact compares, as the cull-cache key), forward inside the cone, position inside the box.
    ///     False without a record.
    /// </summary>
    internal bool PublishedContains(
        Vector3 position,
        Vector3 forward,
        float fovYRadians,
        float aspect,
        float radius,
        float positionSlack)
    {
        return Published is { } published
               && Contains(in published, position, forward, fovYRadians, aspect, radius, positionSlack);
    }

    /// <summary>
    ///     Least per-axis slack (units) the camera has left inside the published envelope; negative when outside,
    ///     null without a record.
    /// </summary>
    internal float? SlackLeft(Vector3 position, float positionSlack)
    {
        if (Published is not { } published)
        {
            return null;
        }

        var offset = Vector3.Abs(position - published.Position);
        return positionSlack - MathF.Max(offset.X, MathF.Max(offset.Y, offset.Z));
    }

    /// <summary>Seconds until the camera's position leaves the published envelope at the measured velocity;
    /// positive infinity without motion or record.</summary>
    internal double SecondsToPublishedPositionExit(Vector3 position, float positionSlack)
    {
        return HasMotion && Published is { } published
            ? ReferenceBatchBuildPolicy.SecondsToPositionExit(position - published.Position, Velocity, positionSlack)
            : double.PositiveInfinity;
    }

    /// <summary>Seconds until the camera turns out of the published cone at the measured turn rate; positive
    /// infinity without motion or record, or when it is not turning.</summary>
    internal double SecondsToPublishedConeExit(Vector3 forward)
    {
        if (!HasMotion || Published is not { } published)
        {
            return double.PositiveInfinity;
        }

        var angle = MathF.Acos(Math.Clamp(Vector3.Dot(published.Forward, forward), -1f, 1f));
        var angleSlack = published.ForwardCos >= 1f ? 0f : MathF.Acos(published.ForwardCos);
        return ReferenceBatchBuildPolicy.SecondsToConeExit(angle, AngularSpeed, angleSlack);
    }

    /// <summary>
    ///     Call once per tolerant frame. True on the one frame that shows the last staged pose refresh was not
    ///     needed: the camera is still inside the envelope that refresh replaced
    ///     <see cref="UnneededRefreshEstimates" /> build estimates after its publication, or the next pose refresh
    ///     published before the camera left it.
    /// </summary>
    internal bool ObserveReplacedEnvelope(
        Vector3 position,
        Vector3 forward,
        float fovYRadians,
        float aspect,
        float radius,
        float positionSlack,
        double nowSeconds)
    {
        var unneeded = _replacedUnneededCarry;
        _replacedUnneededCarry = false;
        if (_replaced is { } replaced)
        {
            if (!Contains(in replaced, position, forward, fovYRadians, aspect, radius, positionSlack))
            {
                _replaced = null;
            }
            else if (nowSeconds >= _replacedDeadlineSeconds)
            {
                _replaced = null;
                unneeded = true;
            }
        }

        return unneeded;
    }

    /// <summary>Marks the start of a staged pose refresh whose duration will be measured.</summary>
    internal void BeginBuild()
    {
        _buildInterrupted = false;
    }

    /// <summary>
    ///     Folds a published pose refresh into the estimate: <paramref name="stagedSeconds" /> spent staging
    ///     <paramref name="completedFraction" /> of its work (1 when it completed inside its budget). Ignored when
    ///     the motion window was dropped since <see cref="BeginBuild" />: the time then holds a stall.
    /// </summary>
    internal void CompleteBuild(double stagedSeconds, double completedFraction)
    {
        if (_buildInterrupted)
        {
            return;
        }

        BuildEstimateSeconds = ReferenceBatchBuildPolicy.NextBuildEstimateSeconds(
            BuildEstimateSeconds, stagedSeconds, completedFraction);
    }

    /// <summary>
    ///     Records, once per frame, whether this frame could have started a refresh in every respect but the
    ///     policy's timing (the motion was known and the estimate refused it, or it was not yet time).
    /// </summary>
    internal void NoteRefreshRefused(bool refused)
    {
        RefreshRefusedLastFrame = refused;
    }

    /// <summary>Lowers the estimate after a synchronous rebuild that a refresh should have prevented.</summary>
    internal void NoteMissedRefresh()
    {
        BuildEstimateSeconds = ReferenceBatchBuildPolicy.DecayedBuildEstimateSeconds(BuildEstimateSeconds);
    }

    /// <summary>Back to the state of a new renderer (world load).</summary>
    internal void Reset()
    {
        ForgetMotion();
        ClearPublished();
        RefreshRefusedLastFrame = false;
        BuildEstimateSeconds = ReferenceBatchBuildPolicy.InitialBuildEstimateSeconds;
    }

    private static bool Contains(
        in PublishedPose envelope,
        Vector3 position,
        Vector3 forward,
        float fovYRadians,
        float aspect,
        float radius,
        float positionSlack)
    {
        // Envelope identity: exact compares detect a changed lens or radius, not proximity.
        return envelope.FovYRadians == fovYRadians
               && envelope.Aspect == aspect
               && envelope.Radius == radius
               && ReferenceBatchBuildPolicy.ForwardWithin(envelope.Forward, forward, envelope.ForwardCos)
               && ReferenceBatchBuildPolicy.ChebyshevWithin(position, envelope.Position, positionSlack);
    }

    private int Index(int offset) => (_first + offset) % MotionWindowCapacity;

    // True when a moving step begins a new run: the window so far held no movement, or the step turns more than
    // 60 degrees away from the run's displacement.
    private bool StartsNewRun(Vector3 step, int newest)
    {
        if (_count < 2)
        {
            return false;
        }

        var run = _positions[newest] - _positions[_first];
        if (run == Vector3.Zero)
        {
            return true;
        }

        var along = Vector3.Dot(step, run);
        return along < 0f
               || along * along < MotionDirectionCosineSquared * step.LengthSquared() * run.LengthSquared();
    }

    // Position in the window of the observation the motion is measured from: the latest one that is at least
    // WindowSeconds old with MinimumMotionObservations in the stretch; the oldest when the ring is full; -1 when
    // the run is still too short.
    private int WindowStart()
    {
        var newestSeconds = _seconds[Index(_count - 1)];
        var window = WindowSeconds;
        for (var i = _count - MinimumMotionObservations; i >= 0; i--)
        {
            if (newestSeconds - _seconds[Index(i)] >= window)
            {
                return i;
            }
        }

        return _count == MotionWindowCapacity ? 0 : -1;
    }

    private void UpdateMotion()
    {
        HasMotion = false;
        Velocity = Vector3.Zero;
        AngularSpeed = 0f;
        var start = WindowStart();
        if (start < 0)
        {
            return;
        }

        var from = Index(start);
        var newest = Index(_count - 1);
        var seconds = (float)(_seconds[newest] - _seconds[from]);
        var velocity = (_positions[newest] - _positions[from]) / seconds;
        var cosine = Math.Clamp(Vector3.Dot(_forwards[from], _forwards[newest]), -1f, 1f);
        var angularSpeed = _forwards[from] == _forwards[newest] ? 0f : MathF.Acos(cosine) / seconds;
        if (velocity == Vector3.Zero
            || !float.IsFinite(velocity.X) || !float.IsFinite(velocity.Y) || !float.IsFinite(velocity.Z)
            || !float.IsFinite(angularSpeed))
        {
            return;
        }

        HasMotion = true;
        Velocity = velocity;
        AngularSpeed = angularSpeed;
    }
}
