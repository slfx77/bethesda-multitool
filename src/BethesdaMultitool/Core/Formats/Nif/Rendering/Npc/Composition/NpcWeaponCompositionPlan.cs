using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;

/// <summary>
///     The weapon portion of an NPC composition plan: the resolved weapon visual and how/where it attaches to the
///     skeleton.
/// </summary>
internal sealed class NpcWeaponCompositionPlan
{
    public required WeaponVisual WeaponVisual { get; init; }

    public Matrix4x4? MainAttachmentTransform { get; init; }

    public string? AttachmentNodeName { get; init; }

    public string? AttachmentSourceLabel { get; init; }

    public string? AttachmentOmitReason { get; init; }

    public NpcWeaponAttachmentResolver.WeaponHolsterPose? HolsterPose { get; init; }

    public HashSet<int>? MainWeaponExcludedShapes { get; init; }

    public List<NifSceneGraphWalker.ParentBoneShapeGroup> HolsterAttachmentGroups { get; init; } = [];

    public Dictionary<string, NifAnimationParser.AnimPoseOverride>? HolsterModelPoseOverrides { get; init; }

    public bool RenderOnlyExplicitHolsterAttachmentGroups { get; init; }

    public bool UseSkinnedMainWeaponWhenPossible { get; init; }

    public IReadOnlyList<WeaponAddonVisual> AddonMeshes { get; init; } = [];

    /// <summary>
    ///     True for an Oblivion weapon placed as the game's standing actor shows it, sheathed
    ///     (OblivionSheathedWeaponAttachment): <see cref="MainAttachmentTransform" /> takes the
    ///     extracted model, its own root included, to its place, no model compensation applies, and the scabbard is
    ///     its own piece on the same node.
    /// </summary>
    public bool IsOblivionSheathed { get; init; }

    /// <summary>Oblivion: the shapes of the model's "Scb" object, drawn as their own piece (null when none).</summary>
    public HashSet<int>? ScabbardShapeIndices { get; init; }

    /// <summary>Oblivion: places the extracted scabbard shapes on <see cref="AttachmentNodeName" />.</summary>
    public Matrix4x4? ScabbardAttachmentTransform { get; init; }

    public OblivionWeaponStorageBinding? OblivionWeaponStorage { get; init; }

    /// <summary>Scb geometry retained in a whole-model fallback must keep its sheathed follow bone.</summary>
    public IReadOnlySet<int>? UnsplitScabbardShapes { get; init; }

    internal OblivionWeaponStorageBinding? GetWeaponStorageForShape(int sourceBlockIndex) =>
        UnsplitScabbardShapes is not null && (sourceBlockIndex < 0 || UnsplitScabbardShapes.Contains(sourceBlockIndex))
            ? null
            : OblivionWeaponStorage;

    /// <summary>The skeleton node the drawn weapon parts follow during an idle; null keeps the holster rule.</summary>
    public string? FollowBoneName { get; init; }
}
