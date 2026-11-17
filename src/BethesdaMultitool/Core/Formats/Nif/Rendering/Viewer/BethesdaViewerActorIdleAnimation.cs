using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Why the static actor pose came from its source, as the composition chose it.</summary>
internal enum BethesdaViewerActorIdleReason
{
    /// <summary>The skeleton folder's base idle (NPC mtidle or idle, creature default).</summary>
    SkeletonFolderIdle,

    /// <summary>A _female skeleton folder took the _male file.</summary>
    MaleSkeletonFallback,

    /// <summary>Oblivion one-hand melee shown: onehandidle.kf.</summary>
    WeaponStanceIdle,

    /// <summary>--anim (CLI) or a creature animation override.</summary>
    ExplicitAnimation,

    /// <summary>The creature record's KFFZ idle.</summary>
    RecordAnimationList,

    /// <summary>A sequence embedded in the skeleton NIF.</summary>
    SkeletonSequence,

    /// <summary>A Fallout creature's last-resort idle (idleanims\...).</summary>
    CreatureFallbackIdle,

    /// <summary>Node controllers in the skeleton: never played.</summary>
    SkeletonControllers,

    /// <summary>locomotion\mtforward.kf: never played.</summary>
    MovementClip
}

/// <summary>
///     The source a static actor pose was sampled from. <paramref name="SourcePath" /> is a mesh-archive virtual
///     path (the skeleton itself for SkeletonSequence and SkeletonControllers). Held bones keep their static pose.
/// </summary>
internal sealed record BethesdaViewerActorIdlePose(
    string SourcePath,
    BethesdaViewerActorIdleReason Reason,
    IReadOnlyList<string> HeldBoneNames);

/// <summary>What an actor idle binding did.</summary>
internal enum BethesdaViewerActorIdleOutcome
{
    Playing,
    NotApplicable,
    NoIdleSource,
    ControllerPose,
    NotAnIdle,
    Unreadable,
    NoPlayableTrack
}

/// <summary>
///     The result of one actor idle binding, for the status line, the log and the windowless twin.
///     <c>DurationSeconds</c> is the PLAYBACK duration the session seeks in
///     (<see cref="BethesdaViewerAnimationClockPolicy" />), not the clip's local span: they differ for a Reverse cycle.
/// </summary>
internal sealed record BethesdaViewerActorIdleReport(
    BethesdaViewerActorIdleOutcome Outcome,
    string? SourcePath,
    BethesdaViewerActorIdleReason? Reason,
    string? ClipName,
    float DurationSeconds,
    int BoundTrackCount,
    int HeldTrackCount,
    int SuppressedRootTrackCount,
    int FollowingRigidPartCount,
    int StillRigidPartCount,
    string Detail);

/// <summary>One status sentence: a resource key and its format arguments (resolved by the GUI).</summary>
internal sealed record BethesdaViewerActorIdleLine(string ResourceKey, object[] Arguments);

/// <summary>
///     Plays the authored idle an Oblivion, Fallout 3 or New Vegas actor's static pose was sampled from (the static
///     pose is that file's first key, so time zero is the static picture). Ours: the accumulated root and its
///     NonAccum node are held, only the base idle plays, bones another pose layer posed keep their pose, and rigid
///     parts are re-hung under the bone the assembler placed them on only when a clip is accepted.
/// </summary>
internal static class BethesdaViewerActorIdleAnimation
{
    internal const string HeadFollowBoneName = "Bip01 Head";

    internal static bool AppliesTo(BethesdaGame game) =>
        game is BethesdaGame.Oblivion or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas;

    internal static bool AppliesTo(BethesdaGame game, bool headOnly, bool bindPose, bool hasHavokSelection) =>
        AppliesTo(game) && !headOnly && !bindPose && !hasHavokSelection;

