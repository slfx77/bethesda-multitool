using System.Numerics;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     One frame's share of a time-sliced cascade refit: slice <see cref="Index" /> of <see cref="Count" />. A caster
///     belongs to the slice its owner mesh's identity falls into, which cannot change while the mesh is resident, so
///     the slices of one build submit disjoint sets of meshes and together submit every resident mesh once. A caster
///     without an owner mesh draws in the last slice, with the terrain. The default value is the whole refit.
/// </summary>
internal readonly record struct ShadowSlice(int Index, int Count)
{
    /// <summary>True when this is not a slice at all but the whole replay.</summary>
    public bool IsWhole => Count <= 1;

    /// <summary>True for the slice that finishes its build (and for the whole replay).</summary>
    public bool IsLast => Index >= Count - 1;

    /// <summary>True when a caster owned by <paramref name="owner" /> draws in this slice.</summary>
    public bool Includes(object? owner) =>
        Count <= 1 ||
        (owner is null ? IsLast : ShadowRefitSlicePolicy.SliceOf(RuntimeHelpers.GetHashCode(owner), Count) == Index);
}

/// <summary>
///     When a sun-shadow cascade refit is spread over several frames and how its casters are divided. The cost of a
///     cascade replay follows its distinct draws (about 4 to 5 microseconds a draw on the measured routes), so a refit
///     whose draws exceed one frame's budget is cut into that many slices.
/// </summary>
internal static class ShadowRefitSlicePolicy
{
    /// <summary>The nearest cascade that may be sliced; cascade 0 is small and always refits in one frame.</summary>
    public const int FirstSlicedCascade = 1;

    /// <summary>Draws one frame of a sliced refit submits: about 8 ms at the 4.8 microseconds a draw measured in Boston.</summary>
    public const int DrawBudgetPerFrame = 1600;

    /// <summary>The most frames one refit is spread over.</summary>
    public const int MaxSlices = 16;

    /// <summary>
    ///     Builds a cascade may abandon in a row (its pose key or the render origin moved before it finished) before its
    ///     next refit runs whole, so a fast camera still gets a current map.
    /// </summary>
    public const int MaxRestarts = 2;

    /// <summary>How many frames a refit submitting <paramref name="draws" /> draws is spread over.</summary>
    public static int SliceCount(int draws, int budget = DrawBudgetPerFrame, int maxSlices = MaxSlices)
    {
        if (budget <= 0 || draws <= budget) return 1;
        return Math.Min(maxSlices, (int)(((long)draws + budget - 1) / budget));
    }

    /// <summary>The slice an owner with identity hash <paramref name="identityHash" /> belongs to.</summary>
    public static int SliceOf(int identityHash, int count)
    {
        if (count <= 1) return 0;

        // Identity hashes are often sequential; mix them so consecutive meshes spread over the slices.
        var h = (uint)identityHash;
        h ^= h >> 16;
        h *= 0x7FEB352Du;
        h ^= h >> 15;
        h *= 0x846CA68Bu;
        h ^= h >> 16;
        return (int)(h % (uint)count);
    }

    /// <summary>
    ///     True when a due refit of <paramref name="cascade" /> may be sliced. A capture's coherent ladder, the first
    ///     publish and a visibility action must show the current content at once, and a cascade that keeps losing its
    ///     builds refits whole.
    /// </summary>
    public static bool MaySlice(int cascade, bool forceCurrentLadder, bool firstPublish, bool visibilityPending,
        int restarts) =>
        cascade >= FirstSlicedCascade && !forceCurrentLadder && !firstPublish && !visibilityPending &&
        restarts < MaxRestarts;
}

/// <summary>
///     A cascade refit spread over several frames. The light frustum, render origin, anchor and keys are frozen when
///     the build starts; each frame draws one <see cref="ShadowSlice" /> of the casters into the cascade's back map,
///     the last slice adds the terrain, and only then does the cascade publish the frozen frustum with the finished
///     map. Until then it keeps sampling the map it published before. Reversed-Z depth keeps the nearest fragment in
///     any order, so the finished map equals a one-frame refit through the same frustum of the same casters.
///     <para>
///         The frozen frustum stays covered by each frame's caster classification only while the cascade's pose key
///         and the render origin are the ones the build started with (the classification admits a frustum trailing
///         its anchor by one snap on each axis), so a build that outlives either is abandoned.
///     </para>
/// </summary>
internal sealed class ShadowRefitBuild<TContentKey> where TContentKey : struct, IEquatable<TContentKey>
{
    public bool Active { get; private set; }

    public SunShadowMath.LightFrustum Frustum { get; private set; }

    public Vector3 Origin { get; private set; }

    public Vector3 Anchor { get; private set; }

    public Vector3 SceneCenter { get; private set; }

    public SunShadowMath.ShadowKey PoseKey { get; private set; }

    /// <summary>The content key when the build started: content that changes later is caught by a later refit.</summary>
    public TContentKey ContentKey { get; private set; }

    /// <summary>The trigger frozen with the keys, even if newer changes are pending when a slice runs.</summary>
    public ShadowRefitCause Cause { get; private set; }

    public int SliceCount { get; private set; }

    public int NextSlice { get; private set; }

    /// <summary>Whether any finished slice drew a caster or a terrain cell.</summary>
    public bool Drew { get; private set; }

    /// <summary>Builds abandoned in a row; reset when the cascade completes a refit by either path.</summary>
    public int Restarts { get; private set; }

    /// <summary>The slice this frame draws.</summary>
    public ShadowSlice CurrentSlice => new(NextSlice, SliceCount);

    public void Start(in SunShadowMath.LightFrustum frustum, Vector3 origin, Vector3 anchor, Vector3 sceneCenter,
        SunShadowMath.ShadowKey poseKey, TContentKey contentKey, int sliceCount, ShadowRefitCause cause)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sliceCount, 2);

        Frustum = frustum;
        Origin = origin;
        Anchor = anchor;
        SceneCenter = sceneCenter;
        PoseKey = poseKey;
        ContentKey = contentKey;
        Cause = cause;
        SliceCount = sliceCount;
        NextSlice = 0;
        Drew = false;
        Active = true;
    }

    /// <summary>True while the frozen frustum is still one this frame's classification covers.</summary>
    public bool StillHolds(SunShadowMath.ShadowKey poseKey, Vector3 origin) =>
        Active && PoseKey == poseKey && Origin == origin;

    /// <summary>
    ///     Records the slice just drawn. A slice whose replay could not run is drawn again next frame (depth is
    ///     idempotent, so a partly drawn slice may be repeated). Returns true when the build is complete.
    /// </summary>
    public bool Advance(bool drew, bool completed)
    {
        if (!Active) throw new InvalidOperationException("No shadow refit build is active.");
        if (!completed) return false;

        Drew |= drew;
        NextSlice++;
        if (NextSlice < SliceCount) return false;

        Active = false;
        Restarts = 0;
        return true;
    }

    /// <summary>
    ///     Drops the build. <paramref name="lostCoverage" /> marks a build the camera outran (pose key or render origin
    ///     moved), which counts towards <see cref="ShadowRefitSlicePolicy.MaxRestarts" />; one overridden by a capture,
    ///     a first publish or a visibility action does not.
    /// </summary>
    public void Abandon(bool lostCoverage)
    {
        if (!Active) return;

        Active = false;
        if (lostCoverage) Restarts++;
    }

    /// <summary>Called when the cascade completes a one-frame refit.</summary>
    public void RefitCompleted() => Restarts = 0;
}
