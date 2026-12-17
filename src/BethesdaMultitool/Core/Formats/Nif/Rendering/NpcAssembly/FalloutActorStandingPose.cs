// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Stands a Fallout 4 or 76 person in the idle the movement behavior starts in (MTBehavior.hkx: MTIdleState, the
///     MTIdles selector, Animations\PoseA_Idle1.hkt), taken from the first of the person's body subgraph folders that
///     holds it. The idle's first frame is laid on the race skeleton before any model is skinned to it, so every model
///     is baked standing; the clip is bound to the rig the race's behavior project names (<see cref="FalloutActorRig" />).
///     Fallout 4 keeps its clips as Havok 2014.1 packfiles, Fallout 76 as 2015.1 tag files. Without one the person keeps
///     the skeleton's pose, and the scene's notes say why.
/// </summary>
internal static class FalloutActorStandingPose
{
    /// <summary>The standing idle's file, searched for in each folder of the body subgraph in turn.</summary>
    internal const string StandingClip = "PoseA_Idle1.hkx";

    private const int MaximumFileBytes = 64 * 1024 * 1024;

    /// <summary>Lays the standing idle's first frame on the skeleton, or notes why the person keeps its pose.</summary>
    /// <param name="scene">The race skeleton, before any model is added.</param>
    /// <param name="bones">The skeleton's nodes by bone name.</param>
    /// <param name="appearance">Names the skeleton, the behavior project and the body subgraph folders.</param>
    /// <param name="archives">The open model archives.</param>
    /// <param name="cancellationToken">Cancels reading and binding.</param>
    /// <returns>The skeleton's bone transforms before the pose, or null when it keeps them.</returns>
    internal static IReadOnlyDictionary<string, Matrix4x4>? Apply(GlbScene scene, IReadOnlyDictionary<string, int> bones,
        NpcAppearance appearance, MeshArchiveSet archives, CancellationToken cancellationToken)
    {
        scene.SourceNotes.AddRange(appearance.FalloutMotionNotes);
        var rest = bones.ToDictionary(static bone => bone.Key, bone => scene.Nodes[bone.Value].WorldTransform,
            StringComparer.OrdinalIgnoreCase);
        try
        {
            PoseSkeleton(scene, appearance, archives, cancellationToken);
            return rest;
        }
        catch (Exception error) when (error is NotSupportedException or InvalidDataException)
        {
            scene.SourceNotes.Add($"Left out: standing clip. {error.Message}");
            return null;
        }
    }

    /// <summary>The paths searched for the standing idle, in the game's order.</summary>
    /// <param name="folders">The body subgraph's folders, relative to the meshes folder.</param>
    internal static IEnumerable<string> ClipPaths(IEnumerable<string> folders) =>
        folders.Where(static folder => !string.IsNullOrWhiteSpace(folder)).Select(static folder =>
            "meshes\\" + folder.Replace('/', '\\').Trim('\\') + "\\" + StandingClip);

    private static void PoseSkeleton(GlbScene scene, NpcAppearance appearance, MeshArchiveSet archives,
        CancellationToken cancellationToken)
    {
        if (appearance.FalloutMotionFolders.Count == 0)
        {
            throw new InvalidDataException("The race's subgraph table has no body entry for this person.");
        }
        if (string.IsNullOrWhiteSpace(appearance.BehaviorProjectPath))
        {
            throw new InvalidDataException("The race names no behavior project for this person.");
        }
        Havok2010Packfile? Read(string file) => archives.Selection.Read(file,
            bytes => Havok2010PackfileReader.ReadModern(bytes, cancellationToken), MaximumFileBytes, cancellationToken).Value;
        foreach (var path in ClipPaths(appearance.FalloutMotionFolders))
        {
            if (Read(path) is not { } clip)
            {
                continue;
            }
            var rigPath = FalloutActorRig.Find(appearance.BehaviorProjectPath, Read);
            var rig = Read(rigPath) ?? throw new InvalidDataException($"The file is missing: {rigPath}");
            Lay(scene, clip, rig, path, cancellationToken);
            scene.SourceNotes.Add($"Posed with the standing clip {path} on the rig {rigPath}.");
            return;
        }
        throw new InvalidDataException($"No folder of the person's body subgraph holds {StandingClip}.");
    }

    /// <summary>Replaces each node's transforms with those of the clip's first frame.</summary>
    private static void Lay(GlbScene scene, Havok2010Packfile clip, Havok2010Packfile rig, string path,
        CancellationToken cancellationToken)
    {
        var nodes = scene.Nodes.Select(static node => new BethesdaViewerNode
        {
            Name = node.Name,
            LookupName = node.LookupName,
            SourceBlockIndex = node.SourceBlockIndex,
            ParentIndex = node.ParentIndex,
            LocalTransform = node.LocalTransform,
            WorldTransform = node.WorldTransform,
            Role = BethesdaViewerSceneGlbAdapter.ToViewerRole(node.Kind)
        }).ToArray();
        var binding = BethesdaViewerHavokAnimation.Create(clip, rig, nodes, cancellationToken);
        var animation = new BethesdaViewerAnimationClip(path, 0, binding.Duration, true, [], [], [],
            HavokAnimation: binding);
        var worlds = new Matrix4x4[nodes.Length];
        new BethesdaViewerAnimationPoseEvaluator(nodes.Select(static node => node.LocalTransform).ToArray(),
            nodes.Select(static node => node.ParentIndex).ToArray(), animation).EvaluateNodeWorlds(0, worlds);
        for (var index = 0; index < nodes.Length; index++)
        {
            var node = scene.Nodes[index];
            var local = worlds[index];
            if (node.ParentIndex is { } parent)
            {
                if (!Matrix4x4.Invert(worlds[parent], out var above))
                {
                    throw new InvalidDataException($"The standing clip leaves the bone '{scene.Nodes[parent].Name}' singular.");
                }
                local = worlds[index] * above;
            }
            scene.Nodes[index] = new GlbNode
            {
                Name = node.Name,
                LookupName = node.LookupName,
                SourceBlockIndex = node.SourceBlockIndex,
                ParentIndex = node.ParentIndex,
                LocalTransform = local,
                WorldTransform = worlds[index],
                Kind = node.Kind
            };
        }
    }
}