    /// <summary>
    ///     Reads the pose's source through <paramref name="readSource" /> (null, an IOException or an
    ///     InvalidDataException is Unreadable) and binds it as <see cref="AttachSequences" /> does.
    /// </summary>
    internal static BethesdaViewerActorIdleReport Attach(BethesdaViewerScene scene,
        Func<string, byte[]?> readSource, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(readSource);
        cancellationToken.ThrowIfCancellationRequested();
        if (Refuse(scene) is { } refusal)
        {
            return refusal;
        }

        var pose = scene.ActorIdlePose!;
        byte[]? bytes;
        try
        {
            bytes = readSource(pose.SourcePath);
        }
        catch (InvalidDataException)
        {
            bytes = null;
        }
        catch (IOException)
        {
            bytes = null;
        }

        if (bytes is null)
        {
            return Failure(BethesdaViewerActorIdleOutcome.Unreadable, pose, string.Empty);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var nif = NifParser.Parse(bytes);
        NifNameTargetedAnimationClip[] sequences = nif is null
            ? []
            : NifControllerSequenceNameTrackReader.ReadAll(bytes, nif);
        return AttachSequences(scene, sequences, cancellationToken);
    }

    /// <summary>
    ///     Binds already-read sequences: the clip named like "idle" (else the first accepted), with every track on a
    ///     held bone dropped. Only when a clip is accepted are rigid parts re-hung and the clip appended; every
    ///     refusal leaves the scene untouched.
    /// </summary>
    internal static BethesdaViewerActorIdleReport AttachSequences(BethesdaViewerScene scene,
        IReadOnlyList<NifNameTargetedAnimationClip> sequences, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(sequences);
        cancellationToken.ThrowIfCancellationRequested();
        if (Refuse(scene) is { } refusal)
        {
            return refusal;
        }

        var pose = scene.ActorIdlePose!;
        var binding = BethesdaViewerKfAnimationBinder.Bind(scene, sequences, FileName(pose.SourcePath));
        if (!binding.HasAcceptedClips)
        {
            return Failure(BethesdaViewerActorIdleOutcome.NoPlayableTrack, pose, binding.Summary);
        }

        var clip = binding.AcceptedClips.FirstOrDefault(static candidate =>
                       candidate.Name.Contains("idle", StringComparison.OrdinalIgnoreCase)) ??
                   binding.AcceptedClips[0];
        var kept = new List<BethesdaViewerNodeAnimationTrack>(clip.NodeTracks.Length);
        var held = 0;
        foreach (var track in clip.NodeTracks)
        {
            var node = scene.Nodes[track.NodeIndex];
            var name = node.LookupName ?? node.Name;
            if (pose.HeldBoneNames.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                held++;
                continue;
            }

            kept.Add(track);
        }

        if (kept.Count == 0)
        {
            return Failure(BethesdaViewerActorIdleOutcome.NoPlayableTrack, pose,
                binding.Summary + " Every bound track targets a bone held by another pose layer.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var played = clip with { NodeTracks = kept.ToArray() };
        var (following, still) = ApplyRigidFollow(scene);
        scene.AnimationClips.Add(played);
        return new BethesdaViewerActorIdleReport(
            BethesdaViewerActorIdleOutcome.Playing,
            pose.SourcePath,
            pose.Reason,
            played.Name,
            BethesdaViewerAnimationClockPolicy.Resolve(played).PresentationDurationSeconds,
            kept.Count,
            held,
            binding.Reports.Sum(static report => report.SuppressedAccumRootTrackCount),
            following,
            still,
            binding.Summary);
    }

    /// <summary>
    ///     Re-hangs each rigid part's own root-level identity node under the one skeleton bone named by its follow
    ///     bone, with local = inverse(bone static world) and world = identity, so a static draw is unchanged and an
    ///     animated frame moves the part by the bone's own motion. Node and part indices never change.
    /// </summary>
    /// <returns>The parts that now follow a bone, and the rigid parts that stay still.</returns>
    internal static (int Following, int Still) ApplyRigidFollow(BethesdaViewerScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var following = 0;
        var still = 0;
        foreach (var part in scene.MeshParts)
        {
            if (part.Skin is not null ||
                part.Submesh.Positions.Length == 0 ||
                part.Submesh.Triangles.Length == 0)
            {
                continue;
            }

            if (!TryResolveFollow(scene, part, out var nodeIndex, out var boneIndex, out var inverse))
            {
                still++;
                continue;
            }

            var old = scene.Nodes[nodeIndex];
            scene.Nodes[nodeIndex] = new BethesdaViewerNode
            {
                Name = old.Name,
                LookupName = old.LookupName,
                SourceBlockIndex = old.SourceBlockIndex,
                ParentIndex = boneIndex,
                LocalTransform = inverse,
                WorldTransform = Matrix4x4.Identity,
                Role = BethesdaViewerNodeRole.Attachment
            };
            following++;
        }

        return (following, still);
    }

    /// <summary>A report's status sentences as resource keys with arguments; empty when nothing applies.</summary>
    internal static BethesdaViewerActorIdleLine[] DescribeForViewer(BethesdaViewerActorIdleReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var path = report.SourcePath ?? string.Empty;
        switch (report.Outcome)
        {
            case BethesdaViewerActorIdleOutcome.NotApplicable:
                return [];
            case BethesdaViewerActorIdleOutcome.NoIdleSource:
                return [new BethesdaViewerActorIdleLine("Viewer_ActorIdleNone", [])];
            case BethesdaViewerActorIdleOutcome.ControllerPose:
                return [new BethesdaViewerActorIdleLine("Viewer_ActorIdleControllers", [])];
            case BethesdaViewerActorIdleOutcome.NotAnIdle:
                return [new BethesdaViewerActorIdleLine("Viewer_ActorIdleNotAnIdle", [path])];
            case BethesdaViewerActorIdleOutcome.Unreadable:
                return [new BethesdaViewerActorIdleLine("Viewer_ActorIdleUnreadable", [path])];
            case BethesdaViewerActorIdleOutcome.NoPlayableTrack:
                return [new BethesdaViewerActorIdleLine("Viewer_ActorIdleNoTrack", [path, report.Detail])];
        }

        var lines = new List<BethesdaViewerActorIdleLine>(4)
        {
            new(ReasonKey(report.Reason), [path]),
            new("Viewer_ActorIdleOurRules", [])
        };
        if (report.StillRigidPartCount > 0)
        {
            lines.Add(new BethesdaViewerActorIdleLine("Viewer_ActorIdleStillParts", [report.StillRigidPartCount]));
        }

        if (report.HeldTrackCount > 0)
        {
            lines.Add(new BethesdaViewerActorIdleLine("Viewer_ActorIdleHeldBones", [report.HeldTrackCount]));
        }

        return lines.ToArray();
    }

    private static string ReasonKey(BethesdaViewerActorIdleReason? reason) => reason switch
    {
        BethesdaViewerActorIdleReason.MaleSkeletonFallback => "Viewer_ActorIdleReason_MaleFallback",
        BethesdaViewerActorIdleReason.WeaponStanceIdle => "Viewer_ActorIdleReason_WeaponStance",
        BethesdaViewerActorIdleReason.ExplicitAnimation => "Viewer_ActorIdleReason_Explicit",
        BethesdaViewerActorIdleReason.RecordAnimationList => "Viewer_ActorIdleReason_Record",
        BethesdaViewerActorIdleReason.SkeletonSequence => "Viewer_ActorIdleReason_Embedded",
        BethesdaViewerActorIdleReason.CreatureFallbackIdle => "Viewer_ActorIdleReason_Fallback",
        _ => "Viewer_ActorIdleReason_SkeletonFolder"
    };

    /// <summary>Steps 2 and 3 of the binding: every case where the scene is left untouched before any read.</summary>
    private static BethesdaViewerActorIdleReport? Refuse(BethesdaViewerScene scene)
    {
        if (scene.Purpose is not (BethesdaViewerScenePurpose.NpcAppearance or
                BethesdaViewerScenePurpose.CreatureAppearance) ||
            !AppliesTo(scene.Game) ||
            scene.AnimationClips.Count != 0 ||
            scene.InitialHavokPose is not null)
        {
            return new BethesdaViewerActorIdleReport(BethesdaViewerActorIdleOutcome.NotApplicable, null, null,
                null, 0f, 0, 0, 0, 0, 0, string.Empty);
        }

        var pose = scene.ActorIdlePose;
        if (pose is null)
        {
            return new BethesdaViewerActorIdleReport(BethesdaViewerActorIdleOutcome.NoIdleSource, null, null,
                null, 0f, 0, 0, 0, 0, 0, string.Empty);
        }

        return pose.Reason switch
        {
            BethesdaViewerActorIdleReason.SkeletonControllers =>
                Failure(BethesdaViewerActorIdleOutcome.ControllerPose, pose, string.Empty),
            BethesdaViewerActorIdleReason.MovementClip =>
                Failure(BethesdaViewerActorIdleOutcome.NotAnIdle, pose, string.Empty),
            _ => null
        };
    }

    private static BethesdaViewerActorIdleReport Failure(BethesdaViewerActorIdleOutcome outcome,
        BethesdaViewerActorIdlePose pose, string detail) =>
        new(outcome, pose.SourcePath, pose.Reason, null, 0f, 0, 0, 0, 0, 0, detail);

    private static bool TryResolveFollow(BethesdaViewerScene scene, BethesdaViewerMeshPart part, out int nodeIndex,
        out int boneIndex, out Matrix4x4 inverse)
    {
        nodeIndex = -1;
        boneIndex = -1;
        inverse = Matrix4x4.Identity;
        if (string.IsNullOrEmpty(part.FollowBoneName) ||
            part.NodeIndex is not { } node ||
            node <= 0 ||
            node >= scene.Nodes.Count)
        {
            return false;
        }

        var attachment = scene.Nodes[node];
        if (attachment.Role != BethesdaViewerNodeRole.Attachment ||
            attachment.ParentIndex != BethesdaViewerScene.RootNodeIndex ||
            attachment.LocalTransform != Matrix4x4.Identity ||
            attachment.WorldTransform != Matrix4x4.Identity)
        {
            return false;
        }

        var bone = -1;
        for (var index = 0; index < scene.Nodes.Count; index++)
        {
            var candidate = scene.Nodes[index];
            if (candidate.Role != BethesdaViewerNodeRole.Skeleton ||
                !string.Equals(candidate.LookupName ?? candidate.Name, part.FollowBoneName,
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (bone >= 0)
            {
                return false;
            }

            bone = index;
        }

        if (bone < 0 || bone >= node || !Matrix4x4.Invert(scene.Nodes[bone].WorldTransform, out var boneInverse))
        {
            return false;
        }

        nodeIndex = node;
        boneIndex = bone;
        inverse = boneInverse;
        return true;
    }

    private static string FileName(string sourcePath)
    {
        var separator = sourcePath.LastIndexOfAny(['\\', '/']);
        return separator >= 0 && separator < sourcePath.Length - 1 ? sourcePath[(separator + 1)..] : sourcePath;
    }
}
