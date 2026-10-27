// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;

internal sealed partial class NpcBrowserService
{
    /// <summary>Prepares one source-authored initial generator pose from the exact composed actor inputs.</summary>
    private void AttachAuthoredInitialHavokPose(BethesdaViewerScene scene, NpcCompositionPlan plan,
        CancellationToken cancellationToken)
    {
        var result = ResolveOriginalSkyrimPreviewContext(plan, cancellationToken);
        var context = result.Context ?? throw new NotSupportedException(result.UnavailableReason);
        var appearance = plan.Appearance;
        if (appearance.BehaviorProjectIssues.Count != 0 || string.IsNullOrWhiteSpace(appearance.BehaviorProjectPath))
        {
            throw new InvalidDataException("The actor has no unambiguous authored behavior project: " +
                string.Join("; ", appearance.BehaviorProjectIssues));
        }
        var project = Havok2010CharacterProjectResolver.Resolve(_meshArchives.Selection,
            appearance.BehaviorProjectPath, cancellationToken);
        var pose = OriginalSkyrimInitialPosePreparation.Prepare(_meshArchives.Selection, project,
            context.WeaponAdjustment, context.RightHandType, context.LeftHandType, cancellationToken);
        scene.InitialHavokPose = BethesdaViewerHavokAnimation.CreateInitialPose(pose.BaseAnimation, pose.Skeleton,
            scene.Nodes, pose.Transforms, pose.Floats, pose.SourceDigest, cancellationToken, pose.PreparedPlayback, pose.PlaybackUnavailableReason);
        scene.SourceNotes.Add("Source-authored initial animation-generator pose; live behavior, world IK and gameplay events are not evaluated.");
        if (pose.PreparedPlayback is null && !string.IsNullOrWhiteSpace(pose.PlaybackUnavailableReason))
            scene.SourceNotes.Add("Timed neutral preview unavailable: " + pose.PlaybackUnavailableReason);
        if (!pose.ExcludedModifiers.IsEmpty)
        {
            scene.SourceNotes.Add("Initial pose exclusions: " + string.Join(", ", pose.ExcludedModifiers));
        }
    }

    /// <summary>Resolves an actor's authored project/character sources without changing its scene or thumbnail pose.</summary>
    /// <param name="npcFormId">Concrete selected plugin NPC identity.</param>
    /// <param name="cancellationToken">Cancels source resolution and bounded HKX parsing.</param>
    /// <returns>Source-owned project/character relationships, not a selected or evaluated idle.</returns>
    /// <exception cref="NotSupportedException">The source is outside the original Skyrim plugin profile.</exception>
    /// <exception cref="InvalidDataException">The authored record or asset relationship is unresolved.</exception>
    internal Havok2010CharacterProject ResolveAuthoredHavokProject(uint npcFormId,
        CancellationToken cancellationToken = default)
    {
        using var operation = _operationGate.Enter();
        cancellationToken.ThrowIfCancellationRequested();
        if (_game != BethesdaGame.Skyrim || IsDmpMode)
        {
            throw new NotSupportedException("Authored HKX project resolution requires an original Skyrim plugin actor.");
        }
        var appearance = ResolveAppearance(npcFormId)
            ?? throw new InvalidDataException("The selected actor has no authored appearance record.");
        if (appearance.BehaviorProjectIssues.Count != 0 || string.IsNullOrWhiteSpace(appearance.BehaviorProjectPath))
        {
            throw new InvalidDataException("The selected actor has no unambiguous authored behavior project: " +
                string.Join("; ", appearance.BehaviorProjectIssues));
        }
        return Havok2010CharacterProjectResolver.Resolve(_meshArchives.Selection, appearance.BehaviorProjectPath,
            cancellationToken);
    }

    /// <summary>Binds an explicitly selected original HKX pair to a complete actor through the retained source plan.</summary>
    /// <param name="scene">Complete actor composition, before native scene preparation.</param>
    /// <param name="animationPath">Exact virtual animation path in the selected mesh/archive sources.</param>
    /// <param name="skeletonPath">Exact virtual HKX skeleton path in those same retained sources.</param>
    /// <param name="timeSeconds">Requested fixed sample time; no wrapping or clamping is inferred.</param>
    /// <param name="cancellationToken">Cancellation during source reads, validation and compressed preparation.</param>
    /// <returns>The immutable binding retaining both original source hashes.</returns>
    /// <exception cref="NotSupportedException">The composed source is outside the original-Skyrim NPC profile.</exception>
    /// <exception cref="InvalidDataException">Either exact asset is unavailable or its source binding is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The sample lies outside the selected clip.</exception>
    internal BethesdaViewerHavokAnimation AttachExplicitHavokAnimation(BethesdaViewerScene scene,
        string animationPath, string skeletonPath, float timeSeconds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentException.ThrowIfNullOrWhiteSpace(animationPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(skeletonPath);
        using var operation = _operationGate.Enter();
        cancellationToken.ThrowIfCancellationRequested();
        if (_game != BethesdaGame.Skyrim || scene.Game != _game ||
            scene.Purpose != BethesdaViewerScenePurpose.NpcAppearance || scene.AnimationClips.Count != 0)
        {
            throw new NotSupportedException("Explicit HKX binding requires a complete original Skyrim NPC without another selected clip.");
        }
        using var reads = _meshArchives.Selection.CaptureReads();
        const int maximumSourceBytes = 64 * 1024 * 1024;
        var animation = _meshArchives.Selection.Read(animationPath,
            bytes => Havok2010PackfileReader.Read(bytes, cancellationToken), maximumSourceBytes, cancellationToken);
        var skeleton = _meshArchives.Selection.Read(skeletonPath,
            bytes => Havok2010PackfileReader.Read(bytes, cancellationToken), maximumSourceBytes, cancellationToken);
        if (animation.Value is null || skeleton.Value is null)
        {
            throw new InvalidDataException($"Explicit HKX sources are unavailable: animation={animation.Receipt.Status}, skeleton={skeleton.Receipt.Status}.");
        }
        var binding = BethesdaViewerHavokAnimation.Create(animation.Value, skeleton.Value, scene.Nodes, cancellationToken);
        if (!float.IsFinite(timeSeconds) || timeSeconds < 0 || timeSeconds > binding.Duration)
        {
            throw new ArgumentOutOfRangeException(nameof(timeSeconds), "The explicit sample must lie within the selected HKX clip duration.");
        }
        cancellationToken.ThrowIfCancellationRequested();
        scene.AnimationClips.Add(new BethesdaViewerAnimationClip(animationPath, 0, binding.Duration, false,
            [], [], [], HavokAnimation: binding));
        scene.AssetReadReceipts = scene.AssetReadReceipts.Concat(reads.Receipts).Distinct().ToArray();
        return binding;
    }
}
