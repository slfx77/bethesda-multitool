using System.Numerics;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Moves the assembled weapon from its storage position to the animated hand socket when a KF draws it.</summary>
internal sealed class OblivionWeaponPose
{
    private readonly OblivionWeaponClipState _state;
    private readonly Blade[] _blades;

    private OblivionWeaponPose(OblivionWeaponClipState state, Blade[] blades)
    {
        _state = state;
        _blades = blades;
    }

    /// <summary>Resolves socket names against this actor before a worker hands the clip to the render thread.</summary>
    internal static BethesdaViewerAnimationClip Bind(BethesdaViewerScene scene, string sourcePath,
        BethesdaViewerAnimationClip clip)
    {
        if (scene.Game != BethesdaGame.Oblivion || scene.Purpose != BethesdaViewerScenePurpose.NpcAppearance)
        {
            return clip;
        }

        var state = OblivionWeaponClipState.FromSource(sourcePath, clip);
        if (!state.CanBeDrawn)
        {
            return clip;
        }
        List<Blade>? blades = null;
        foreach (var part in scene.MeshParts)
        {
            if (part.OblivionWeaponStorage is not { } storage || part.Skin is not null ||
                part.NodeIndex is not { } node || (uint)node >= (uint)scene.Nodes.Count ||
                scene.Nodes[node].Role != BethesdaViewerNodeRole.Attachment ||
                !scene.TryFindUniqueSkeletonBone(storage.DrawnBoneName, out var hand) ||
                scene.Nodes.Any(child => child.ParentIndex == node))
            {
                continue;
            }
            // Each rigid submesh produced by the NPC assembler owns a leaf. Bones and the Scb submesh
            // keep their normal hierarchy when this leaf starts following the hand.
            (blades ??= []).Add(new Blade(node, hand, storage.StoredToDrawnBone));
        }

        return blades is null ? clip : clip with
        {
            WeaponPose = new OblivionWeaponPose(state, blades.ToArray())
        };
    }

    /// <summary>A text event can move a rigid part even when its storage parent has no keyed motion.</summary>
    internal void MarkAffected(Span<bool> affected)
    {
        foreach (var blade in _blades)
        {
            affected[blade.Node] = true;
        }
    }

    internal void Apply(BethesdaViewerAnimationClip clip, float clockSeconds, Span<Matrix4x4> worlds)
    {
        var time = BethesdaViewerAnimationPoseEvaluator.MapTime(clockSeconds, 1f, 0f,
            clip.StartTime, clip.EndTime, clip.Loops, clip.PingPongs);
        if (!_state.IsDrawnAt(time))
        {
            return;
        }
        foreach (var blade in _blades)
        {
            var world = blade.StoredToDrawnBone * worlds[blade.Hand];
            if (!BethesdaViewerAnimationPoseEvaluator.IsFinite(world))
            {
                throw new InvalidDataException($"Weapon attachment node {blade.Node} has a non-finite hand transform.");
            }
            worlds[blade.Node] = world;
        }
    }

    private readonly record struct Blade(int Node, int Hand, Matrix4x4 StoredToDrawnBone);
}
