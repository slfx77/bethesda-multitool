using System.Numerics;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Papyrus;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;

/// <summary>
///     Reusable caches shared across NPC composition passes: strict EGM and EGT lookups (documents, misses and
///     refusals) and resolved skeleton plans, keyed by path.
/// </summary>
internal sealed class NpcCompositionCaches
{
    public NpcCompositionCaches()
        : this(
            new Dictionary<string, EgmRenderSource>(StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, EgtRenderSource>(StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, CachedNpcSkeletonPlan?>(StringComparer.OrdinalIgnoreCase))
    {
    }

    public NpcCompositionCaches(
        Dictionary<string, EgmRenderSource> egmFiles,
        Dictionary<string, EgtRenderSource> egtFiles,
        Dictionary<string, CachedNpcSkeletonPlan?> skeletonPlans)
    {
        EgmFiles = egmFiles;
        EgtFiles = egtFiles;
        SkeletonPlans = skeletonPlans;
    }

    public Dictionary<string, EgmRenderSource> EgmFiles { get; }

    public Dictionary<string, EgtRenderSource> EgtFiles { get; }

    public Dictionary<string, CachedNpcSkeletonPlan?> SkeletonPlans { get; }

    /// <summary>The compiled scripts of Skyrim's abilities by name; null for one that cannot be read.</summary>
    internal Dictionary<string, PexFile?> Scripts { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     A cached resolved skeleton for an NPC: its skeleton NIF path, body skinning bones, pose deltas, and animation
    ///     overrides, with the idle file those overrides were sampled from (<paramref name="IdlePose" />).
    /// </summary>
    internal sealed record CachedNpcSkeletonPlan(
        string SkeletonNifPath,
        Dictionary<string, Matrix4x4> BodySkinningBones,
        Dictionary<string, Matrix4x4> PoseDeltas,
        Dictionary<string, NifAnimationParser.AnimPoseOverride>? AnimationOverrides,
        string? BodyPoseKfPath = null,
        BethesdaViewerActorIdlePose? IdlePose = null)
    {
        internal IReadOnlyList<AssetSelectionReceipt> SourceReads { get; init; } = [];
    }
}
